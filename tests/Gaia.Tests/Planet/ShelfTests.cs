using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.Planet;
using Xunit;

namespace Gaia.Tests.Planet;

/// <summary>대륙 둘레의 얕은 바다와 섬이 설정대로 생기는지 봅니다 (docs/pipeline.md 4.12).</summary>
public sealed class ShelfTests
{
    private const double SeaLevel = -700.0;

    // 북반구가 대륙(해수면 위 950 m), 남반구가 수심 4 km 바다인 행성. 칸 한 변은 약 156 km 라 폭을 크게 잡고 봅니다.
    private static (CellGraph Graph, FieldSet Fields, double[] Z) Halves(Config cfg, double distConvergentM)
    {
        CellGraph g = Graph.SphereGraph(64, cfg.F("planet.radius_m"));
        double[] unit = g.Unit();
        int n = g.NCells;
        byte[] crust = Enumerable.Range(0, n).Select(c => unit[(c * 3) + 2] > 0.0 ? (byte)1 : (byte)0).ToArray();
        double[] z = Array.ConvertAll(crust, v => v == 1 ? 250.0 : SeaLevel - 4_000.0);
        return (g, new FieldSet { ["crust_type"] = crust, ["dist_convergent_m"] = Enumerable.Repeat(distConvergentM, n).ToArray() }, z);
    }

    private static Config Cfg(params (string Key, object? Value)[] more) =>
        Config.LoadConfig("earth", "tiny").WithOverrides(
        [
            new("shelf.quiet_width_m", 1.0e6), new("shelf.active_width_m", 4.0e5), new("shelf.width_spread", 0.0), new("shelf.relief_m", 0.0),
            new("shelf.break_depth_m", 130.0),
            .. more.Select(m => new KeyValuePair<string, object?>(m.Key, m.Value)),
        ]);

    private static double[] Heights(Config cfg, double distConvergentM = double.PositiveInfinity)
    {
        (CellGraph g, FieldSet f, double[] z) = Halves(cfg, distConvergentM);
        return Shelf.RelativeHeightM(g, f, z, SeaLevel, cfg)!;
    }

    [Fact]
    public void DepthGrowsFromTheNewCoastToTheEdge()
    {
        Config cfg = Cfg();
        (CellGraph g, FieldSet f, double[] z) = Halves(cfg, double.PositiveInfinity);
        double[] h = Shelf.RelativeHeightM(g, f, z, SeaLevel, cfg)!;
        double[] unit = g.Unit();
        double radius = cfg.F("planet.radius_m");
        int nShelf = 0;
        for (int c = 0; c < h.Length; c++)
        {
            double inland = radius * Math.Asin(unit[(c * 3) + 2]);
            if (double.IsNaN(h[c]))
            {
                // 바다 지각과, 폭 1,000 km 보다 안쪽의 대륙은 그대로입니다. 격자를 따라 잰 거리는 직선보다 조금 길 수 있습니다.
                Assert.True(inland < 0.0 || inland > 800_000.0, $"칸 {c}: 안쪽으로 {inland} m");
                continue;
            }
            nShelf++;
            Assert.InRange(inland, 0.0, 1.1e6);
            Assert.InRange(h[c], -130.0, 0.0);
            // 끝에서 y 만큼 들어오면 −130 × (1 − y ÷ 폭) 입니다. 칸이 커서 거리가 200 km 까지 어긋납니다.
            Assert.InRange(h[c], -130.0 * (1.0 - ((inland - 200_000.0) / 1.0e6)) - 26.0, (-130.0 * (1.0 - ((inland + 200_000.0) / 1.0e6))) + 26.0);
        }
        Assert.True(nShelf > 1_000, $"얕은 바다 {nShelf}칸");
    }

    [Fact]
    public void TheOldShoreDoesNotStayAsARidge()
    {
        // 바다로 이어지는 대륙 가장자리 칸(대륙 지각, 수심 20 m)이 얕은 바다의 바깥 끝(130 m) 밖에 남으면 턱이 됩니다.
        Config cfg = Cfg();
        (CellGraph g, FieldSet f, double[] z) = Halves(cfg, double.PositiveInfinity);
        double[] unit = g.Unit();
        int[] rim = Enumerable.Range(0, z.Length).Where(c => unit[(c * 3) + 2] is > 0.0 and < 0.02).ToArray();
        foreach (int c in rim)
        {
            z[c] = SeaLevel - 20.0;
        }
        double[] low = Shelf.Lower(z, Shelf.RelativeHeightM(g, f, z, SeaLevel, cfg)!, SeaLevel);
        Assert.NotEmpty(rim);
        Assert.All(rim, c => Assert.Equal(SeaLevel - 130.0, low[c], 6));
    }

    [Fact]
    public void SmallLandKeepsItsInterior()
    {
        // 반지름 약 1,100 km 인 섬. 폭 1,000 km 를 그대로 쓰면 거의 다 잠기지만, 안쪽 반지름의 0.28배가 상한입니다.
        Config cfg = Cfg();
        (CellGraph g, FieldSet f, double[] z) = Halves(cfg, double.PositiveInfinity);
        double[] unit = g.Unit();
        byte[] crust = Enumerable.Range(0, z.Length).Select(c => unit[(c * 3) + 2] > Math.Cos(1.1e6 / 6.371e6) ? (byte)1 : (byte)0).ToArray();
        f["crust_type"] = crust;
        z = Array.ConvertAll(crust, v => v == 1 ? 250.0 : SeaLevel - 4_000.0);
        double[] h = Shelf.RelativeHeightM(g, f, z, SeaLevel, cfg)!;
        double drowned = Enumerable.Range(0, z.Length).Where(c => !double.IsNaN(h[c])).Sum(c => g.Area[c]) / Enumerable.Range(0, z.Length).Where(c => crust[c] == 1).Sum(c => g.Area[c]);
        Assert.InRange(drowned, 0.2, 0.65); // 1 − (1 − 0.28)² = 0.48
    }

    [Fact]
    public void CollidingCoastsAreNarrower()
    {
        int quiet = Heights(Cfg()).Count(v => !double.IsNaN(v));
        int active = Heights(Cfg(), 0.0).Count(v => !double.IsNaN(v));
        Assert.InRange(active / (double)quiet, 0.25, 0.55); // 폭 400 km ÷ 1,000 km
    }

    [Fact]
    public void HillsBecomeIslandsAndLandIsNeverRaised()
    {
        Assert.DoesNotContain(Heights(Cfg()), v => v > 0.0);
        double[] h = Heights(Cfg(("shelf.relief_m", 60.0)));
        double[] wet = h.Where(v => !double.IsNaN(v)).ToArray();
        Assert.InRange(wet.Count(v => v > 0.0) / (double)wet.Length, 0.02, 0.5);
        double[] z = Halves(Cfg(), 0.0).Z;
        double[] low = Shelf.Lower(z, h, SeaLevel);
        Assert.All(Enumerable.Range(0, z.Length), c => Assert.True(low[c] <= z[c] && (double.IsNaN(h[c]) ? low[c] == z[c] : low[c] <= SeaLevel + h[c])));
    }

    [Fact]
    public void ThePlainRisesSlowlyNearTheShoreAndFollowsTheShelfWidth()
    {
        // 얕은 바다의 폭이 1,000 km(조용한 해안)와 400 km(부딪치는 해안)일 때, 비율 1 이면 평야의 폭도 그만큼입니다.
        Config cfg = Cfg(("shelf.plain_ratio", 1.0));
        int[] counts = new int[2];
        for (int k = 0; k < 2; k++)
        {
            (CellGraph g, FieldSet f, _) = Halves(cfg, k == 0 ? double.PositiveInfinity : 0.0);
            double[] unit = g.Unit();
            bool[] ocean = Array.ConvertAll(f.Get<byte>("crust_type"), v => v == 0);
            double[] factor = Shelf.PlainFactor(g, f, ocean, cfg)!;
            for (int c = 0; c < factor.Length; c++)
            {
                double inland = 6.371e6 * Math.Asin(unit[(c * 3) + 2]);
                Assert.InRange(factor[c], 0.0, 1.0);
                Assert.True(ocean[c] ? factor[c] == 1.0 : inland < 1.0e6 || factor[c] == 1.0, $"칸 {c}: 안쪽으로 {inland} m, {factor[c]}");
                Assert.True(ocean[c] || inland > 100_000.0 || factor[c] < 0.15, $"해안 칸 {c}: {factor[c]}");
                counts[k] += factor[c] < 1.0 ? 1 : 0;
            }
        }
        Assert.InRange(counts[1] / (double)counts[0], 0.25, 0.55); // 400 ÷ 1,000
        Assert.Null(Shelf.PlainFactor(Halves(cfg, 0.0).Graph, Halves(cfg, 0.0).Fields, [], Cfg(("shelf.plain_ratio", 0.0))));
    }

    [Fact]
    public void ThePlanetGetsAShallowSeaAtItsOwnSeaLevel()
    {
        // tiny 의 칸은 약 313 km 라 폭을 넓혀 봅니다.
        Config cfg = Config.LoadConfig("earth", "tiny").WithOverrides([new("shelf.quiet_width_m", 8.0e5), new("shelf.active_width_m", 8.0e5)]);
        double Shallow(Config c, out double depth)
        {
            PlanetState p = Pipeline.GeneratePlanet(c, null);
            double[] z = p.Fields.GetFloat64("z_m");
            bool[] sea = p.Fields.Get<bool>("is_ocean");
            byte[] crust = p.Fields.Get<byte>("crust_type");
            int[] cells = Enumerable.Range(0, z.Length).Where(i => sea[i] && crust[i] == 1 && z[i] > -200.0).ToArray();
            depth = cells.Length == 0 ? 0.0 : cells.Average(i => -z[i]);
            return cells.Length / (double)sea.Count(v => v);
        }
        double with = Shallow(cfg, out double mean);
        double without = Shallow(cfg.WithOverrides([new("shelf.enabled", false)]), out _);
        Assert.True(with > without + 0.03, $"얕은 바다 {without} → {with}");
        Assert.InRange(mean, 30.0, 150.0);
    }

    [Fact]
    public void OffLeavesThePlanetAloneAndBadValuesAreExplained()
    {
        Config off = Cfg(("shelf.enabled", false));
        (CellGraph g, FieldSet f, double[] z) = Halves(off, 0.0);
        Assert.Null(Shelf.RelativeHeightM(g, f, z, SeaLevel, off));
        ArgumentException e = Assert.Throws<ArgumentException>(() => Heights(Cfg(("shelf.break_depth_m", -5.0))));
        Assert.Contains("shelf.break_depth_m", e.Message, StringComparison.Ordinal);
        Assert.Contains("-5", e.Message, StringComparison.Ordinal);
        Config small = Config.LoadConfig("small10", "tiny").WithOverrides([new("shelf.enabled", true)]);
        e = Assert.Throws<ArgumentException>(() => Shelf.RelativeHeightM(g, f, z, SeaLevel, small));
        Assert.Contains("ocean.target_fraction", e.Message, StringComparison.Ordinal);
    }
}
