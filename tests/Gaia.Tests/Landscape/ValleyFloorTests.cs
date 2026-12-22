using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.Geology;
using Gaia.Landscape;
using Xunit;

namespace Gaia.Tests.Landscape;

/// <summary>강 옆의 평평한 골짜기 바닥 (docs/pipeline.md 7.8).</summary>
public sealed class ValleyFloorTests
{
    private const int Side = 160;
    private const double Dx = 50.0;

    private static Config Cfg(params (string Key, object Value)[] overrides) =>
        Config.LoadConfig("earth", "tiny").WithOverrides(overrides.Select(o => new KeyValuePair<string, object?>(o.Key, o.Value)));

    private static readonly ValleyFloorSettings St = new(
        MinAreaM2: 1.0e6, WidthExponent: 0.30, WidthScale: 1.0, UpliftCoefficient: 9.85e-5, Slope: 0.01, SmoothM: 1000.0, AlluviumM: 3.0);

    /// <summary>폭 식의 예: 넓이 100 km², 강 폭 7.1 m, 계수 43, k_sn 150 이면 약 89 m. 가파른 강일수록 좁고, 큰 강일수록 넓습니다.</summary>
    [Fact]
    public void WidthFollowsAreaAndSteepness()
    {
        double w = ValleyFloor.Width(7.1, 1.0e8, 43.0, 150.0, St);
        Assert.InRange(w, 88.0, 91.0);
        Assert.True(ValleyFloor.Width(7.1, 1.0e8, 43.0, 300.0, St) < w);
        Assert.True(ValleyFloor.Width(7.1, 1.0e8, 67.0, 150.0, St) > w);
        Assert.True(ValleyFloor.Width(12.3, 3.0e8, 43.0, 150.0, St) > w);
        // 폭 계수로 구한 값이 강 폭보다 작으면 바닥은 강과 같은 폭입니다.
        Assert.Equal(50.0, ValleyFloor.Width(50.0, 1.0e6, 28.0, 150.0, St));
    }

    /// <summary>
    /// 푼 유역에 바닥을 넣으면 강 높이는 그대로이고, 강 옆 칸이 낮아지며, 모든 칸이 물을 보내는 칸보다 높게 남습니다.
    /// </summary>
    [Fact]
    public void FloorsLowerTheBanksAndKeepTheRivers()
    {
        // 두 배로 넓힌 바닥이라 50 m 칸에서도 여러 칸이 됩니다.
        Config cfg = Cfg(("valley_floor.width_scale", 2.0));
        (CellGraph g, SolverResult r, bool[] outlet, double[] u, double[] run, LayerColumns columns) = Basin(cfg);
        ValleyFloorResult v = ValleyFloor.Apply(g, r, outlet, u, run, columns, cfg);
        Assert.True((bool)v.Diag["applied"]!);
        Assert.True(v.Floor.Count(b => b) > 50, $"바닥 칸 {v.Floor.Count(b => b)}개");
        double[] z = v.Solver.Z;
        double largest = r.DrainageArea.Max();
        for (int c = 0; c < z.Length; c++)
        {
            int k = (int)r.Receiver[c];
            Assert.True(z[c] <= r.Z[c] + 1e-9, $"칸 {c} 가 {z[c] - r.Z[c]} m 높아졌습니다");
            Assert.True(k == c || z[c] > z[k], $"칸 {c} 가 물을 보내는 칸보다 높지 않습니다");
            if (r.DrainageArea[c] > 0.5 * largest)
            {
                Assert.Equal(r.Z[c], z[c], 6);
            }
        }
        double before = Enumerable.Range(0, z.Length).Where(c => v.Floor[c]).Average(c => r.Z[c] - r.Z[r.Receiver[c]]);
        double after = Enumerable.Range(0, z.Length).Where(c => v.Floor[c]).Average(c => z[c] - z[r.Receiver[c]]);
        Assert.True(after < 0.25 * before, $"바닥 칸이 받는 칸보다 높은 정도: 전 {before:F2} m, 뒤 {after:F2} m");
        // 물길과 물의 양은 솔버가 정한 그대로입니다.
        Assert.Same(r.Receiver, v.Solver.Receiver);
        Assert.Same(r.Discharge, v.Solver.Discharge);
    }

    /// <summary>폭을 0 으로 두면 솔버와 같은 높이가 다시 나옵니다: 높이를 다시 쌓는 계산이 솔버와 같은 법칙을 씁니다.</summary>
    [Fact]
    public void WithoutFloorsTheSecondPassRepeatsTheSolver()
    {
        Config cfg = Cfg();
        (CellGraph g, SolverResult r, bool[] outlet, double[] u, _, LayerColumns columns) = Basin(cfg);
        double[] none = new double[g.NCells];
        SolverResult again = Solver.WithGentleShare(g, r, outlet, u, columns, cfg, none, none);
        for (int c = 0; c < none.Length; c++)
        {
            Assert.Equal(r.Z[c], again.Z[c], 1.0);
        }
    }

    [Fact]
    public void SwitchedOffOrOnTheSphereNothingChanges()
    {
        Config cfg = Cfg(("valley_floor.enabled", false));
        (CellGraph g, SolverResult r, bool[] outlet, double[] u, double[] run, LayerColumns columns) = Basin(cfg);
        ValleyFloorResult v = ValleyFloor.Apply(g, r, outlet, u, run, columns, cfg);
        Assert.Same(r, v.Solver);
        Assert.DoesNotContain(true, v.Floor);
        ArgumentException e = Assert.Throws<ArgumentException>(() => ValleyFloor.Settings(Cfg(("valley_floor.slope", 0.0))));
        Assert.Contains("slope 0", e.Message, StringComparison.Ordinal);
    }

    private static (CellGraph, SolverResult, bool[], double[], double[], LayerColumns) Basin(Config cfg)
    {
        CellGraph g = Graph.FlatGraph(Side, Side, Dx, 1.0, 3);
        int n = g.NCells;
        bool[] outlet = new bool[n];
        outlet[((Side - 1) * Side) + (Side / 2)] = true;
        double[] u = [.. Enumerable.Repeat(5.0e-5, n)];
        double[] run = [.. Enumerable.Repeat(0.5, n)];
        LayerColumns columns = LayerColumns.FromColumns(
            [.. Enumerable.Repeat(-100.0, n)], [.. Enumerable.Range(0, 2 * n).Select(i => i % 2 == 0 ? Rocks.Sandstone : Rocks.Granite)], 1);
        SolverResult r = Solver.SolveSteadyState(g, outlet, [0.0], u, run, columns, cfg, maxIter: 1500);
        Assert.True(r.Converged, $"반복 {r.Iterations}번 안에 수렴하지 않았습니다");
        return (g, r, outlet, u, run, columns);
    }
}
