using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.Geology;
using Gaia.Hydro;
using Gaia.Landscape;
using Xunit;

namespace Gaia.Tests.Landscape;

/// <summary>빙하가 깎은 골짜기 (docs/pipeline.md 7.10).</summary>
public sealed class GlacialValleysTests
{
    private const int Side = 200;
    private const double Dx = 50.0;

    private static readonly GlacialSettings St = new(
        CoolingC: 6.0, SummerAmplitudeC: 16.0, WidthScale: 1.0, DepthScale: 1.0, CirqueLengthM: 744.0, HollowDepthM: 50.0, AgeYr: 1.0e4);

    private static Config Cfg(params (string Key, object Value)[] overrides) =>
        Config.LoadConfig("earth", "tiny").WithOverrides(overrides.Select(o => new KeyValuePair<string, object?>(o.Key, o.Value)));

    private static readonly Lazy<(CellGraph Graph, SolverResult Result, bool[] Outlet)> Mountain = new(() =>
    {
        CellGraph g = Graph.FlatGraph(Side, Side, Dx, 1.0, 3);
        int n = g.NCells;
        bool[] outlet = new bool[n];
        outlet[((Side - 1) * Side) + (Side / 2)] = true;
        LayerColumns columns = LayerColumns.FromColumns(
            [.. Enumerable.Repeat(-100.0, n)], [.. Enumerable.Range(0, 2 * n).Select(_ => Rocks.Granite)], 1);
        SolverResult r = Solver.SolveSteadyState(
            g, outlet, [500.0], [.. Enumerable.Repeat(3.0e-4, n)], [.. Enumerable.Repeat(0.8, n)], columns, Cfg(), maxIter: 400);
        Assert.True(r.Converged);
        return (g, r, outlet);
    });

    private static GlacialResult Apply(Config cfg, double seaLevelC, double latDeg = 45.0)
    {
        (CellGraph g, SolverResult r, bool[] outlet) = Mountain.Value;
        int n = g.NCells;
        return GlacialValleys.Apply(
            g, r.Z, r, outlet, [.. Enumerable.Repeat(1.0, n)], [.. Enumerable.Repeat(seaLevelC, n)], latDeg * Math.PI / 180.0, cfg);
    }

    /// <summary>적도의 바다 높이가 26 °C, 강수 1.0 m/yr 이면 빙하기의 설선은 약 2,900 m 입니다. 비가 많을수록, 추울수록 낮습니다.</summary>
    [Fact]
    public void SnowlineFollowsTheClimate()
    {
        double z = GlacialValleys.SnowlineM(26.0, 1.0, 0.0, 6.0, 16.0, 0.0065);
        Assert.InRange(z, 2_850.0, 2_950.0);
        Assert.True(GlacialValleys.SnowlineM(26.0, 2.0, 0.0, 6.0, 16.0, 0.0065) < z);
        Assert.True(GlacialValleys.SnowlineM(20.0, 1.0, 0.0, 6.0, 16.0, 0.0065) < z);
    }

    [Fact]
    public void WidthAndDepthGrowWithIce()
    {
        Assert.InRange(GlacialValleys.TroughWidth(1.0e7, St), 2_030.0, 2_050.0);
        Assert.InRange(GlacialValleys.ExtraDepth(1.0e7, St), 150.0, 165.0);
        Assert.True(GlacialValleys.ExtraDepth(1.0e6, St) < 30.0);
    }

    /// <summary>
    /// 얼음은 땅을 낮추기만 하고, 골짜기를 넓히고, 물이 고일 자리를 만듭니다. 출구의 높이는 바뀌지 않습니다.
    /// </summary>
    [Fact]
    public void IceWidensValleysAndLeavesHollows()
    {
        (CellGraph g, SolverResult r, bool[] outlet) = Mountain.Value;
        // 작은 산이라 얼음이 물러난 지 1만 년이면 흙이 웅덩이를 다 메웁니다. 1천 년으로 줄여 호수가 남은 모습을 봅니다.
        Config young = Cfg(("lakes.hollow_age_yr", 1_000.0), ("moraines.enabled", false));
        // 이 산의 골짜기 머리는 모두 남쪽을 봅니다. 남반구에서는 극 쪽이라 그늘집니다.
        GlacialResult v = Apply(young, 10.0, -45.0);
        Assert.True((long)v.Diag["n_ice_cells"]! > 1_000);
        Assert.True((long)v.Diag["n_cirques"]! >= 2, $"우묵한 자리 {v.Diag["n_cirques"]}곳, 설선 {v.Diag["snowline_m"]} m");
        for (int c = 0; c < v.Z.Length; c++)
        {
            Assert.True(v.Z[c] <= r.Z[c], $"칸 {c} 가 {v.Z[c] - r.Z[c]} m 높아졌습니다");
            Assert.Equal(v.Z[c] < r.Z[c], v.Carved[c]);
            Assert.True(!outlet[c] || v.Z[c] == r.Z[c]);
        }
        double[] level = Depressions.FillDepressions(v.Z, g.Nbr, outlet);
        int ponded = Enumerable.Range(0, level.Length).Count(c => level[c] - v.Z[c] > 2.0);
        Assert.True(ponded > 10, $"2 m 보다 깊은 웅덩이 칸 {ponded}개");
        // 골짜기 전체가 호수 하나가 되면 안 됩니다.
        Assert.True(ponded < 0.1 * level.Length, $"2 m 보다 깊은 웅덩이 칸 {ponded}개");
        Assert.Equal(v.Z, Apply(young, 10.0, -45.0).Z);
        // 북반구에서는 같은 머리가 볕이 드는 쪽이라 더 적게 파입니다.
        Assert.True((long)Apply(young, 10.0).Diag["n_cirques"]! < (long)v.Diag["n_cirques"]!);
    }

    /// <summary>
    /// 골짜기 바닥까지 설선 위에 있는 유역은 통째로 얼음판에 묻힌 땅입니다. 산꼭대기 밑의 둥근 자리는 파지 않고 골짜기만 넓힙니다.
    /// </summary>
    [Fact]
    public void LandBuriedByAnIceSheetHasNoRoundHollows()
    {
        GlacialResult v = Apply(Cfg(("moraines.enabled", false)), -15.0);
        Assert.True((double)v.Diag["snowline_m"]! < 0.0);
        Assert.Equal(0L, (long)v.Diag["n_cirques"]!);
        Assert.True((long)v.Diag["n_carved_cells"]! > 1_000);
    }

    /// <summary>둥근 자리의 길이는 평균이 설정과 같고, 짧은 것이 더 많습니다. 다섯에 넷은 극 쪽 비탈에 있습니다.</summary>
    [Fact]
    public void RoundHollowsFollowTheMeasuredSizesAndFaceThePole()
    {
        double[] length = [.. Enumerable.Range(0, 20_000).Select(i => GlacialValleys.CirqueLength(744.0, Hashing.HashUnit(1, 2, i), Hashing.HashUnit(1, 3, i))).Order()];
        Assert.InRange(length.Average(), 700.0, 790.0);
        Assert.InRange(length[length.Length / 2], 600.0, 650.0);
        Assert.InRange(length[0], 400.0, 420.0);
        double all = 0.0;
        double pole = 0.0;
        for (int d = 0; d < 360; d++)
        {
            double c = Math.Cos(d * Math.PI / 180.0);
            all += GlacialValleys.PolewardChance(c);
            pole += c > 0.0 ? GlacialValleys.PolewardChance(c) : 0.0;
        }
        Assert.InRange(pole / all, 0.79, 0.87);
    }

    /// <summary>벽은 끊기지 않고 올라가며 정해 둔 경사를 넘지 않습니다. 우묵한 자리의 바닥은 턱보다 낮고 턱에서 벽과 만납니다.</summary>
    [Fact]
    public void WallsRiseWithoutSteps()
    {
        for (double d = 0.0; d < 2_000.0; d += 1.0)
        {
            Assert.InRange(GlacialValleys.TroughWall(d + 1.0, 1_000.0) - GlacialValleys.TroughWall(d, 1_000.0), 0.0, 1.2001);
            Assert.InRange(GlacialValleys.CirqueSurface(d + 1.0, 160.0, 30.0) - GlacialValleys.CirqueSurface(d, 160.0, 30.0), 0.0, 1.4001);
        }
        Assert.Equal(-30.0, GlacialValleys.CirqueSurface(0.0, 160.0, 30.0), 9);
        Assert.Equal(0.0, GlacialValleys.CirqueSurface(160.0, 160.0, 30.0), 9);
    }

    /// <summary>깎은 땅에 수직 벽이 생기지 않습니다. 배수 구역의 경계에서 자르면 이웃한 두 칸이 수백 m 어긋납니다.</summary>
    [Fact]
    public void CarvedLandHasNoCliffs()
    {
        (CellGraph g, SolverResult r, _) = Mountain.Value;
        GlacialResult v = Apply(Cfg(), 10.0);
        double before = 0.0;
        double after = 0.0;
        for (int c = 0; c < v.Z.Length; c++)
        {
            for (int k = c * CellGraph.NSlots; k < (c + 1) * CellGraph.NSlots; k++)
            {
                int m = g.Nbr[k];
                if (m >= 0)
                {
                    before = Math.Max(before, (r.Z[c] - r.Z[m]) / g.Dist[k]);
                    after = Math.Max(after, (v.Z[c] - v.Z[m]) / g.Dist[k]);
                }
            }
        }
        // 뒷벽의 경사 1.4 에 타원의 짧은 쪽과 노이즈가 더해져 2 를 조금 넘을 수 있습니다.
        Assert.True(after < 2.2, $"가장 가파른 경사가 {before} 에서 {after} 로 늘었습니다");
    }

    /// <summary>얼음 두께는 끝에서 1 km 위에서 약 149 m 이고, 둑의 단면은 얼음 쪽이 바깥쪽보다 가파릅니다.</summary>
    [Fact]
    public void MoraineShapeFollowsTheIceEdge()
    {
        Assert.InRange(Moraines.IceThickness(1_000.0), 148.0, 150.0);
        Assert.Equal(20.0, Moraines.Profile(0.0, 20.0));
        Assert.Equal(20.0 - 7.5, Moraines.Profile(-10.0, 20.0), 9);
        Assert.Equal(20.0 - 6.2, Moraines.Profile(10.0, 20.0), 9);
        Assert.Equal(0.0, Moraines.Profile(50.0, 20.0));
        foreach (double rise in new[] { 5.0, 100.0, 900.0 })
        {
            Assert.Equal(rise, GlacialValleys.TroughWall(GlacialValleys.TroughReachAt(rise, 800.0), 800.0), 6);
        }
    }

    /// <summary>빙하가 끝나는 골짜기에 둑이 쌓이고, 물이 모이는 칸은 비어 있습니다. 설선보다 높은 땅에는 둑이 없습니다.</summary>
    [Fact]
    public void MorainesPileUpWhereTheIceEndsAndLeaveTheRiverOpen()
    {
        (_, SolverResult r, bool[] outlet) = Mountain.Value;
        GlacialResult v = Apply(Cfg(), 10.8);
        GlacialResult bare = Apply(Cfg(("moraines.enabled", false)), 10.8);
        Assert.True((long)v.Diag["n_glacier_ends"]! > 0, "빙하의 끝이 없습니다");
        double snowline = (double)v.Diag["snowline_m"]!;
        int cells = 0;
        for (int c = 0; c < v.Z.Length; c++)
        {
            Assert.Equal(bare.Z[c] + v.Till[c], v.Z[c], 9);
            Assert.InRange(v.Till[c], 0.0, 65.0);
            if (v.Till[c] > 0.0)
            {
                cells++;
                Assert.True(bare.Z[c] < snowline && !outlet[c] && r.DrainageArea[c] < 2.5e5, $"둑 칸 {c}: 높이 {bare.Z[c]:F0} m, 설선 {snowline:F0} m, 넓이 {r.DrainageArea[c]:F0} m²");
            }
        }
        Assert.True(cells > 20, $"둑 칸 {cells}개");
        Assert.Equal(v.Z, Apply(Cfg(), 10.8).Z);
        Assert.Throws<ArgumentException>(() => MoraineSettings.FromConfig(Cfg(("moraines.stages", 0L))));
    }

    [Fact]
    public void WarmLandAndDisabledSettingChangeNothing()
    {
        SolverResult r = Mountain.Value.Result;
        Assert.Same(r.Z, Apply(Cfg(), 60.0).Z);
        GlacialResult off = Apply(Cfg(("glacial_valleys.enabled", false)), 10.0);
        Assert.Same(r.Z, off.Z);
        Assert.False((bool)off.Diag["applied"]!);
        Assert.Throws<ArgumentException>(() => GlacialValleys.Settings(Cfg(("glacial_valleys.width_scale", 0.0))));
    }
}
