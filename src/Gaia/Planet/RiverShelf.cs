using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;

namespace Gaia.Planet;

/// <summary>
/// 강이 실어 온 토사가 하구 앞바다를 메워 얕은 바다를 넓히는 일 (docs/pipeline.md 7.7).
/// </summary>
/// <remarks>
/// 왜 필요한가: 얕은 바다의 폭을 해안의 종류로만 정해, 아마존강 앞이나 작은 개울 앞이나 폭이 같았습니다.
/// 지구에서 토사를 한 해에 3억 t 넘게 내는 하구의 얕은 바다는 이웃 해안보다 약 2배 넓습니다. 1억 t 이 안 되는 강에서는 차이가 없습니다
/// (ETOPO 2022 와 RiverATLAS 로 잰 값). 강이 메울 수 있는 만큼만 메우면 이 차이가 저절로 나옵니다.
/// 토사의 양은 솔버가 푼 값(sediment_flux_m3_per_yr)을 그대로 쓰므로, 산이 빨리 솟고 유역이 넓은 강일수록 멀리까지 메웁니다.
/// </remarks>
public static class RiverShelf
{
    /// <summary>쌓인 토사가 이보다 두꺼운 칸만 땅속에 충적층을 얹습니다 [m].</summary>
    public const double MinCoverM = 1.0;

    private sealed record Settings(double DurationYr, double Trapped, double Density, double DepthM, double FrontSlope);

    /// <summary>한 하구가 메우는 가장 먼 거리 [m].</summary>
    public const double MaxReachM = 1_600_000.0;

    private static Settings? Read(Config cfg)
    {
        if (!cfg.Contains("river_shelf") || !cfg.B("river_shelf.enabled"))
        {
            return null;
        }
        double F(string key)
        {
            double v = cfg.F("river_shelf." + key);
            return double.IsFinite(v) && v > 0.0
                ? v
                : throw new ArgumentException($"river_shelf.{key} 는 0 보다 커야 합니다. 받은 값: {v}. 하구 앞바다를 메우지 않으려면 river_shelf.enabled = false 로 두세요.");
        }
        var st = new Settings(F("duration_yr"), F("trapped_fraction"), F("sediment_density"), F("depth_m"), F("front_slope"));
        double mantle = cfg.F("crust.rho_mantle");
        double water = cfg.F("crust.rho_water");
        return st.Trapped > 1.0
            ? throw new ArgumentException($"river_shelf.trapped_fraction 은 1 이하여야 합니다. 받은 값: {st.Trapped}")
            : st.Density <= water || st.Density >= mantle
            ? throw new ArgumentException($"river_shelf.sediment_density({st.Density} kg/m³)는 물({water})보다 크고 맨틀({mantle})보다 작아야 합니다.")
            : st;
    }

    /// <summary>
    /// 깎인 바위 1 m³ 가 바다 밑을 높이는 부피 [m³]. 바위가 부서져 물 섞인 흙이 되면 부피가 늘고, 그 무게로 바다 밑이 가라앉아 줄어듭니다.
    /// 예: 바위 2,800, 흙 2,300, 물 1,030, 맨틀 3,300 kg/m³ 이면 1.39 × 0.44 = 0.61 m³.
    /// </summary>
    public static double RisePerRock(double rock, double sediment, double water, double mantle) =>
        (rock - water) / (sediment - water) * (mantle - sediment) / (mantle - water);

    /// <summary>
    /// 바다 칸마다 토사가 바다 밑을 높인 양 [m]. 끄면 null 입니다.
    /// z: 해수면이 0 인 고도 [m]. receiver, sedimentFlux: 솔버가 푼 물길과 토사 [m³/yr].
    /// </summary>
    /// <remarks>
    /// 하구마다 메울 부피 = 토사 × 쌓인 햇수 × 바다 가장자리에 남는 몫 × RisePerRock. 하구에서 가까운 바다부터 수심 depth_m 까지 메우고,
    /// 앞 끝은 기울기 front_slope 로 깊은 바다에 닿습니다. 부피가 다 쓰이는 거리에서 멈춥니다. 이미 더 얕은 곳은 그대로 둡니다.
    /// 토사가 많은 하구부터 차례로 메우므로, 이웃한 하구는 앞 하구가 메운 바다 너머를 메웁니다.
    /// </remarks>
    public static double[]? Fill(CellGraph graph, double[] z, bool[] ocean, long[] receiver, double[] sedimentFlux, Config cfg)
    {
        Settings? st = Read(cfg);
        if (st is null)
        {
            return null;
        }
        int n = graph.NCells;
        double perFlux = st.DurationYr * st.Trapped
            * RisePerRock(cfg.F("crust.rho_crust"), st.Density, cfg.F("crust.rho_water"), cfg.F("crust.rho_mantle"));
        double[] volume = new double[n];
        for (int c = 0; c < n; c++)
        {
            long r = receiver[c];
            if (!ocean[c] && r >= 0 && ocean[r])
            {
                volume[r] += sedimentFlux[c] * perFlux;
            }
        }
        double[] bed = (double[])z.Clone();
        double deepest = 0.0;
        for (int c = 0; c < n; c++)
        {
            deepest = ocean[c] ? Math.Min(deepest, z[c]) : deepest;
        }
        double front = Math.Max(-deepest - st.DepthM, 0.0) / st.FrontSlope;
        double[] dist = new double[n];
        Array.Fill(dist, double.PositiveInfinity);
        var cells = new List<int>();
        var heap = new PriorityQueue<int, (double, int)>();
        foreach (int mouth in Enumerable.Range(0, n).Where(c => volume[c] > 0.0).OrderByDescending(c => volume[c]).ThenBy(c => c))
        {
            double target = volume[mouth];
            for (double reach = 250_000.0; ; reach *= 2.0)
            {
                Reach(mouth, Math.Min(reach, MaxReachM));
                double most = Math.Min(reach, MaxReachM) - Math.Min(front, 0.5 * reach);
                if (Volume(most) >= target || reach >= MaxReachM)
                {
                    double lo = -front;
                    double hi = most;
                    for (int k = 0; k < 40; k++)
                    {
                        double mid = 0.5 * (lo + hi);
                        if (Volume(mid) < target)
                        {
                            lo = mid;
                        }
                        else
                        {
                            hi = mid;
                        }
                    }
                    foreach (int c in cells)
                    {
                        bed[c] = Math.Max(bed[c], Level(dist[c], lo));
                    }
                    break;
                }
            }
        }
        double[] rise = new double[n];
        for (int c = 0; c < n; c++)
        {
            rise[c] = bed[c] - z[c];
        }
        return rise;

        double Level(double d, double edge) => -st.DepthM - (st.FrontSlope * Math.Max(d - edge, 0.0));

        double Volume(double edge)
        {
            double v = 0.0;
            foreach (int c in cells)
            {
                v += graph.Area[c] * Math.Max(Level(dist[c], edge) - bed[c], 0.0);
            }
            return v;
        }

        // 하구에서 바다로만 이어진 거리가 reach 안인 칸을 cells 와 dist 에 담습니다.
        void Reach(int mouth, double reach)
        {
            foreach (int c in cells)
            {
                dist[c] = double.PositiveInfinity;
            }
            cells.Clear();
            heap.Clear();
            dist[mouth] = 0.0;
            cells.Add(mouth);
            heap.Enqueue(mouth, (0.0, mouth));
            while (heap.TryDequeue(out int c, out (double D, int Cell) key))
            {
                if (key.D > dist[c])
                {
                    continue;
                }
                for (int s = 0; s < CellGraph.NSlots; s++)
                {
                    int v = graph.Nbr[(c * CellGraph.NSlots) + s];
                    if (v < 0 || !ocean[v])
                    {
                        continue;
                    }
                    double d = key.D + graph.Dist[(c * CellGraph.NSlots) + s];
                    if (d < dist[v] && d <= reach)
                    {
                        if (double.IsInfinity(dist[v]))
                        {
                            cells.Add(v);
                        }
                        dist[v] = d;
                        heap.Enqueue(v, (d, v));
                    }
                }
            }
        }
    }
}
