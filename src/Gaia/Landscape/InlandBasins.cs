using System;
using System.Collections.Generic;
using Gaia.Core;
using Gaia.Numerics;

namespace Gaia.Landscape;

/// <summary>닫힌 분지 설정 ([inland_basins]).</summary>
public sealed record InlandBasinSettings(double ReachYr, double FloorReliefM, double MinAreaM2);

/// <summary>바다로 물이 나가지 못하는 분지를 고른 결과 (<see cref="InlandBasins.Find"/>).</summary>
/// <param name="Graph">분지의 경계를 넘는 이웃을 끊은 그래프. 최종 풀이에만 씁니다.</param>
/// <param name="Sink">(N,) 분지마다 물이 끝나는 칸.</param>
/// <param name="ZSink">(N,) 그 칸의 높이 [m] (나머지 칸은 0).</param>
/// <param name="Basin">(N,) 칸이 든 분지의 끝 칸 번호. 바다로 나가는 땅과 바다는 −1.</param>
/// <param name="Count">분지 수.</param>
/// <param name="AreaM2">분지 넓이의 합 [m²].</param>
public sealed record InlandBasinPlan(CellGraph Graph, bool[] Sink, double[] ZSink, int[] Basin, int Count, double AreaM2);

/// <summary>
/// 바다의 침식이 아직 닿지 않은 마른 땅을 닫힌 분지로 둡니다 (docs/pipeline.md 7.9). 행성 지도에만 둡니다.
/// </summary>
/// <remarks>
/// 솔버는 모든 땅이 바다까지 물을 보낸다고 보고 풉니다. 실제 지구에서는 육지의 약 5분의 1에서 물이 바다에 닿지 못합니다
/// (중앙아시아, 사하라). 강이 땅을 깎는 힘은 바닷가에서 시작해 상류로 거슬러 올라갑니다. 마르고 천천히 솟는 대륙 안쪽에서는
/// 그 힘이 닿는 데 수천만 년이 걸리고, 그동안 낮은 곳에 모인 물은 증발해 사라집니다. 그래서 두 조건을 함께 봅니다.
/// <list type="number">
/// <item>바다에서 거슬러 오르는 침식이 설정한 햇수 안에 닿지 못하는가.</item>
/// <item>들어오는 물을 분지 바닥에서 모두 증발시킬 수 있는가.</item>
/// </list>
/// 여기서 고른 분지가 정말 닫히는지는 최종 지형에서 <see cref="Hydro.LakeBalance"/> 가 다시 정합니다. 물이 넉넉하면 턱을 넘어 흘러 나갑니다.
/// </remarks>
public static class InlandBasins
{
    /// <summary>분지 끝 칸의 가장 낮은 높이 [m]. 바다보다 낮은 땅은 만들지 않습니다.</summary>
    private const double MinSinkM = 1.0;

    /// <summary>설정 [inland_basins] 를 읽어 검사합니다. 절이 없거나 enabled 가 false 이면 null.</summary>
    public static InlandBasinSettings? Settings(Config cfg)
    {
        if (!cfg.Contains("inland_basins") || !cfg.B("inland_basins.enabled"))
        {
            return null;
        }
        var st = new InlandBasinSettings(
            cfg.F("inland_basins.reach_myr") * 1.0e6, cfg.F("inland_basins.floor_relief_m"), cfg.F("inland_basins.min_area_m2"));
        if (!(st.ReachYr > 0.0 && st.FloorReliefM >= 0.0 && st.MinAreaM2 >= 0.0))
        {
            throw new ArgumentException(
                "inland_basins 는 reach_myr > 0, floor_relief_m ≥ 0, min_area_m2 ≥ 0 이어야 합니다. 받은 값: "
                + $"reach_myr {st.ReachYr / 1.0e6}, floor_relief_m {st.FloorReliefM}, min_area_m2 {st.MinAreaM2}");
        }
        return st;
    }

    /// <summary>
    /// 바다의 침식이 칸마다 닿는 데 걸리는 햇수 [yr]. 침식이 강을 거슬러 오르는 빠르기는 n·K·Q^(nθ)·S^(n−1) 입니다
    /// (K 는 솔버의 k_s 와 융기에서 되짚은 값: K = U ÷ k_s^n).
    /// </summary>
    /// <remarks>예: 융기가 고르고 n = 2 이면 높이 ÷ (2 × 융기) 와 같습니다. 높이 300 m, 융기 5 × 10⁻⁶ m/yr 이면 3,000만 년입니다.</remarks>
    public static double[] ReachTime(CellGraph graph, SolverResult result, bool[] ocean, double[] uplift, Config cfg)
    {
        int n = graph.NCells;
        double nExp = cfg.F("landscape.slope_exponent_n");
        double theta = cfg.F("landscape.theta");
        double sMin = cfg.F("landscape.s_min");
        double[] k = new double[n];
        var known = new List<double>();
        for (int c = 0; c < n; c++)
        {
            if (!ocean[c] && uplift[c] > 0.0 && result.KS[c] > 0.0)
            {
                k[c] = uplift[c] / NpMath.Power(result.KS[c], nExp);
                known.Add(k[c]);
            }
        }
        // 가라앉는 땅은 융기에서 K 를 되짚을 수 없어 육지의 가운데값을 씁니다.
        known.Sort();
        double median = known.Count > 0 ? known[known.Count / 2] : 0.0;
        double[] time = new double[n];
        foreach (long i in result.Order)
        {
            int c = (int)i;
            int r = (int)result.Receiver[c];
            if (ocean[c] || r == c)
            {
                continue;
            }
            double d = 0.0;
            for (int s = 0; s < CellGraph.NSlots; s++)
            {
                if (graph.Nbr[(c * CellGraph.NSlots) + s] == r)
                {
                    d = graph.Dist[(c * CellGraph.NSlots) + s];
                    break;
                }
            }
            double slope = Math.Max((result.Z[c] - result.Z[r]) / d, sMin);
            double speed = nExp * (k[c] > 0.0 ? k[c] : median)
                * NpMath.Power(Math.Max(result.Discharge[c], 1.0), nExp * theta) * NpMath.Power(slope, nExp - 1.0);
            time[c] = time[r] + (speed > 0.0 ? d / speed : double.PositiveInfinity);
        }
        return time;
    }

    /// <summary>
    /// 첫 풀이의 물길에서 닫힌 분지를 고릅니다. runoff, precip, pet: (N,) 유출·강수·잠재 증발산 [m/yr].
    /// 설정이 없거나 평면 그래프이거나 고른 분지가 없으면 null.
    /// </summary>
    public static InlandBasinPlan? Find(
        CellGraph graph, SolverResult first, bool[] ocean, double[] uplift, double[] runoff, double[] precip, double[] pet, Config cfg)
    {
        InlandBasinSettings? st = Settings(cfg);
        if (st is null || graph.Kind != "sphere")
        {
            return null;
        }
        int n = graph.NCells;
        long[] rcv = first.Receiver;
        long[] order = first.Order;
        double[] z = first.Z;
        double[] time = ReachTime(graph, first, ocean, uplift, cfg);
        double[] made = new double[n];
        double[] loss = new double[n];
        for (int c = 0; c < n; c++)
        {
            double r = Math.Max(runoff[c], 0.0);
            made[c] = ocean[c] ? 0.0 : r * graph.Area[c];
            // 칸이 물에 잠기면 더 증발하는 물. 호수 물수지(LakeBalance)와 같은 식입니다.
            loss[c] = Math.Max(pet[c] - Math.Max(precip[c] - r, 0.0), 0.0) * graph.Area[c];
        }
        double[] water = Hydro.AccumulateModule.Accumulate(rcv, order, made);
        double[] area = Hydro.AccumulateModule.Accumulate(rcv, order, graph.Area);
        int[] firstUp = new int[n];
        int[] nextUp = new int[n];
        Array.Fill(firstUp, -1);
        for (int c = n - 1; c >= 0; c--)
        {
            if (rcv[c] != c)
            {
                nextUp[c] = firstUp[rcv[c]];
                firstUp[rcv[c]] = c;
            }
            else
            {
                nextUp[c] = -1;
            }
        }
        int[] basin = new int[n];
        Array.Fill(basin, -1);
        bool[] sink = new bool[n];
        double[] zSink = new double[n];
        int count = 0;
        double total = 0.0;
        var stack = new Stack<int>();
        foreach (long i in order)
        {
            int c = (int)i;
            int r = (int)rcv[c];
            if (ocean[c] || r == c)
            {
                continue;
            }
            if (basin[r] >= 0)
            {
                basin[c] = basin[r];
                continue;
            }
            if (!(time[c] > st.ReachYr && (ocean[r] || time[r] <= st.ReachYr) && area[c] >= st.MinAreaM2))
            {
                continue;
            }
            // 분지 바닥: c 에서 상류로 이어지고 높이가 z_c + floor_relief_m 이하인 칸. 여기서 모두 증발시킬 수 있어야 닫힙니다.
            double canLose = 0.0;
            stack.Push(c);
            while (stack.Count > 0)
            {
                int x = stack.Pop();
                canLose += loss[x];
                for (int y = firstUp[x]; y >= 0; y = nextUp[y])
                {
                    if (z[y] <= z[c] + st.FloorReliefM)
                    {
                        stack.Push(y);
                    }
                }
            }
            if (canLose < water[c])
            {
                continue;
            }
            basin[c] = c;
            sink[c] = true;
            zSink[c] = Math.Max(z[c] - st.FloorReliefM, MinSinkM);
            total += area[c];
            count++;
        }
        return count == 0 ? null : new InlandBasinPlan(Cut(graph, basin), sink, zSink, basin, count, total);
    }

    // 분지 번호가 다른 이웃을 끊은 그래프. 끊지 않으면 최종 풀이에서 바다로 가는 강이 분지의 땅을 조금씩 빼앗아 분지가 사라집니다.
    private static CellGraph Cut(CellGraph graph, int[] basin)
    {
        int[] nbr = (int[])graph.Nbr.Clone();
        double[] dist = (double[])graph.Dist.Clone();
        for (int k = 0; k < nbr.Length; k++)
        {
            if (nbr[k] >= 0 && basin[nbr[k]] != basin[k / CellGraph.NSlots])
            {
                nbr[k] = -1;
                dist[k] = double.PositiveInfinity;
            }
        }
        return new CellGraph(graph.Kind, graph.Shape, graph.Pos, nbr, dist, graph.Area, graph.Spacing, graph.R, graph.Origin);
    }
}
