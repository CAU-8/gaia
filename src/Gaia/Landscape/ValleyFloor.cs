using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.Geology;
using Gaia.Numerics;

namespace Gaia.Landscape;

/// <summary>골짜기 바닥 설정 ([valley_floor]).</summary>
public sealed record ValleyFloorSettings(
    double MinAreaM2, double WidthExponent, double WidthScale, double UpliftCoefficient, double Slope, double SmoothM, double AlluviumM);

/// <summary>골짜기 바닥 결과. 배열은 모두 (N,).</summary>
public sealed class ValleyFloorResult
{
    /// <summary>바닥을 넣고 높이를 다시 쌓은 솔버 결과. 바닥이 없으면 받은 결과 그대로입니다.</summary>
    public required SolverResult Solver { get; init; }

    /// <summary>강 옆 평평한 바닥에 놓인 칸 (강 칸은 빼고).</summary>
    public required bool[] Floor { get; init; }

    /// <summary>강 칸마다 골짜기 바닥의 폭 [m] (강이 아닌 칸은 0).</summary>
    public required double[] WidthM { get; init; }

    /// <summary>경사가 솔버의 법칙보다 완만해진 칸 (바닥 가장자리에 걸친 칸과 바닥을 건너는 지류까지).</summary>
    public required bool[] Gentle { get; init; }

    /// <summary>바닥을 덮은 흙과 자갈의 두께 [m].</summary>
    public required double AlluviumM { get; init; }

    public required OrderedDictionary<string, object?> Diag { get; init; }
}

/// <summary>
/// 강 옆의 평평한 골짜기 바닥 (docs/pipeline.md 7.8). 히어로 유역에만 둡니다.
/// </summary>
/// <remarks>
/// 솔버의 강은 아래로만 깎으므로 골짜기가 모두 V 자입니다. 실제 강은 굽이치며 옆으로도 깎아, 큰 강일수록 넓고 평평한 바닥을
/// 만듭니다. 그래서 솔버가 끝난 뒤, 강에서 바닥 폭의 절반 안에 드는 구간만 경사를 거의 평평하게 두고 높이를 출구부터 한 번 더
/// 쌓습니다. 물길 방향은 바꾸지 않습니다. 모든 칸이 물을 보내는 칸보다 높게 남으므로 웅덩이가 생기지 않습니다.
/// </remarks>
public static class ValleyFloor
{
    /// <summary>본류로 볼 넓이의 배수: 상류 넓이가 이 배 넘게 큰 강의 바닥만 지류의 강바닥을 평평하게 합니다.</summary>
    private const double MainStemRatio = 2.0;

    /// <summary>바닥 폭 밖으로 이만큼까지 떨어진 곳에서 강에 닿는 칸만 그 강의 비탈로 봅니다 [칸].</summary>
    private const double JoinCells = 4.0;

    /// <summary>설정 [valley_floor] 를 읽어 검사합니다. 절이 없거나 enabled 가 false 이면 null.</summary>
    public static ValleyFloorSettings? Settings(Config cfg)
    {
        if (!cfg.Contains("valley_floor") || !cfg.B("valley_floor.enabled"))
        {
            return null;
        }
        var st = new ValleyFloorSettings(
            cfg.F("valley_floor.min_drainage_area_m2"), cfg.F("valley_floor.width_exponent"), cfg.F("valley_floor.width_scale"),
            cfg.F("valley_floor.uplift_coefficient"), cfg.F("valley_floor.slope"), cfg.F("valley_floor.smooth_m"),
            cfg.F("valley_floor.alluvium_m"));
        if (!(st.MinAreaM2 > 0.0 && st.WidthExponent > 0.0 && st.WidthExponent < 1.0 && st.WidthScale >= 0.0
            && st.UpliftCoefficient > 0.0 && st.Slope > 0.0 && st.SmoothM >= 0.0 && st.AlluviumM >= 0.0))
        {
            throw new ArgumentException(
                "valley_floor 는 min_drainage_area_m2 > 0, 0 < width_exponent < 1, width_scale ≥ 0, uplift_coefficient > 0, slope > 0, "
                + $"smooth_m ≥ 0, alluvium_m ≥ 0 이어야 합니다. 받은 값: min_drainage_area_m2 {st.MinAreaM2}, width_exponent {st.WidthExponent}, "
                + $"width_scale {st.WidthScale}, uplift_coefficient {st.UpliftCoefficient}, slope {st.Slope}, smooth_m {st.SmoothM}, "
                + $"alluvium_m {st.AlluviumM}");
        }
        return st;
    }

    /// <summary>
    /// 골짜기 바닥의 폭 [m]. riverWidthM: 강의 폭 [m]. areaM2: 상류 넓이 [m²]. rockCoefficient: 상류 넓이 1 km² 일 때의 폭 [m]
    /// (<see cref="Rocks.ValleyWidthM"/>). steepness: 상류 넓이로 나눈 강의 가파름 k_sn [m^0.9] (경사 × 넓이^0.45).
    /// </summary>
    /// <remarks>
    /// W = W_C + M·ln(1 + (W₀ − W_C)/M), W₀ = 계수 × (넓이 km²)^지수, M = a·넓이 ÷ k_sn (Turowski 외 2024 를 고쳐 씀).
    /// 땅이 빨리 솟아 강이 가파르면 옆으로 깎을 시간이 모자라 바닥이 좁아집니다.
    /// 예: 넓이 100 km², 강 폭 7.1 m, 계수 43, k_sn 150 이면 W₀ = 171 m, M = 65.7 m, W ≈ 89 m 입니다.
    /// </remarks>
    public static double Width(double riverWidthM, double areaM2, double rockCoefficient, double steepness, ValleyFloorSettings st)
    {
        double w0 = st.WidthScale * rockCoefficient * NpMath.Power(areaM2 / 1.0e6, st.WidthExponent);
        if (!(w0 > riverWidthM))
        {
            return riverWidthM;
        }
        double m = st.UpliftCoefficient * areaM2 / Math.Max(steepness, 1.0e-6);
        return riverWidthM + (m * Math.Log(1.0 + ((w0 - riverWidthM) / m)));
    }

    /// <summary>
    /// 골짜기 바닥을 넣습니다. isOutlet: (N,) 출구. uplift: (N,) [m/yr]. runoffEff: (N,) 유효 유출 [m/yr]. columns: 층 기둥.
    /// 설정이 없거나 구면 그래프(행성 지도)이면 아무것도 바꾸지 않습니다. 행성 지도의 칸은 골짜기보다 훨씬 큽니다.
    /// </summary>
    public static ValleyFloorResult Apply(
        CellGraph graph, SolverResult result, bool[] isOutlet, double[] uplift, double[] runoffEff, LayerColumns columns, Config cfg)
    {
        int n = graph.NCells;
        bool[] floor = new bool[n];
        double[] width = new double[n];
        var diag = new OrderedDictionary<string, object?>
        {
            ["applied"] = false,
            ["n_floor_cells"] = 0L,
            ["width_max_m"] = 0.0,
            ["removed_m3"] = 0.0,
        };
        ValleyFloorSettings? st = Settings(cfg);
        if (st is null || graph.Kind != "flat")
        {
            return new ValleyFloorResult { Solver = result, Floor = floor, WidthM = width, Gentle = floor, AlluviumM = 0.0, Diag = diag };
        }
        diag["applied"] = true;
        double[] area = EquivalentArea(result, isOutlet, runoffEff);
        width = Widths(graph, result, isOutlet, area, columns, cfg, st);
        (int[] owner, double[] ownerDist) = NearestFloor(graph, result.Receiver, area, width, st);
        long[] rcv = result.Receiver;
        double[] share = new double[n];
        double[] slope = new double[n];
        for (int c = 0; c < n; c++)
        {
            int o = owner[c];
            int r = (int)rcv[c];
            if (o < 0 || r == c)
            {
                continue;
            }
            double half = 0.5 * width[o];
            // 받는 칸까지 가는 길 가운데 바닥 위를 지나는 몫. 거리는 같은 강 칸에서 잽니다.
            double dr = owner[r] == o ? ownerDist[r] : Distance(graph, r, o);
            double dc = ownerDist[c];
            share[c] = dc > dr ? NpMath.Clip((half - dr) / (dc - dr), 0.0, 1.0) : 1.0;
            // 지류의 강바닥은 본류의 바닥을 건너는 동안 본류만큼 완만해집니다.
            slope[c] = width[c] > 0.0 ? Math.Max(result.Slope[o], st.Slope) : st.Slope;
            floor[c] = width[c] <= 0.0 && dc < half;
        }
        SolverResult lowered = Solver.WithGentleShare(graph, result, isOutlet, uplift, columns, cfg, share, slope);
        double removed = 0.0;
        for (int c = 0; c < n; c++)
        {
            removed += (result.Z[c] - lowered.Z[c]) * graph.Area[c];
        }
        diag["n_floor_cells"] = floor.LongCount(b => b);
        diag["width_max_m"] = width.Max();
        diag["removed_m3"] = removed;
        return new ValleyFloorResult { Solver = lowered, Floor = floor, WidthM = width, Gentle = Array.ConvertAll(share, v => v > 0.0), AlluviumM = st.AlluviumM, Diag = diag };
    }

    // 상류 넓이 [m²]. 유역 밖에서 들어오는 강은 유역 안의 넓이만으로는 작게 잡히므로, 유량을 유역의 평균 유출로 나눕니다.
    private static double[] EquivalentArea(SolverResult result, bool[] isOutlet, double[] runoffEff)
    {
        double sum = 0.0;
        long count = 0;
        for (int c = 0; c < isOutlet.Length; c++)
        {
            if (!isOutlet[c])
            {
                sum += runoffEff[c];
                count++;
            }
        }
        double mean = count > 0 ? sum / count : 1.0;
        return Array.ConvertAll(result.Discharge, q => q / mean);
    }

    // 강 칸마다 바닥 폭 [m]. 강을 따라 st.SmoothM 길이로 고르게 폅니다.
    private static double[] Widths(
        CellGraph graph, SolverResult result, bool[] isOutlet, double[] area, LayerColumns columns, Config cfg, ValleyFloorSettings st)
    {
        int n = graph.NCells;
        long[] rcv = result.Receiver;
        byte[] rock = Model.SurfaceRock(columns, result.Z);
        double kW = cfg.F("rivers.width_coefficient");
        double theta = cfg.F("landscape.theta");
        double[] raw = new double[n];
        for (int c = 0; c < n; c++)
        {
            if (isOutlet[c] || area[c] < st.MinAreaM2)
            {
                continue;
            }
            double river = kW * Math.Sqrt(result.Discharge[c] / Constants.SecondsPerYear);
            // k_sn = 경사 × 넓이^θ. 솔버의 k_s 는 유량으로 나눈 값이라 유출로 바꿉니다.
            double steep = Math.Max(result.Slope[c], 0.0) * NpMath.Power(area[c], theta);
            raw[c] = Width(river, area[c], Rocks.ValleyWidthM[rock[c]], steep, st);
        }
        if (!(st.SmoothM > 0.0))
        {
            return raw;
        }
        // 상류로 한 번(받는 칸의 값을 섞음), 하류로 한 번(가장 큰 지류의 값을 섞음) 훑어 평균합니다.
        double a = Math.Min(1.0, graph.Spacing / st.SmoothM);
        double[] up = (double[])raw.Clone();
        double[] down = (double[])raw.Clone();
        int[] main = new int[n];
        Array.Fill(main, -1);
        long[] order = result.Order;
        foreach (long c in order)
        {
            long r = rcv[c];
            if (raw[c] > 0.0 && r != c)
            {
                if (raw[r] > 0.0)
                {
                    up[c] = (a * raw[c]) + ((1.0 - a) * up[r]);
                }
                if (main[r] < 0 || area[c] > area[main[r]])
                {
                    main[r] = (int)c;
                }
            }
        }
        for (int k = n - 1; k >= 0; k--)
        {
            int c = (int)order[k];
            if (raw[c] > 0.0 && main[c] >= 0)
            {
                down[c] = (a * raw[c]) + ((1.0 - a) * down[main[c]]);
            }
        }
        double[] o = new double[n];
        for (int c = 0; c < n; c++)
        {
            // 합류점 위의 작은 지류가 본류의 폭을 물려받지 않게, 제 넓이로 셈한 폭의 두 배를 넘지 않습니다.
            o[c] = raw[c] > 0.0 ? Math.Min(0.5 * (up[c] + down[c]), 2.0 * raw[c]) : 0.0;
        }
        return o;
    }

    private static double Distance(CellGraph graph, int a, int b)
    {
        double dx = graph.Pos[a * 3] - graph.Pos[b * 3];
        double dy = graph.Pos[(a * 3) + 1] - graph.Pos[(b * 3) + 1];
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    /// <summary>
    /// 칸마다 바닥이 가장 깊이 들어온 강 칸(없으면 −1)과 거기까지의 거리 [m]. 그 강으로 물을 보내는 비탈의 칸만 셉니다.
    /// 능선 너머 다른 골짜기의 칸이 가까운 강의 바닥에 들면 평평한 턱이 생기기 때문입니다.
    /// </summary>
    private static (int[] Owner, double[] Dist) NearestFloor(
        CellGraph graph, long[] rcv, double[] area, double[] width, ValleyFloorSettings st)
    {
        int n = graph.NCells;
        int ny = (int)graph.Shape[0];
        int nx = (int)graph.Shape[1];
        double dx = graph.Spacing;
        int[] owner = new int[n];
        double[] dist = new double[n];
        double[] depth = new double[n];
        Array.Fill(owner, -1);
        for (int o = 0; o < n; o++)
        {
            // 바닥의 절반이 칸 절반보다 좁으면 이웃 칸에 닿지 않지만, 이웃 칸까지 가는 길의 앞부분은 평평합니다.
            double half = 0.5 * width[o];
            if (!(half > 0.0))
            {
                continue;
            }
            int reach = (int)Math.Ceiling(half / dx) + 1;
            int oj = o / nx;
            int oi = o % nx;
            for (int j = Math.Max(oj - reach, 0); j <= Math.Min(oj + reach, ny - 1); j++)
            {
                for (int i = Math.Max(oi - reach, 0); i <= Math.Min(oi + reach, nx - 1); i++)
                {
                    int c = (j * nx) + i;
                    double d = Distance(graph, c, o);
                    double inside = half - d;
                    // 길의 앞부분만 평평한 칸까지 넣으려고 이웃 한 칸(대각선)만큼 더 봅니다.
                    if (inside <= -1.5 * dx || (owner[c] >= 0 && inside <= depth[c]))
                    {
                        continue;
                    }
                    if (width[c] > 0.0 && area[o] < MainStemRatio * area[c])
                    {
                        continue;
                    }
                    if (!JoinsNear(graph, rcv, width, area, c, o, (2.0 * half) + (JoinCells * dx)))
                    {
                        continue;
                    }
                    owner[c] = o;
                    dist[c] = d;
                    depth[c] = inside;
                }
            }
        }
        return (owner, dist);
    }

    // 칸 c 의 물이 강 칸 o 의 가까이(reachM 안)에서 o 와 같은 크기의 강에 닿는지.
    private static bool JoinsNear(CellGraph graph, long[] rcv, double[] width, double[] area, int c, int o, double reachM)
    {
        int k = c;
        while (width[k] <= 0.0 || (width[c] > 0.0 && area[k] < 0.5 * area[o]))
        {
            int r = (int)rcv[k];
            if (r == k || Distance(graph, r, o) > reachM)
            {
                return false;
            }
            k = r;
        }
        return Distance(graph, k, o) <= reachM;
    }
}
