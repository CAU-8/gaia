using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Gaia.Core;
using Gaia.Geology;
using Gaia.Hydro;
using Gaia.Numerics;
using Gaia.Planet;

namespace Gaia.Landscape;

/// <summary>히어로 유역에 놓을 화산과 그 가운데의 자리 (히어로 국소 좌표, 동쪽·북쪽 [m]).</summary>
public sealed record SiteVolcano(Volcano Volcano, double X, double Y);

/// <summary>용암 동굴 하나의 길. Points 는 (동쪽, 북쪽, 가운데 높이, 반지름) [m] 을 잇달아 적은 배열입니다.</summary>
public sealed record LavaTube(long VolcanoId, double[] Points)
{
    public int NPoints => Points.Length / 4;
}

/// <summary>화산을 얹은 결과 (<see cref="VolcanicCones.Apply"/>).</summary>
public sealed class ConeResult
{
    /// <summary>화산을 얹고 깎은 지표 [m] (N,).</summary>
    public required double[] Z { get; init; }

    /// <summary>깎이고 남은 화산의 두께 [m] (N,). 화산 밖은 0.</summary>
    public required double[] Thickness { get; init; }

    /// <summary>화산을 얹기 전의 지표 [m] (N,).</summary>
    public required double[] Base { get; init; }

    public required List<SiteVolcano> Placed { get; init; }

    public required List<LavaTube> Tubes { get; init; }

    /// <summary>출구를 덮어 놓지 않은 화산 수.</summary>
    public required int NSkipped { get; init; }

    /// <summary>놓은 화산의 처음 부피 [m³] 와 깎여 나간 부피 [m³].</summary>
    public required double BuiltM3 { get; init; }

    public required double ErodedM3 { get; init; }
}

/// <summary>
/// 화산 원뿔을 지표에 얹고 나이만큼 깎습니다 (docs/pipeline.md 7.6).
/// </summary>
/// <remarks>
/// 화산은 수십만 년 만에 자라고 그 뒤로 깎이기만 하므로, 솟는 속도와 깎는 속도가 같은 땅(정상상태)이 아닙니다. 그래서 솔버로 풀지 않고
/// 솔버가 끝난 지표에 원뿔을 더한 뒤, 강이 깎는 식(E = K·Q^(nθ)·S^n)을 나이만큼 네 번에 나누어 풉니다. 한 번은 하류 칸부터
/// 차례로 d + a·d^n = b 를 푸는 것이라 반복 계산이 작습니다: d 는 아래 칸과의 높이 차, b 는 깎이기 전의 높이 차(에 그동안 솟은 높이를
/// 더한 것), a = K·T·Q^(nθ) ÷ dx^n 입니다. 화산이 덮은 칸만 바꾸고, 화산을 얹기 전의 지표보다 낮게 깎지는 않습니다.
/// 예: K·T·Q^(nθ) ÷ dx² = 0.1 이고 b = 10 m 면 d + 0.1·d² = 10 에서 d ≈ 6.2 m, 곧 3.8 m 가 깎입니다.
/// </remarks>
public static class VolcanicCones
{
    /// <summary>나이를 나누는 몫. 앞쪽을 잘게 나누어 도랑이 자리 잡는 과정을 담습니다 (8번 이상 나눈 것과 깎인 양이 약 3%p 안).</summary>
    private static readonly double[] Steps = [0.125, 0.125, 0.25, 0.5];

    /// <summary>비탈에 더하는 울퉁불퉁함의 높이와 파장 [m] (가정). 매끈한 원뿔에서 물길이 격자의 여덟 방향으로만 뻗는 것을 막습니다.</summary>
    public const double RoughnessM = 8.0;
    public const double RoughnessWavelengthM = 400.0;

    /// <summary>이보다 얇은 화산암은 두지 않습니다 [m].</summary>
    public const double MinThicknessM = 1.0;

    /// <summary>용암이 골짜기를 따라 내려갈 수 있는 거리 ÷ 밑면 반지름.</summary>
    public const double SpillReach = 2.0;

    /// <summary>용암 동굴 천장의 두께 [m] (하와이에서 잰 1.4~3.6 m 의 가운데).</summary>
    public const double TubeRoofM = 2.5;

    /// <summary>용암 동굴의 반지름 [m]. 화구에서 1 km 안은 넓고, 완만한 곳은 낮습니다. 2 m 는 메시가 그리는 가장 가는 관입니다.</summary>
    public const double TubeRadiusVentM = 4.5;
    public const double TubeRadiusM = 2.5;
    public const double TubeRadiusFlatM = 2.0;
    public const double TubeVentReachM = 1_000.0;

    /// <summary>이보다 완만한 땅에서는 용암이 빠지지 않아 굴이 비지 않습니다 (1°, Kauahikaua 외 1998).</summary>
    public const double TubeMinSlope = 0.0175;
    public const double TubeFlatSlope = 0.035;

    /// <summary>용암 동굴 길이의 분포: 로그 정규의 퍼짐과 가장 긴 길이 ÷ 가운데값 (가정).</summary>
    public const double TubeLengthSpread = 0.7;
    public const double TubeLengthMaxRatio = 8.0;

    private const double TubeStepM = 25.0;
    private const double TubeSlopeWindowM = 500.0;
    private const double TubeTurn = 0.15;
    private const int MaxTubesPerVolcano = 24;

    private const long StreamRough = 9111;
    private const long StreamTube = 9112;

    /// <summary>화산의 밑면과 유역의 변 사이에 두는 거리 [m]. 그 사이로 비탈에서 내려온 물이 안쪽으로 돌아 나갑니다 (가정).</summary>
    public const double EdgeMarginM = 1_000.0;

    /// <summary>
    /// 히어로 유역 안에 있는 화산을 행성 지도에서 찾습니다. 밑면이 유역의 변에 잘리는 화산은 <see cref="AwayFromEdge"/> 로 안쪽에 옮깁니다.
    /// 가운데가 유역 밖에 있는 화산은 넣지 않습니다.
    /// </summary>
    public static List<SiteVolcano> InHero(PlanetState planet, Hero.HeroSite site, Config cfg)
    {
        var o = new List<SiteVolcano>();
        VolcanoSettings? st = Volcanoes.Settings(cfg);
        if (st is null || !planet.Fields.Contains("volcano_count"))
        {
            return o;
        }
        (int side, double dx) = Hero.Domain.HeroGridSize(cfg);
        double half = 0.5 * side * dx;
        double radius = cfg.F("planet.radius_m");
        byte[] count = planet.Fields.Get<byte>("volcano_count");
        double[] pos = planet.Graph.Pos;
        // 유역의 모서리에서 칸 하나보다 먼 칸은 보지 않습니다.
        double cos = Math.Cos(Math.Min(((half * Math.Sqrt(2.0)) + planet.Graph.Spacing) / radius, 1.5));
        for (int c = 0; c < planet.Graph.NCells; c++)
        {
            if (count[c] == 0
                || ((pos[c * 3] * site.CenterUnit[0]) + (pos[(c * 3) + 1] * site.CenterUnit[1]) + (pos[(c * 3) + 2] * site.CenterUnit[2])) < cos * radius)
            {
                continue;
            }
            foreach (Volcano v in Volcanoes.InCell(planet.Graph, planet.Fields, c, st, cfg.I("planet.seed")))
            {
                (double x, double y) = Hero.Domain.UnitToLocal(site, v.Unit, radius);
                if (Math.Abs(x) < half && Math.Abs(y) < half)
                {
                    o.Add(new SiteVolcano(v, AwayFromEdge(x, v.BaseRadiusM, half), AwayFromEdge(y, v.BaseRadiusM, half)));
                }
            }
        }
        return o;
    }

    /// <summary>
    /// 화산 가운데의 좌표 v [m] 를 밑면이 유역의 변에 닿지 않는 자리로 옮깁니다. half: 유역 한 변의 절반 [m]. 변에 잘린 화산을 그대로 두면
    /// 비탈의 물이 지도 밖으로 나가지 못하고 변을 따라 흐릅니다. 행성 지도의 한 칸(약 20 km) 안에서 화산의 자리는 무작위로 정한 값이므로,
    /// 몇 km 옮겨도 행성 지도와 어긋나지 않습니다. 예: half 16 km, 밑면 반지름 3.3 km 이면 가운데는 변에서 4.3 km 넘게 떨어집니다.
    /// </summary>
    public static double AwayFromEdge(double v, double baseRadiusM, double half)
    {
        double limit = Math.Max(half - baseRadiusM - EdgeMarginM, 0.0);
        return Math.Clamp(v, -limit, limit);
    }

    /// <summary>
    /// 화산을 얹고 깎습니다. z: 솔버·선상지·둑까지 끝난 지표. receiver: 솔버가 정한 물길. runoffEff, uplift: (N,). 화산이 하나도 없으면 null.
    /// </summary>
    public static ConeResult? Apply(
        CellGraph graph, double[] z, bool[] isOutlet, long[] receiver, double[] runoffEff, double[] uplift, double[]? extraInflow,
        IReadOnlyList<SiteVolcano> volcanoes, Config cfg)
    {
        VolcanoSettings? st = Volcanoes.Settings(cfg);
        if (st is null || volcanoes.Count == 0)
        {
            return null;
        }
        int n = graph.NCells;
        double[] pos = graph.Pos;
        // 오래된 화산부터 하나씩 얹습니다. 출구를 덮는 화산은 유역의 물이 빠질 곳을 막으므로 놓지 않습니다.
        var placed = new List<SiteVolcano>();
        double[] zc = (double[])z.Clone();
        double[] age = new double[n];
        foreach (SiteVolcano s in volcanoes.OrderByDescending(v => v.Volcano.AgeYr).ThenBy(v => v.Volcano.Id))
        {
            double[] thickness = Bury(graph, zc, s);
            bool covers = false;
            bool any = false;
            for (int c = 0; c < n; c++)
            {
                covers |= isOutlet[c] && thickness[c] > MinThicknessM;
                any |= thickness[c] > MinThicknessM;
            }
            if (covers || !any)
            {
                continue;
            }
            placed.Add(s);
            for (int c = 0; c < n; c++)
            {
                if (thickness[c] > 0.0)
                {
                    zc[c] += thickness[c];
                    age[c] = s.Volcano.AgeYr;
                }
            }
        }
        if (placed.Count == 0)
        {
            return null;
        }
        long seed = cfg.I("planet.seed");
        double[] pts = new double[n * 3];
        for (int c = 0; c < n; c++)
        {
            pts[c * 3] = pos[c * 3] / RoughnessWavelengthM;
            pts[(c * 3) + 1] = pos[(c * 3) + 1] / RoughnessWavelengthM;
        }
        double[] rough = Noise.Fbm3(pts, (long)(Hashing.Hash3(seed, StreamRough, 0) >> 33), 3);
        double[] built = new double[n];
        bool[] cone = new bool[n];
        double[] weight = new double[n];
        for (int c = 0; c < n; c++)
        {
            double t = zc[c] - z[c];
            // 가장자리에서는 울퉁불퉁함도 0 으로 줄여 둘레의 땅과 매끈하게 잇습니다.
            t = t > 0.0 ? Math.Max(t + (RoughnessM * rough[c] * Math.Min(t / 50.0, 1.0)), 0.0) : 0.0;
            cone[c] = t > MinThicknessM && !isOutlet[c];
            built[c] = cone[c] ? t : 0.0;
            zc[c] = z[c] + built[c];
            weight[c] = (graph.Area[c] * runoffEff[c]) + (extraInflow is null ? 0.0 : extraInflow[c]);
        }
        List<LavaTube> tubes = TraceTubes(graph, zc, placed, st, seed);

        double exponent = cfg.F("landscape.slope_exponent_n");
        double theta = cfg.F("landscape.theta");
        // 식의 K 는 k_ref 의 정의(융기 U_ref 와 균형을 이루는 강 가파름)에서 나옵니다: K = U_ref·(암석 배율)·(k_ref)^(−n).
        double k = cfg.F("landscape.u_ref_m_per_yr") * Rocks.KMult[Rocks.Volcanic] * st.YoungErodibility
            / Math.Pow(cfg.F("landscape.k_ref"), exponent);
        double sCrit = Rocks.SCrit[Rocks.Volcanic];
        foreach (double part in Steps)
        {
            (long[] rcv, long[] order) = Pipeline.RerouteReceivers(graph, zc, isOutlet, receiver, cone, cfg);
            double[] q = AccumulateModule.Accumulate(rcv, order, weight);
            foreach (long lc in order)
            {
                int c = (int)lc;
                int r = (int)rcv[c];
                if (!cone[c] || r == c)
                {
                    continue;
                }
                double dt = part * age[c];
                double dist = SlotDistance(graph, c, r);
                double b = zc[c] - zc[r];
                if (b <= 0.0)
                {
                    continue;
                }
                double a = k * dt * Math.Pow(Math.Max(q[c], 0.0), theta * exponent) / Math.Pow(dist, exponent);
                double d = Math.Min(Drop(a, b + (Math.Max(uplift[c], 0.0) * dt), exponent), sCrit * dist);
                // 능선은 물이 적어 솟는 만큼 깎이지 않는 것으로 나옵니다. 둘레 땅은 솟는 만큼 깎여 제자리이므로 화산도 높아지지 않게 합니다.
                zc[c] = Math.Max(Math.Min(zc[r] + d, zc[c]), z[c]);
            }
        }
        double[] thick = new double[n];
        double sumBuilt = 0.0;
        double sumEroded = 0.0;
        for (int c = 0; c < n; c++)
        {
            double t = zc[c] - z[c];
            thick[c] = cone[c] && t > MinThicknessM ? t : 0.0;
            zc[c] = z[c] + thick[c];
            sumBuilt += built[c] * graph.Area[c];
            sumEroded += (built[c] - thick[c]) * graph.Area[c];
        }
        return new ConeResult
        {
            Z = zc,
            Thickness = thick,
            Base = z,
            Placed = placed,
            Tubes = tubes,
            NSkipped = volcanoes.Count - placed.Count,
            BuiltM3 = sumBuilt,
            ErodedM3 = sumEroded,
        };
    }

    /// <summary>
    /// 화산이 골짜기를 막아 생긴 호수를 강이 실어 온 흙으로 메웁니다. zc: 화산까지 얹은 높이 [m], sedimentM3PerYr: 솔버가 구한 흙의 양.
    /// 흙의 부피 = 그 호수로 드는 가장 큰 흙의 양 × 화산의 나이입니다. 호수보다 많으면 넘치는 자리에서 멀어질수록 FillSlope 안팎으로 높아지는
    /// 평지로 메우고, 적으면 아래부터 채워 얕은 호수로 남깁니다. 예: 한 해 15만 m³ 가 드는 부피 15 km³ 의 호수는 10만 년이면 다 메워집니다.
    /// 반환: (메운 높이, 메운 칸).
    /// </summary>
    public static (double[] Z, bool[] Filled) FillLakes(CellGraph graph, double[] zc, bool[] isOutlet, ConeResult cones, double[] sedimentM3PerYr, long seed)
    {
        int n = graph.NCells;
        double[] z = (double[])zc.Clone();
        bool[] filled = new bool[n];
        double[] level = Depressions.FillDepressions(zc, graph.Nbr, isOutlet);
        int[] pond = new int[n];
        var full = new Queue<int>();
        for (int s = 0; s < n; s++)
        {
            if (pond[s] != 0 || !(level[s] > zc[s]))
            {
                continue;
            }
            var cells = new List<int> { s };
            pond[s] = 1;
            double sediment = 0.0;
            double volume = 0.0;
            bool dammed = false;
            for (int k = 0; k < cells.Count; k++)
            {
                int c = cells[k];
                // 화산이 덮은 칸의 값은 묻힌 옛 강의 것이라 세지 않습니다. 그래서 꼭대기의 분화구 호수는 메워지지 않습니다.
                sediment = cones.Thickness[c] > 0.0 ? sediment : Math.Max(sediment, sedimentM3PerYr[c]);
                volume += (level[c] - zc[c]) * graph.Area[c];
                dammed |= cones.Thickness[c] > 0.0;
                for (int e = c * CellGraph.NSlots; e < (c + 1) * CellGraph.NSlots; e++)
                {
                    int m = graph.Nbr[e];
                    dammed |= m >= 0 && cones.Thickness[m] > 0.0;
                    if (m >= 0 && pond[m] == 0 && level[m] > zc[m])
                    {
                        pond[m] = 1;
                        cells.Add(m);
                    }
                }
            }
            double budget = dammed ? sediment * AgeNear(graph, cones, cells[0]) : 0.0;
            if (budget >= volume && budget > 0.0)
            {
                foreach (int c in cells)
                {
                    pond[c] = 2;
                    full.Enqueue(c);
                }
                continue;
            }
            if (!(budget > 0.0))
            {
                continue;
            }
            // 흙이 모자라면 낮은 칸부터 같은 높이로 채웁니다.
            cells.Sort((a, b) => zc[a] != zc[b] ? zc[a].CompareTo(zc[b]) : a.CompareTo(b));
            double top = zc[cells[0]];
            double area = 0.0;
            foreach (int c in cells)
            {
                double need = area * (zc[c] - top);
                if (need >= budget)
                {
                    break;
                }
                budget -= need;
                top = zc[c];
                area += graph.Area[c];
            }
            top += budget / area;
            foreach (int c in cells)
            {
                if (zc[c] < top)
                {
                    z[c] = top;
                    filled[c] = true;
                }
            }
        }
        if (full.Count == 0)
        {
            return (z, filled);
        }
        (double[] flat, bool[] raised) = Depressions.FillAlluvial(zc, graph.Nbr, graph.Dist, isOutlet, PlainSlope(graph, seed));
        while (full.TryDequeue(out int c))
        {
            z[c] = Math.Max(flat[c], zc[c]);
            filled[c] = z[c] > zc[c];
            for (int e = c * CellGraph.NSlots; e < (c + 1) * CellGraph.NSlots; e++)
            {
                int m = graph.Nbr[e];
                if (m >= 0 && pond[m] == 0 && raised[m])
                {
                    pond[m] = 2;
                    full.Enqueue(m);
                }
            }
        }
        return (z, filled);
    }

    /// <summary>골짜기를 메운 흙이 넘치는 자리에서 멀어지며 높아지는 경사 [m/m] (가정). 모래와 자갈로 메운 넓은 골짜기의 경사입니다.</summary>
    public const double FillSlope = 2.0e-3;

    // 메운 평지의 경사 (N,). 경사가 어디나 같으면 강이 격자의 여덟 방향으로 곧게 흐릅니다. 진짜 평지에는 옛 물길과 모래 둔덕이 있어 자리마다
    // 다르므로, 파장 PlainWaveM 의 노이즈로 약 3분의 1 배에서 3배까지 바꿉니다. 유역의 변 가까이는 더 높여, 강이 변을 따라 흐르지 않게 합니다.
    private static double[] PlainSlope(CellGraph graph, long seed)
    {
        double[] rough = Noise.Fbm3(graph.Pos, (long)(Hashing.Hash3(seed, StreamPlain, 0) >> 33), 3, frequency: 1.0 / PlainWaveM);
        double half = 0.0;
        foreach (double v in graph.Pos)
        {
            half = Math.Max(half, Math.Abs(v));
        }
        double[] slope = new double[graph.NCells];
        for (int c = 0; c < slope.Length; c++)
        {
            double edge = half - Math.Max(Math.Abs(graph.Pos[c * 3]), Math.Abs(graph.Pos[(c * 3) + 1]));
            slope[c] = FillSlope * Math.Exp(NpMath.Clip(4.0 * rough[c], -1.1, 1.1)) * (1.0 + (4.0 * Math.Max(1.0 - (edge / EdgeMarginM), 0.0)));
        }
        return slope;
    }

    private const double PlainWaveM = 500.0;
    private const long StreamPlain = 9113;

    // 칸 c 에서 가운데가 가장 가까운 화산의 나이 [yr].
    private static double AgeNear(CellGraph graph, ConeResult cones, int c) => cones.Placed
        .MinBy(v => double.Hypot(graph.Pos[c * 3] - v.X, graph.Pos[(c * 3) + 1] - v.Y))!.Volcano.AgeYr;

    /// <summary>
    /// 화산 하나가 지금의 땅 z 를 덮는 두께 [m] (N,). 용암은 골짜기를 메우고 높은 봉우리는 남기므로, 두께를 땅에 그대로 더하지 않고
    /// 겉면이 매끈한 원뿔이 되게 합니다: 두께 = max(바닥 높이 + 겉면 곡선 − 땅 높이, 0). 바닥 높이는 유역 안의 부피가 평평한 땅에
    /// 놓았을 때와 같아지는 값을 반씩 나누며 찾습니다. 평평한 땅에서는 바닥 높이가 그 땅의 높이입니다.
    /// </summary>
    public static double[] Bury(CellGraph graph, double[] z, SiteVolcano s)
    {
        int n = graph.NCells;
        double[] thickness = new double[n];
        var cells = new List<int>();
        var surface = new List<double>();
        double target = 0.0;
        double reach = SpillReach * s.Volcano.BaseRadiusM;
        double lo = double.PositiveInfinity;
        double hi = double.NegativeInfinity;
        for (int c = 0; c < n; c++)
        {
            double r = double.Hypot(graph.Pos[c * 3] - s.X, graph.Pos[(c * 3) + 1] - s.Y);
            if (r < reach)
            {
                cells.Add(c);
                surface.Add(s.Volcano.SurfaceAt(r));
                target += s.Volcano.RiseAt(r) * graph.Area[c];
                lo = Math.Min(lo, z[c]);
                hi = Math.Max(hi, z[c]);
            }
        }
        if (!(target > 0.0))
        {
            return thickness;
        }
        lo -= s.Volcano.HeightM;
        for (int it = 0; it < 40; it++)
        {
            double mid = 0.5 * (lo + hi);
            double volume = 0.0;
            for (int k = 0; k < cells.Count; k++)
            {
                volume += Math.Max(mid + surface[k] - z[cells[k]], 0.0) * graph.Area[cells[k]];
            }
            if (volume < target)
            {
                lo = mid;
            }
            else
            {
                hi = mid;
            }
        }
        for (int k = 0; k < cells.Count; k++)
        {
            thickness[cells[k]] = Math.Max((0.5 * (lo + hi)) + surface[k] - z[cells[k]], 0.0);
        }
        return thickness;
    }

    /// <summary>
    /// d + a·d^n = b 의 양수 해 [m]. n = 2 면 d = 2b ÷ (1 + √(1 + 4ab)), 그 밖에는 뉴턴 방법으로 풉니다.
    /// 예: a = 0, b = 10 이면 10. a = 0.1, b = 10, n = 2 면 약 6.18.
    /// </summary>
    public static double Drop(double a, double b, double n)
    {
        if (n == 2.0)
        {
            return 2.0 * b / (1.0 + Math.Sqrt(1.0 + (4.0 * a * b)));
        }
        // 왼쪽 식은 d 와 함께 커지고 아래로 볼록해, b 에서 시작하면 해보다 작아지지 않고 다가갑니다 (n ≥ 1).
        double d = b;
        for (int i = 0; i < 60; i++)
        {
            double p = a * Math.Pow(d, n);
            double next = d - ((d + p - b) / (1.0 + (n * p / d)));
            if (!(Math.Abs(next - d) > 1e-12 * b))
            {
                return next;
            }
            d = next;
        }
        return d;
    }

    /// <summary>
    /// 지층 맨 위에 화산암 층을 하나 더한 기둥. 화산이 덮은 칸의 층 바닥은 화산을 얹기 전의 지표이고, 나머지 칸은 지표 위에 두어
    /// 아무 곳에도 나오지 않게 합니다. z: 마지막 지표 (N,).
    /// </summary>
    public static LayerColumns WithLava(LayerColumns columns, ConeResult cones, double[] z)
    {
        int n = columns.NCells;
        int nl = columns.NLayers;
        double[] bottom = new double[n * (nl + 1)];
        byte[] rock = new byte[n * (nl + 2)];
        Parallelism.For(0, n, c =>
        {
            bottom[c * (nl + 1)] = cones.Thickness[c] > 0.0 ? cones.Base[c] : Math.Max(cones.Base[c], z[c]) + MinThicknessM;
            rock[c * (nl + 2)] = Rocks.Volcanic;
            Array.Copy(columns.Bottom, c * nl, bottom, (c * (nl + 1)) + 1, nl);
            Array.Copy(columns.Rock, c * (nl + 1), rock, (c * (nl + 2)) + 1, nl + 1);
        });
        return LayerColumns.FromColumns(bottom, rock, nl + 1);
    }

    /// <summary>점검과 굽기에 쓰는 기록: 화산의 자리·크기·나이와 용암 동굴의 길.</summary>
    public static OrderedDictionary<string, object?> Describe(ConeResult? cones)
    {
        var sites = new List<object?>();
        var tubes = new OrderedDictionary<string, object?>();
        if (cones is not null)
        {
            foreach (SiteVolcano s in cones.Placed)
            {
                Volcano v = s.Volcano;
                sites.Add(new OrderedDictionary<string, object?>
                {
                    ["id"] = v.Id,
                    ["kind"] = (long)v.Kind,
                    ["x_m"] = s.X,
                    ["y_m"] = s.Y,
                    ["age_yr"] = v.AgeYr,
                    ["height_m"] = v.HeightM,
                    ["base_radius_m"] = v.BaseRadiusM,
                    ["crater_radius_m"] = v.CraterRadiusM,
                });
            }
            foreach (LavaTube t in cones.Tubes)
            {
                tubes[tubes.Count.ToString(CultureInfo.InvariantCulture)] = new OrderedDictionary<string, object?>
                {
                    ["volcano"] = t.VolcanoId,
                    // 긴 배열은 목차에 쓸 때 크기만 남으므로 (Bundle.Jsonable) 빈칸으로 나눈 글로 적습니다.
                    ["xyzr_m"] = string.Join(' ', t.Points.Select(v => Math.Round(v, 2).ToString("R", CultureInfo.InvariantCulture))),
                };
            }
        }
        return new OrderedDictionary<string, object?>
        {
            ["n_volcanoes"] = (long)sites.Count,
            ["n_skipped_on_outlet"] = cones is null ? 0L : (long)cones.NSkipped,
            ["n_cells"] = cones is null ? 0L : (long)cones.Thickness.Count(t => t > 0.0),
            ["built_km3"] = cones is null ? 0.0 : cones.BuiltM3 / 1.0e9,
            ["eroded_fraction"] = cones is null || !(cones.BuiltM3 > 0.0) ? 0.0 : cones.ErodedM3 / cones.BuiltM3,
            ["sites"] = sites,
            ["tubes"] = tubes,
        };
    }

    /// <summary>히어로 진단에 적힌 용암 동굴의 길을 읽습니다 (<see cref="Describe"/> 의 tubes). 없는 묶음은 빈 목록.</summary>
    public static List<LavaTube> TubesFrom(OrderedDictionary<string, object?> heroDiag)
    {
        var o = new List<LavaTube>();
        if (heroDiag.GetValueOrDefault("stages") is OrderedDictionary<string, object?> stages
            && stages.GetValueOrDefault("volcanoes") is OrderedDictionary<string, object?> v
            && v.GetValueOrDefault("tubes") is OrderedDictionary<string, object?> map)
        {
            foreach (object? item in map.Values)
            {
                var t = (OrderedDictionary<string, object?>)item!;
                o.Add(new LavaTube(
                    Convert.ToInt64(t["volcano"], CultureInfo.InvariantCulture),
                    ((string)t["xyzr_m"]!).Split(' ').Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray()));
            }
        }
        return o;
    }

    private static double SlotDistance(CellGraph graph, int c, int r)
    {
        for (int s = 0; s < CellGraph.NSlots; s++)
        {
            if (graph.Nbr[(c * CellGraph.NSlots) + s] == r)
            {
                return graph.Dist[(c * CellGraph.NSlots) + s];
            }
        }
        return graph.Spacing;
    }

    // 용암 동굴의 길: 화구 가까이에서 시작해, 깎이기 전의 비탈을 따라 내려갑니다. 용암은 골짜기가 파이기 전에 흘렀기 때문입니다.
    // 방패 화산에만 두고, 화산이 오래될수록 무너져 사라진 것이 많다고 봅니다: 남은 비율 exp(−나이 ÷ tube_survival_yr) (가정).
    private static List<LavaTube> TraceTubes(CellGraph graph, double[] zc, List<SiteVolcano> placed, VolcanoSettings st, long seed)
    {
        var o = new List<LavaTube>();
        int ny = (int)graph.Shape[0];
        int nx = (int)graph.Shape[1];
        double dx = graph.Spacing;
        double Height(double x, double y)
        {
            double fx = ((x - graph.Origin.East) / dx) - 0.5;
            double fy = ((graph.Origin.North - y) / dx) - 0.5;
            int i = (int)Math.Floor(fx);
            int j = (int)Math.Floor(fy);
            if (i < 0 || j < 0 || i + 1 >= nx || j + 1 >= ny)
            {
                return double.NaN;
            }
            double tx = fx - i;
            double ty = fy - j;
            int a = (j * nx) + i;
            return ((1 - ty) * (((1 - tx) * zc[a]) + (tx * zc[a + 1]))) + (ty * (((1 - tx) * zc[a + nx]) + (tx * zc[a + nx + 1])));
        }
        foreach (SiteVolcano s in placed)
        {
            Volcano v = s.Volcano;
            if (!v.IsShield)
            {
                continue;
            }
            double U(int tube, int q) => Hashing.HashUnit(seed, StreamTube, (((v.Id * 64) + tube) * 8) + q);
            int count = Math.Min((int)Math.Round(st.TubeDensityPerM2 * Math.PI * v.BaseRadiusM * v.BaseRadiusM), MaxTubesPerVolcano);
            double alive = Math.Exp(-v.AgeYr / st.TubeSurvivalYr);
            for (int k = 0; k < count; k++)
            {
                if (U(k, 0) >= alive)
                {
                    continue;
                }
                double angle = 2.0 * Math.PI * U(k, 1);
                double start = v.CraterRadiusM + 50.0 + (0.3 * v.BaseRadiusM * U(k, 2));
                double gauss = Math.Sqrt(-2.0 * Math.Log(1.0 - U(k, 3))) * Math.Cos(2.0 * Math.PI * U(k, 4));
                double length = st.TubeLengthM * Math.Min(Math.Exp(TubeLengthSpread * gauss), TubeLengthMaxRatio);
                double ux = Math.Cos(angle);
                double uy = Math.Sin(angle);
                double x = s.X + (start * ux);
                double y = s.Y + (start * uy);
                var tops = new List<double>();
                var p = new List<double>();
                double axis = double.PositiveInfinity;
                int window = (int)(TubeSlopeWindowM / TubeStepM);
                for (double run = 0.0; run <= length; run += TubeStepM)
                {
                    double h = Height(x, y);
                    double hx = Height(x + (2.0 * dx), y) - Height(x - (2.0 * dx), y);
                    double hy = Height(x, y + (2.0 * dx)) - Height(x, y - (2.0 * dx));
                    if (!double.IsFinite(h) || !double.IsFinite(hx) || !double.IsFinite(hy)
                        || double.Hypot(x - s.X, y - s.Y) >= v.BaseRadiusM)
                    {
                        break;
                    }
                    tops.Add(h);
                    int back = Math.Max(tops.Count - 1 - window, 0);
                    double slope = tops.Count > 1 ? (tops[back] - h) / ((tops.Count - 1 - back) * TubeStepM) : TubeFlatSlope;
                    if (tops.Count > window && slope < TubeMinSlope)
                    {
                        break;
                    }
                    double r = run < TubeVentReachM ? TubeRadiusVentM : slope < TubeFlatSlope ? TubeRadiusFlatM : TubeRadiusM;
                    // 굴의 바닥은 내려가기만 합니다. 땅이 잠깐 높아지는 자리에서는 더 깊이 지나갑니다.
                    axis = Math.Min(axis, h - TubeRoofM - r);
                    p.AddRange([x, y, axis, r]);
                    double g = double.Hypot(hx, hy);
                    if (g > 0.0)
                    {
                        ux -= TubeTurn * hx / g;
                        uy -= TubeTurn * hy / g;
                        double un = double.Hypot(ux, uy);
                        (ux, uy) = un > 0.0 ? (ux / un, uy / un) : (-hx / g, -hy / g);
                    }
                    x += TubeStepM * ux;
                    y += TubeStepM * uy;
                }
                if (p.Count >= 4 * 5)
                {
                    o.Add(new LavaTube(v.Id, p.ToArray()));
                }
            }
        }
        return o;
    }
}
