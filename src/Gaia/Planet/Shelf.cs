using System;
using System.Collections.Generic;
using Gaia.Core;

namespace Gaia.Planet;

/// <summary>
/// 대륙 둘레의 얕은 바다(대륙붕)와 그 위의 섬 (docs/pipeline.md 4.12).
/// </summary>
/// <remarks>
/// 왜 필요한가: 대륙 지각은 바닷물보다 약 1 km 높이 떠 있다가 해안에서 곧바로 깊어졌습니다. 그래서 걸어 들어갈 만한 얕은 바다도,
/// 육지에서 떨어져 나온 섬도 거의 없었습니다.
/// 지구의 바닷물 높이는 빙하기마다 약 130 m 내려갔다 올라옵니다 (Simms 외 2019). 물이 빠지면 강이 그 땅을 깎고, 물이 차면 파도가 깎고 흙이
/// 쌓입니다. 되풀이하면 대륙 가장자리가 바닷물 높이 바로 아래로 평평해지고, 깎이다 남은 언덕은 섬이 됩니다.
/// 여기서는 그 과정을 계산하지 않고, 결과로 남는 모양(폭, 끝의 깊이, 언덕의 높낮이)을 설정에서 받아 놓습니다.
/// </remarks>
public static class Shelf
{
    public const long StreamWidth = 351;
    public const long StreamRelief = 352;

    /// <summary>폭이 해안을 따라 달라지는 노이즈의 옥타브 수.</summary>
    public const int WidthOctaves = 3;

    /// <summary>잠긴 언덕을 만드는 노이즈의 옥타브 수.</summary>
    public const int ReliefOctaves = 4;

    /// <summary>판이 부딪치는 곳에서 이 거리의 1배까지는 좁은 폭, 2배부터는 넓은 폭을 쓰고 그 사이는 부드럽게 바뀝니다 [m].</summary>
    public const double ActiveReachM = 250_000.0;

    /// <summary>해안 바로 앞에서 언덕의 높낮이가 바깥 끝의 몇 배인지. 지구 해안에서 잰 값입니다(21 m ÷ 56 m).</summary>
    public const double ShoreRelief = 0.4;

    /// <summary>
    /// 얕은 바다의 폭 ÷ 땅덩어리의 안쪽 반지름(해안에서 가장 먼 안쪽 자리까지 거리)의 상한. 지구에서 안쪽 반지름이 100 km 를 넘는 섬
    /// 일곱 개(마다가스카르 0.15, 뉴질랜드 0.28, 필리핀 0.25 …)를 잰 값의 가운데값입니다.
    /// </summary>
    public const double IslandWidthShare = 0.28;

    /// <summary>
    /// 바닷가 평야에서 솟는 속도가 줄어드는 모양: 해안에서는 원래의 PlainFloor 배이고, 안쪽으로 (거리 ÷ 폭)^PlainPower 로 돌아옵니다.
    /// 지구 해안의 칸 높이(해안에서 첫 칸 56 m, 둘째 칸 164 m)에 맞춘 값입니다. 하한이 없으면 넓은 평야가 통째로 높이 0 m 가 됩니다.
    /// </summary>
    public const double PlainPower = 4.0;
    public const double PlainFloor = 0.01;

    private sealed record Settings(
        double QuietWidthM, double ActiveWidthM, double WidthSpread, double WidthSegmentM, double BreakDepthM, double ReliefM, double ReliefSizeM,
        double PlainRatio);

    private static Settings? Read(Config cfg)
    {
        if (!cfg.Contains("shelf") || !cfg.B("shelf.enabled"))
        {
            return null;
        }
        // 바다가 덮는 비율로 해수면을 정하면, 얕은 바다가 넓어진 만큼 해수면을 내리고 얕은 바다도 따라 내려가기를 끝없이 되풀이합니다.
        if (Materials.UsesOceanFraction(cfg))
        {
            throw new ArgumentException(
                $"shelf.enabled = true 와 ocean.target_fraction({cfg.F("ocean.target_fraction")})은 함께 쓸 수 없습니다. "
                + "shelf.enabled = false 로 두거나, ocean.target_fraction 을 지우고 ocean.water_volume_m3 로 해수면을 정하세요.");
        }
        double F(string key, bool zeroOk = false)
        {
            double v = cfg.F("shelf." + key);
            return double.IsFinite(v) && (v > 0.0 || (zeroOk && v == 0.0))
                ? v
                : throw new ArgumentException(
                    $"shelf.{key} 는 {(zeroOk ? "0 이상" : "0 보다 큰 값")}이어야 합니다. 받은 값: {v}. 얕은 바다를 두지 않으려면 shelf.enabled = false 로 두세요.");
        }
        return new Settings(
            F("quiet_width_m"), F("active_width_m"), F("width_spread", zeroOk: true), F("width_segment_m"), F("break_depth_m"),
            F("relief_m", zeroOk: true), F("relief_size_m"),
            cfg.Sec("shelf").Contains("plain_ratio") ? F("plain_ratio", zeroOk: true) : 0.0);
    }

    /// <summary>
    /// 얕은 바다가 될 대륙 지각 칸의 새 높이를 해수면을 0 으로 두고 돌려줍니다 [m]. 얕은 바다가 아닌 칸은 NaN 입니다.
    /// 양수인 칸은 물 위에 남은 언덕(섬)입니다. 끄면 null 입니다.
    /// fields 에는 crust_type, dist_convergent_m 이 있어야 합니다. z: 얕은 바다를 두기 전의 기준 고도 [m]. seaLevel: 그때의 해수면 [m].
    /// </summary>
    /// <remarks>
    /// 지금 해안(대륙 지각이 물에 잠기기 시작하는 선)이 얕은 바다의 바깥 끝이 되고, 거기서 폭 W 만큼 안쪽까지 물이 들어옵니다.
    /// 바깥 끝에서 y [m] 들어온 칸의 높이 = −끝의 깊이 × (1 − y ÷ W) + 언덕. 예: 끝의 깊이 130 m, 폭 88 km 면 44 km 들어온 칸은 −65 m 이고,
    /// 그 자리의 언덕이 80 m 면 +15 m 인 섬이 됩니다.
    /// 옛 해안에 바로 붙은 바다 칸도 끝의 깊이보다 얕지 않게 낮춥니다.
    /// 폭은 판이 부딪치는 해안에서 좁고 조용한 해안에서 넓습니다. 해안을 따라 로그 정규 분포로 달라집니다(평균은 그대로).
    /// </remarks>
    public static double[]? RelativeHeightM(CellGraph graph, FieldSet fields, double[] z, double seaLevel, Config cfg)
    {
        Settings? st = Read(cfg);
        if (st is null)
        {
            return null;
        }
        int n = graph.NCells;
        byte[] crust = fields.Get<byte>("crust_type");
        double[] dConv = fields.GetFloat64("dist_convergent_m");
        bool[] sea = Ocean.OceanMask(graph, z, seaLevel);
        bool[] land = Array.ConvertAll(sea, v => !v);
        double[] height = new double[n];
        Array.Fill(height, double.NaN);
        double[] unit = graph.Unit();
        long seed = cfg.I("planet.seed");
        double radius = cfg.F("planet.radius_m");
        double[] hill = Standard(Noise.Fbm3(unit, Plates.SubSeed(seed, StreamRelief), ReliefOctaves, frequency: radius / st.ReliefSizeM));
        double[] width = WidthM(graph, dConv, st, seed, radius);
        (bool[] edge, double[] half) = Crust.EdgeCells(graph.Nbr, land, graph.Dist);
        (double[] dist, long[] src) = Distance.NearestSource(graph, edge, double.PositiveInfinity);
        double[] inner = InnerRadiusM(graph, land, dist);
        for (int c = 0; c < n; c++)
        {
            if (crust[c] != Crust.Continental || !land[c] || src[c] < 0)
            {
                continue;
            }
            double y = dist[c] + half[src[c]];
            // 작은 땅에는 강과 토사가 적어 얕은 바다도 좁습니다. 상한이 없으면 큰 섬이 통째로 잠깁니다.
            double w = Math.Min(width[c], IslandWidthShare * inner[c]);
            if (y < w)
            {
                double f = 1.0 - (y / w);
                height[c] = (-st.BreakDepthM * f) + (st.ReliefM * (ShoreRelief + ((1.0 - ShoreRelief) * f)) * hill[c]);
            }
        }
        // 전에 해안이던 자리의 바로 바깥 칸은 수심이 수십 m 라, 그대로 두면 얕은 바다의 바깥 끝에 턱이 한 줄 남습니다. 끝의 깊이까지 낮춥니다.
        bool[] lowered = Array.ConvertAll(height, v => !double.IsNaN(v));
        for (int c = 0; c < n; c++)
        {
            if (!sea[c] || crust[c] != Crust.Continental)
            {
                continue;
            }
            for (int s = 0; s < CellGraph.NSlots; s++)
            {
                int v = graph.Nbr[(c * CellGraph.NSlots) + s];
                if (v >= 0 && lowered[v])
                {
                    height[c] = -st.BreakDepthM + (st.ReliefM * Math.Min(hill[c], 0.0));
                    break;
                }
            }
        }
        return height;
    }

    // 해안마다 다른 얕은 바다의 폭 [m]: 판이 부딪치는 해안에서 좁고, 해안을 따라 로그 정규 분포로 달라집니다(평균은 그대로).
    private static double[] WidthM(CellGraph graph, double[] dConv, Settings st, long seed, double radius)
    {
        double[] xi = Standard(Noise.Fbm3(
            graph.Unit(), Plates.SubSeed(seed, StreamWidth), WidthOctaves, frequency: radius / st.WidthSegmentM));
        double[] width = new double[graph.NCells];
        for (int c = 0; c < width.Length; c++)
        {
            double quiet = double.IsFinite(dConv[c]) ? Crust.Smoothstep((dConv[c] / ActiveReachM) - 1.0) : 1.0;
            width[c] = (st.ActiveWidthM + ((st.QuietWidthM - st.ActiveWidthM) * quiet))
                * Math.Exp((st.WidthSpread * xi[c]) - (0.5 * st.WidthSpread * st.WidthSpread));
        }
        return width;
    }

    /// <summary>
    /// 바닷가 평야: 육지 칸마다 땅이 솟는 속도에 곱할 값(0~1). 해안에서 0 에 가깝고, 평야의 폭만큼 들어가면 1 입니다.
    /// 평야의 폭은 그 해안의 얕은 바다 폭 × <c>shelf.plain_ratio</c> 입니다. 끄면 null 입니다.
    /// </summary>
    /// <remarks>
    /// 얕은 바다와 바닷가 평야는 물에 잠겼다 드러나기를 되풀이한 같은 면입니다. 지금 물이 어디까지 차 있는지만 다릅니다.
    /// 실제 평야가 느리게 솟는 것은 아닙니다. 드러난 지 얼마 되지 않아 골짜기가 아직 깊게 파이지 않았습니다. 다 자란 지형만 구하는
    /// 솔버로는 젊은 땅을 만들 수 없어, 솟는 속도를 줄여 골짜기가 얕은 땅을 흉내 냅니다.
    /// 예: 폭이 60 km 인 평야에서 해안으로부터 30 km 들어온 칸은 0.01 + 0.99 × (30 ÷ 60)⁴ ≈ 0.07배로 솟습니다.
    /// </remarks>
    public static double[]? PlainFactor(CellGraph graph, FieldSet fields, bool[] isOcean, Config cfg)
    {
        Settings? st = Read(cfg);
        if (st is null || st.PlainRatio == 0.0)
        {
            return null;
        }
        double[] width = WidthM(graph, fields.GetFloat64("dist_convergent_m"), st, cfg.I("planet.seed"), cfg.F("planet.radius_m"));
        bool[] land = Array.ConvertAll(isOcean, v => !v);
        (bool[] edge, double[] half) = Crust.EdgeCells(graph.Nbr, land, graph.Dist);
        (double[] dist, long[] src) = Distance.NearestSource(graph, edge, double.PositiveInfinity);
        double[] inner = InnerRadiusM(graph, land, dist);
        double[] output = new double[graph.NCells];
        for (int c = 0; c < output.Length; c++)
        {
            output[c] = 1.0;
            if (land[c] && src[c] >= 0)
            {
                double y = dist[c] + half[src[c]];
                double w = Math.Min(st.PlainRatio * width[c], IslandWidthShare * inner[c]);
                if (y < w)
                {
                    output[c] = PlainFloor + ((1.0 - PlainFloor) * Math.Pow(y / w, PlainPower));
                }
            }
        }
        return output;
    }

    /// <summary>얕은 바다 칸을 해수면에 맞춰 낮춘 기준 고도. 땅을 높이지는 않습니다.</summary>
    public static double[] Lower(double[] z, double[] relative, double seaLevel)
    {
        double[] o = new double[z.Length];
        for (int c = 0; c < o.Length; c++)
        {
            o[c] = double.IsNaN(relative[c]) ? z[c] : Math.Min(z[c], seaLevel + relative[c]);
        }
        return o;
    }

    // 땅 칸마다 그 칸이 든 땅덩어리에서 해안까지 거리의 최댓값 [m]. 땅이 아닌 칸은 0 입니다.
    private static double[] InnerRadiusM(CellGraph graph, bool[] land, double[] toCoast)
    {
        double[] output = new double[land.Length];
        bool[] seen = new bool[land.Length];
        var mass = new List<int>();
        for (int start = 0; start < land.Length; start++)
        {
            if (!land[start] || seen[start])
            {
                continue;
            }
            mass.Clear();
            mass.Add(start);
            seen[start] = true;
            double far = 0.0;
            for (int k = 0; k < mass.Count; k++)
            {
                int c = mass[k];
                far = double.IsFinite(toCoast[c]) ? Math.Max(far, toCoast[c]) : far;
                for (int s = 0; s < CellGraph.NSlots; s++)
                {
                    int v = graph.Nbr[(c * CellGraph.NSlots) + s];
                    if (v >= 0 && land[v] && !seen[v])
                    {
                        seen[v] = true;
                        mass.Add(v);
                    }
                }
            }
            foreach (int c in mass)
            {
                output[c] = far;
            }
        }
        return output;
    }

    // 평균 0, 표준편차 1 로 맞춥니다. 그래야 설정의 '언덕 높낮이 [m]' 가 표준편차 그대로가 됩니다.
    private static double[] Standard(double[] v)
    {
        double mean = 0.0;
        foreach (double x in v)
        {
            mean += x;
        }
        mean /= v.Length;
        double sq = 0.0;
        foreach (double x in v)
        {
            sq += (x - mean) * (x - mean);
        }
        double sd = Math.Sqrt(sq / v.Length);
        return Array.ConvertAll(v, x => sd > 0.0 ? (x - mean) / sd : 0.0);
    }
}
