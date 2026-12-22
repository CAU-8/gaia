using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.Landscape;
using Xunit;

namespace Gaia.Tests.Landscape;

/// <summary>바다로 물이 나가지 못하는 분지 (docs/pipeline.md 7.9).</summary>
public sealed class InlandBasinsTests
{
    private static Config Cfg(params (string Key, object Value)[] overrides) =>
        Config.LoadConfig("earth", "tiny").WithOverrides(overrides.Select(o => new KeyValuePair<string, object?>(o.Key, o.Value)));

    private static (CellGraph Graph, SolverResult First, bool[] Ocean, double[] Uplift, double[] Ones) Solved(Config cfg, double uplift)
    {
        CellGraph g = Graph.SphereGraph(12, 6.371e6);
        double[] unit = g.Unit();
        int n = g.NCells;
        bool[] ocean = [.. Enumerable.Range(0, n).Select(c => unit[(c * 3) + 2] < -0.5)];
        double[] u = [.. ocean.Select(o => o ? 0.0 : uplift)];
        double[] ones = [.. Enumerable.Repeat(1.0, n)];
        SolverResult r = Solver.SolveSteadyState(g, ocean, [0.0], u, [.. ones.Select(_ => 0.03)], null, cfg, maxIter: 400);
        return (g, r, ocean, u, ones);
    }

    /// <summary>융기가 고르고 n = 2 이면 침식이 닿는 햇수는 높이 ÷ (2 × 융기) 입니다.</summary>
    [Fact]
    public void ReachTimeIsHeightOverTwiceTheUplift()
    {
        Config cfg = Cfg(("landscape.hillslope_diffusivity_m2_per_yr", 0.0));
        (CellGraph g, SolverResult r, bool[] ocean, double[] u, _) = Solved(cfg, 5.0e-6);
        double[] t = InlandBasins.ReachTime(g, r, ocean, u, cfg);
        for (int c = 0; c < t.Length; c++)
        {
            if (!ocean[c] && r.Z[c] > 1.0)
            {
                Assert.Equal(1.0, t[c] / (r.Z[c] / (2.0 * 5.0e-6)), 0.05);
            }
        }
    }

    /// <summary>마른 땅에서만 닫히고, 분지의 경계를 넘는 이웃이 끊기며, 물이 많으면 하나도 없습니다.</summary>
    [Fact]
    public void OnlyDryLandCloses()
    {
        Config cfg = Cfg(("inland_basins.reach_myr", 1.0));
        (CellGraph g, SolverResult r, bool[] ocean, double[] u, double[] ones) = Solved(cfg, 5.0e-6);
        double[] Scale(double v) => [.. ones.Select(x => x * v)];
        InlandBasinPlan dry = InlandBasins.Find(g, r, ocean, u, Scale(0.001), Scale(0.1), Scale(1.5), cfg)!;
        Assert.NotNull(dry);
        Assert.True(dry.Count > 0);
        Assert.Equal(dry.Count, dry.Sink.Count(b => b));
        for (int k = 0; k < dry.Graph.Nbr.Length; k++)
        {
            int a = k / CellGraph.NSlots;
            int b = dry.Graph.Nbr[k];
            Assert.True(b < 0 || dry.Basin[a] == dry.Basin[b]);
        }
        Assert.All(Enumerable.Range(0, ocean.Length).Where(c => ocean[c]), c => Assert.Equal(-1, dry.Basin[c]));
        // 원래 그래프는 그대로입니다.
        Assert.Contains(Enumerable.Range(0, g.Nbr.Length), k => g.Nbr[k] >= 0 && dry.Graph.Nbr[k] < 0);
        Assert.Null(InlandBasins.Find(g, r, ocean, u, Scale(1.0), Scale(1.5), Scale(0.5), cfg));
        Assert.Null(InlandBasins.Find(g, r, ocean, u, Scale(0.001), Scale(0.1), Scale(1.5), Cfg(("inland_basins.enabled", false))));
        ArgumentException e = Assert.Throws<ArgumentException>(() => InlandBasins.Settings(Cfg(("inland_basins.reach_myr", 0.0))));
        Assert.Contains("reach_myr 0", e.Message, StringComparison.Ordinal);
    }
}
