using System;
using System.Collections.Generic;
using Gaia.Core;
using Gaia.Numerics;

namespace Gaia.Geology;

/// <summary>땅을 덮은 용암층 설정 ([lava_fields]).</summary>
public sealed record LavaFieldSettings(
    double IntervalYr, double HalfLifeYr, double AreaM2, double ArcShare, double RiftShare, double FieldShare);

/// <summary>용암 대지 하나.</summary>
/// <param name="Unit">가운데를 향하는 단위 벡터.</param>
/// <param name="AgeYr">흘러나온 뒤 지난 햇수 [yr].</param>
/// <param name="AreaM2">처음 덮은 넓이 [m²] (바다와 바다 지각까지 친 원의 넓이).</param>
/// <param name="KeptM2">지금 드러난 넓이 [m²].</param>
public sealed record LavaProvince(double[] Unit, double AgeYr, double AreaM2, double KeptM2);

/// <summary>
/// 용암이 덮은 땅 (docs/pipeline.md 5.4).
/// </summary>
/// <remarks>
/// 왜 필요한가: 지구 육지의 6~7%는 화산암입니다 (Dürr 외 2005, Hartmann &amp; Moosdorf 2012). 화산호의 지층에만 화산암을 두면
/// 솟는 땅이 깎이며 화산암이 먼저 없어져 0.1%만 남습니다. 게다가 데칸고원처럼 용암이 수십만 km² 를 덮은 땅이 하나도 없습니다.
/// 네 곳에 둡니다.
/// 1. 용암 대지: 뜨거운 맨틀 덩어리가 올라와 한꺼번에 흘러나온 용암. 2,000만 년에 하나꼴이고 (Self 외 2014), 드러난 넓이는
///    3,600만 년마다 절반이 됩니다 (Park 외 2021 의 대지 13곳에 맞춘 값). 처음 넓이의 가운데값은 110만 km² 입니다.
/// 2. 화산호: 해구를 따라 선 화산의 용암.
/// 3. 열곡: 대륙이 갈라지는 선의 용암.
/// 4. 흩어진 용암 벌판: 판의 안쪽에 있는 폭 수십 km 의 용암.
/// 2~4 는 띠 안에서 노이즈가 큰 칸부터 정한 몫만큼 덮습니다. 몫은 Dessert 외 2003 의 넓이에 맞춘 가정입니다.
/// 용암층의 바닥은 지표에서 두께만큼 아래입니다. 용암은 화강암보다 잘 깎이므로 솔버에는 용암이 덮은 칸의 암석을 모두 화산암으로
/// 주고, 바닥은 솔버가 끝난 뒤 그 지표에서 잽니다. 그래야 땅이 깎이며 용암층이 통째로 사라지지 않습니다.
/// </remarks>
public static class LavaFields
{
    /// <summary>용암층 두께를 담는 필드 이름 [m]. 용암이 없으면 0 입니다.</summary>
    public const string ThicknessField = "lava_thickness_m";

    /// <summary>용암층 바닥의 높이를 담는 필드 이름 [m]. 이보다 높은 땅은 화산암입니다. 용암이 없는 칸에서는 어느 산보다 높습니다.</summary>
    public const string BaseField = "lava_base_m";

    /// <summary>용암 대지의 가장 두꺼운 곳 [m] (지구의 한 자리 두께 1~3 km, Self 외 2014).</summary>
    public const double ProvinceMaxM = 1_800.0;

    /// <summary>화산호·열곡·용암 벌판의 가장 두꺼운 곳 [m] (가정).</summary>
    public const double FieldMaxM = 500.0;

    /// <summary>용암이 없는 칸의 값 [m]. 이웃한 용암과 섞어 읽을 때 경계가 매끈하도록 아주 낮은 음수를 씁니다.</summary>
    public const double None = -10_000.0;

    // 용암 대지를 찾는 옛날의 끝 [yr]. 이보다 오래된 대지는 거의 다 깎였습니다.
    private const double OldestYr = 3.0e8;
    private const double AreaSpread = 0.9;
    private const double AreaMinM2 = 0.2e12;
    private const double AreaMaxM2 = 6.0e12;

    // 용암 대지 가운데 대륙이 갈라지는 선 가까이에 생기는 몫과 그 거리 [m] (가정).
    private const double NearRiftShare = 0.65;
    private const double NearRiftM = 1.0e6;

    // 덮은 띠의 폭 [m]: 화산호는 가운데에서 한쪽, 열곡은 갈라지는 선에서 한쪽. 케냐 열곡의 용암은 폭 200~400 km 입니다.
    private const double ArcHalfM = 1.0e5;
    private const double RiftHalfM = 1.5e5;

    // 점수 1 이 용암층 두께 몇 m 인지. 대지의 가장자리가 1 km 에 약 4 m 씩 얇아집니다 (반지름 600 km 일 때).
    private const double ProvinceSlopeM = 2_500.0;
    private const double FieldSlopeM = 700.0;
    private const double WideWaveM = 9.0e5;
    private const double FineWaveM = 3.0e5;
    private const long StreamProvince = 9301;
    private const long StreamWide = 9302;
    private const long StreamFine = 9303;
    private const int SiteTries = 400;

    /// <summary>설정 [lava_fields] 를 읽어 검사합니다. 절이 없거나 enabled 가 false 이면 null.</summary>
    public static LavaFieldSettings? Settings(Config cfg)
    {
        if (!cfg.Contains("lava_fields") || !cfg.B("lava_fields.enabled"))
        {
            return null;
        }
        var st = new LavaFieldSettings(
            cfg.F("lava_fields.province_interval_myr") * 1.0e6, cfg.F("lava_fields.province_half_life_myr") * 1.0e6,
            cfg.F("lava_fields.province_area_m2"), cfg.F("lava_fields.arc_share"), cfg.F("lava_fields.rift_share"),
            cfg.F("lava_fields.field_share"));
        static bool Share(double v) => v >= 0.0 && v <= 1.0;
        if (!(st.IntervalYr > 0.0 && st.HalfLifeYr > 0.0 && st.AreaM2 > 0.0 && Share(st.ArcShare) && Share(st.RiftShare) && Share(st.FieldShare)))
        {
            throw new ArgumentException(
                "lava_fields 는 province_interval_myr > 0, province_half_life_myr > 0, province_area_m2 > 0, 0 ≤ arc_share, rift_share, "
                + $"field_share ≤ 1 이어야 합니다. 받은 값: province_interval_myr {st.IntervalYr / 1e6}, province_half_life_myr "
                + $"{st.HalfLifeYr / 1e6}, province_area_m2 {st.AreaM2}, arc_share {st.ArcShare}, rift_share {st.RiftShare}, field_share {st.FieldShare}");
        }
        return st;
    }

    /// <summary>
    /// 칸마다 용암층 두께 [m] (0 이하이면 없음)와 용암 대지 목록. 설정이 없으면 null. fields 에는 is_ocean, crust_type, subduction_side,
    /// dist_convergent_m, dist_arc_m, dist_divergent_m 이 있어야 합니다.
    /// </summary>
    public static (double[] ThicknessM, List<LavaProvince> Provinces)? Place(CellGraph graph, FieldSet fields, Config cfg)
    {
        LavaFieldSettings? st = Settings(cfg);
        if (st is null)
        {
            return null;
        }
        int n = graph.NCells;
        double radius = graph.R!.Value;
        long seed = cfg.I("planet.seed");
        double[] unit = graph.Unit();
        bool[] ocean = fields.Get<bool>("is_ocean");
        byte[] crust = fields.Get<byte>("crust_type");
        sbyte[] side = fields.Get<sbyte>("subduction_side");
        double[] conv = fields.GetFloat64("dist_convergent_m");
        double[] arc = fields.GetFloat64("dist_arc_m");
        double[] div = fields.GetFloat64("dist_divergent_m");
        double[] wide = Standard(Noise.Fbm3(unit, NoiseSeed(seed, StreamWide), 4, frequency: radius / WideWaveM), graph, ocean);
        double[] fine = Standard(Noise.Fbm3(unit, NoiseSeed(seed, StreamFine), 4, frequency: radius / FineWaveM), graph, ocean);
        double[] output = new double[n];
        Array.Fill(output, None);

        bool Continent(int c) => !ocean[c] && crust[c] == 1;
        Cover(graph, output, fine, c => !ocean[c] && side[c] == 1 && Math.Abs(conv[c] - arc[c]) < ArcHalfM, st.ArcShare);
        Cover(graph, output, fine, c => Continent(c) && div[c] < RiftHalfM, st.RiftShare);
        // 흩어진 벌판은 띠와 다른 노이즈를 써야 같은 자리에 몰리지 않습니다.
        Cover(graph, output, Array.ConvertAll(fine, v => -v), Continent, st.FieldShare);

        var provinces = new List<LavaProvince>();
        int nFace = (int)graph.Shape[1];
        double t = 0.0;
        for (long k = 0; ; k++)
        {
            double U(int q) => Hashing.HashUnit(seed, StreamProvince, (k * 1000) + q);
            // 사이 간격이 지수 분포이면 개수는 푸아송 분포입니다.
            t += -Math.Log(1.0 - U(0)) * st.IntervalYr;
            if (t > OldestYr)
            {
                break;
            }
            double z = Math.Sqrt(-2.0 * Math.Log(1.0 - U(1))) * Math.Cos(2.0 * Math.PI * U(2));
            double area = Math.Clamp(st.AreaM2 * Math.Exp(AreaSpread * z), AreaMinM2, AreaMaxM2);
            bool nearRift = U(3) < NearRiftShare;
            double[]? site = null;
            for (int q = 0; q < SiteTries && site is null; q++)
            {
                double pz = (2.0 * U(10 + (2 * q))) - 1.0;
                double lon = 2.0 * Math.PI * U(11 + (2 * q));
                double rxy = Math.Sqrt(Math.Max(1.0 - (pz * pz), 0.0));
                double[] p = [rxy * Math.Cos(lon), rxy * Math.Sin(lon), pz];
                int c = Cubesphere.CellOf(p[0], p[1], p[2], nFace);
                if (Continent(c) && (!nearRift || div[c] < NearRiftM))
                {
                    site = p;
                }
            }
            if (site is null)
            {
                continue;
            }
            double r = Math.Sqrt(area / Math.PI);
            double[] score = new double[n];
            Parallelism.For(0, n, c =>
            {
                double dx = unit[c * 3] - site[0];
                double dy = unit[(c * 3) + 1] - site[1];
                double dz = unit[(c * 3) + 2] - site[2];
                double d = 2.0 * radius * Math.Asin(Math.Min(0.5 * Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz)), 1.0));
                score[c] = 1.0 - (d / r) + (0.18 * wide[c]);
            });
            // 처음 덮은 땅 가운데 드러난 몫만 남깁니다. 가장자리부터, 그리고 노이즈가 작은 곳(강이 깎은 곳으로 봄)부터 사라집니다.
            double exposed = NpMath.Power(2.0, -t / st.HalfLifeYr);
            double kept = Cover(
                graph, output, score, c => Continent(c) && score[c] > 0.0, exposed, ProvinceSlopeM, ProvinceMaxM, c => 0.12 * fine[c]);
            if (kept > 0.0)
            {
                provinces.Add(new LavaProvince(site, t, area, kept));
            }
        }
        return (output, provinces);
    }

    /// <summary>바닥이 baseM [m] 인 용암층을 얹은 기둥. 바닥보다 높은 곳은 모두 화산암입니다.</summary>
    public static LayerColumns WithLava(LayerColumns columns, double[] baseM) =>
        columns.WithCover(Rocks.Volcanic, Array.ConvertAll(baseM, _ => true), baseM);

    /// <summary>솔버에 주는 기둥: 용암이 덮은 칸은 어느 높이에서나 화산암입니다.</summary>
    public static LayerColumns ForSolver(LayerColumns columns, double[] thicknessM)
    {
        double[] bottom = new double[thicknessM.Length];
        Array.Fill(bottom, -1.0e6);
        return columns.WithCover(Rocks.Volcanic, Array.ConvertAll(thicknessM, v => v > 0.0), bottom);
    }

    private static long NoiseSeed(long seed, long stream) => (long)(Hashing.Hash3(seed, stream, 0) >> 33);

    // 육지에서 평균 0, 표준편차 1 이 되게 맞춘 노이즈.
    private static double[] Standard(double[] x, CellGraph graph, bool[] ocean)
    {
        double w = 0.0;
        double s = 0.0;
        double s2 = 0.0;
        for (int c = 0; c < x.Length; c++)
        {
            if (!ocean[c])
            {
                w += graph.Area[c];
                s += graph.Area[c] * x[c];
                s2 += graph.Area[c] * x[c] * x[c];
            }
        }
        double mean = w > 0.0 ? s / w : 0.0;
        double sd = w > 0.0 ? Math.Sqrt(Math.Max((s2 / w) - (mean * mean), 1e-30)) : 1.0;
        return Array.ConvertAll(x, v => (v - mean) / sd);
    }

    // pick 이 참인 칸을 점수(와 extra)가 큰 쪽부터 넓이의 share 만큼 용암으로 덮습니다. 이미 더 두꺼운 용암이 있으면 그대로 둡니다. 반환: 덮은 넓이 [m²].
    private static double Cover(
        CellGraph graph, double[] output, double[] score, Func<int, bool> pick, double share, double slopeM = FieldSlopeM,
        double maxM = FieldMaxM, Func<int, double>? extra = null)
    {
        var cells = new List<(double Score, int Cell)>();
        double total = 0.0;
        for (int c = 0; c < output.Length; c++)
        {
            if (pick(c))
            {
                cells.Add((score[c] + (extra is null ? 0.0 : extra(c)), c));
                total += graph.Area[c];
            }
        }
        if (cells.Count == 0 || !(share > 0.0))
        {
            return 0.0;
        }
        cells.Sort((a, b) => a.Score != b.Score ? b.Score.CompareTo(a.Score) : a.Cell.CompareTo(b.Cell));
        double kept = 0.0;
        int k = 0;
        while (k < cells.Count && kept < share * total)
        {
            kept += graph.Area[cells[k++].Cell];
        }
        double cut = k < cells.Count ? cells[k].Score : cells[^1].Score - 1e-6;
        foreach ((double v, int c) in cells)
        {
            output[c] = Math.Max(output[c], Math.Min(slopeM * (v - cut), maxM));
        }
        return kept;
    }
}
