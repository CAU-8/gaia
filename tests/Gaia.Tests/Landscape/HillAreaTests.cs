using System;
using System.Linq;
using Gaia.Core;
using Gaia.Geology;
using Gaia.Landscape;
using Xunit;

namespace Gaia.Tests.Landscape;

/// <summary>비탈의 상류 넓이를 낮은 이웃 모두에게 나눠 보내는 솔버 (docs/pipeline.md 7.1).</summary>
public sealed class HillAreaTests
{
    [Fact]
    public void LawDischargeBlendsOnlyNearTheRidge()
    {
        const double cell = 625.0;
        // 위쪽 칸이 256개가 넘으면 유량을 그대로 씁니다.
        Assert.Equal(100.0, Solver.LawDischarge(100.0, 256.0 * cell, 20.0 * cell, cell));
        Assert.Equal(100.0, Solver.LawDischarge(100.0, 3.0 * cell, 3.0 * cell, cell));
        Assert.Equal(199.0, Solver.LawDischarge(100.0, 2.0 * cell, 4.0 * cell, cell), 0);
        double near = Solver.LawDischarge(100.0, 200.0 * cell, 400.0 * cell, cell);
        Assert.InRange(near, 100.0, 125.0);
    }

    /// <summary>완만한 유역도 수렴하고, 물이 가장 가파른 이웃 쪽으로 흐르지 않는 칸이 드뭅니다.</summary>
    [Fact]
    public void GentleLandFollowsTheSteepestNeighbour()
    {
        const int side = 128;
        CellGraph g = Graph.FlatGraph(side, side, 25.0, 1.0, 5);
        int n = g.NCells;
        bool[] outlet = new bool[n];
        outlet[((side - 1) * side) + 40] = true;
        Config cfg = Config.LoadConfig("earth", "tiny");
        LayerColumns columns = LayerColumns.FromColumns(
            [.. Enumerable.Repeat(-100.0, n)], [.. Enumerable.Range(0, 2 * n).Select(_ => Rocks.Limestone)], 1);
        SolverResult r = Solver.SolveSteadyState(
            g, outlet, [0.0], [.. Enumerable.Repeat(2.0e-5, n)], [.. Enumerable.Repeat(0.6, n)], columns, cfg, maxIter: 800);
        Assert.True(r.Converged, $"반복 {r.Iterations}번 안에 수렴하지 않았습니다");
        double[] hill = r.HillArea!;
        double cell = 625.0;
        Assert.All(hill, a => Assert.InRange(a, 0.3 * cell, (256.0 * cell * 1.6) + 1.0));
        double eta = cfg.F("landscape.hysteresis_eta");
        int against = 0;
        for (int c = 0; c < n; c++)
        {
            double mine = 0.0;
            double best = 0.0;
            for (int k = c * CellGraph.NSlots; k < (c + 1) * CellGraph.NSlots; k++)
            {
                int m = g.Nbr[k];
                if (m < 0)
                {
                    continue;
                }
                double s = (r.Z[c] - r.Z[m]) / g.Dist[k];
                best = Math.Max(best, s);
                mine = m == r.Receiver[c] ? s : mine;
            }
            against += !outlet[c] && best > mine * (1.0 + eta) + 1e-9 ? 1 : 0;
        }
        Assert.True(against < 0.15 * n, $"더 가파른 이웃이 있는 칸 {against}개 / {n}칸");
    }
}
