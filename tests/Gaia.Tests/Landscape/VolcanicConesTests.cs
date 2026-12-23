using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.Geology;
using Gaia.Hero;
using Gaia.Hydro;
using Gaia.Landscape;
using Gaia.Planet;
using Gaia.Volume;
using Xunit;

namespace Gaia.Tests.Landscape;

/// <summary>화산을 땅에 얹고 깎는 계산(VolcanicCones)과 용암 동굴을 봅니다.</summary>
public sealed class VolcanicConesTests
{
    private const int N = 200;
    private const double Dx = 50.0;

    private static readonly Config Cfg = Config.LoadConfig("earth", "tiny");

    private static Volcano Make(double age, bool shield = true)
    {
        (double h, double r) = Volcanoes.SizeFromVolume(2.0e9, shield ? 0.07 : 0.12, shield);
        return new Volcano([0, 0, 1], shield ? Volcanoes.KindRift : Volcanoes.KindArc, age, h, r, shield ? 0.0 : Volcanoes.SummitRatio * r, 100.0, 7);
    }

    private static ConeResult Apply(CellGraph g, double[] z, double age, bool shield = true)
    {
        bool[] outlet = Enumerable.Range(0, g.NCells).Select(c => c / N is 0 or N - 1 || c % N is 0 or N - 1).ToArray();
        long[] receiver = Enumerable.Range(0, g.NCells).Select(c => (long)c).ToArray();
        return VolcanicCones.Apply(
            g, z, outlet, receiver, Enumerable.Repeat(1.0, g.NCells).ToArray(), new double[g.NCells], null, [new SiteVolcano(Make(age, shield), 0.0, 0.0)], Cfg)!;
    }

    [Theory]
    [InlineData(0.0, 10.0, 2.0, 10.0)]
    [InlineData(0.1, 10.0, 2.0, 6.18033988749895)]
    [InlineData(0.5, 10.0, 1.0, 6.66666666666667)]
    public void DropSolvesTheErosionStep(double a, double b, double n, double expected)
    {
        Assert.Equal(expected, VolcanicCones.Drop(a, b, n), 9);
        double d = VolcanicCones.Drop(a, b, 1.7);
        Assert.Equal(b, d + (a * Math.Pow(d, 1.7)), 9);
    }

    // 밑면이 변에 잘릴 화산은 안쪽으로 옮기고, 넉넉히 안에 있는 화산은 그대로 둡니다. 유역이 화산보다 작으면 한가운데에 둡니다.
    [Theory]
    [InlineData(14_800.0, 3_300.0, 16_000.0, 11_700.0)]
    [InlineData(-14_800.0, 3_300.0, 16_000.0, -11_700.0)]
    [InlineData(5_000.0, 3_300.0, 16_000.0, 5_000.0)]
    [InlineData(2_000.0, 3_300.0, 3_200.0, 0.0)]
    public void VolcanoesStayAwayFromTheEdge(double v, double radius, double half, double expected) =>
        Assert.Equal(expected, VolcanicCones.AwayFromEdge(v, radius, half), 9);

    [Fact]
    public void LavaFillsValleysAndKeepsTheVolume()
    {
        CellGraph g = Graph.FlatGraph(N, N, Dx, 0.0, 0, (-0.5 * N * Dx, 0.5 * N * Dx));
        var site = new SiteVolcano(Make(0.0), 0.0, 0.0);
        double[] flat = VolcanicCones.Bury(g, new double[g.NCells], site);
        double[] rough = new double[g.NCells];
        for (int c = 0; c < g.NCells; c++)
        {
            rough[c] = 40.0 * Math.Cos(2.0 * Math.PI * g.Pos[c * 3] / 1_000.0);
        }
        double[] buried = VolcanicCones.Bury(g, rough, site);
        double V(double[] t) => t.Select((v, c) => v * g.Area[c]).Sum();
        Assert.Equal(1.0, V(buried) / V(flat), 6);
        const int Mid = (N * N / 2) + (N / 2);
        double floor = rough[Mid] + buried[Mid] - site.Volcano.SurfaceAt(double.Hypot(g.Pos[Mid * 3], g.Pos[(Mid * 3) + 1]));
        int nPairs = 0;
        for (int c = 0; c < g.NCells; c++)
        {
            double r = double.Hypot(g.Pos[c * 3], g.Pos[(c * 3) + 1]);
            Assert.Equal(site.Volcano.RiseAt(r), flat[c], 3);
            // 가운데에서 같은 거리면 땅이 높든 낮든 겉면의 높이가 같습니다: 땅 높이 + 두께 − 겉면 곡선은 어디서나 같은 값입니다.
            if (buried[c] > 0.0)
            {
                nPairs++;
                Assert.Equal(floor, rough[c] + buried[c] - site.Volcano.SurfaceAt(r), 6);
            }
        }
        Assert.True(nPairs > 1000);
    }

    /// <summary>골짜기를 막은 화산 뒤의 호수를 흙으로 메웁니다. 화산 꼭대기의 웅덩이와 화산에서 먼 웅덩이는 그대로 둡니다.</summary>
    [Fact]
    public void SedimentFillsOnlyTheLakeBehindTheVolcano()
    {
        CellGraph g = Graph.FlatGraph(N, N, Dx, 0.0, 0, (-0.5 * N * Dx, 0.5 * N * Dx));
        int n = g.NCells;
        // 왼쪽(x 가 작은 쪽)으로 흐르는 골짜기. 양옆은 골짜기에서 멀수록 높습니다.
        double[] z = Enumerable.Range(0, n).Select(c => (0.01 * g.Pos[c * 3]) + (0.2 * Math.Abs(g.Pos[(c * 3) + 1]))).ToArray();
        bool[] outlet = Enumerable.Range(0, n).Select(c => c % N == 0).ToArray();
        double[] thick = new double[n];
        double[] flux = new double[n];
        for (int c = 0; c < n; c++)
        {
            double r = double.Hypot(g.Pos[c * 3], g.Pos[(c * 3) + 1]);
            thick[c] = r < 1_000.0 ? 100.0 - (r < 150.0 ? 30.0 : 0.0) : 0.0;
            flux[c] = Math.Abs(g.Pos[(c * 3) + 1]) < 100.0 ? 1.0e6 : 0.0;
        }
        double[] zc = z.Select((v, c) => v + thick[c]).ToArray();
        int far = (150 * N) + 150;
        zc[far] -= 40.0;
        ConeResult Cones(double age) => new()
        {
            Z = zc,
            Thickness = thick,
            Base = z,
            Placed = [new SiteVolcano(Make(age), 0.0, 0.0)],
            Tubes = [],
            NSkipped = 0,
            BuiltM3 = 0.0,
            ErodedM3 = 0.0,
        };
        double[] Depth(double[] ground) => Depressions.FillDepressions(ground, g.Nbr, outlet).Select((v, c) => v - ground[c]).ToArray();
        double[] before = Depth(zc);
        int behind = (N / 2 * N) + (N / 2) + 30;
        int crater = (N / 2 * N) + (N / 2);
        Assert.True(before[behind] > 5.0 && before[crater] > 5.0 && before[far] > 5.0, "막힌 호수, 분화구, 먼 웅덩이가 모두 있어야 합니다");

        (double[] old, bool[] filled) = VolcanicCones.FillLakes(g, zc, outlet, Cones(3.0e5), flux, 0);
        double[] after = Depth(old);
        Assert.Equal(0.0, after[behind], 9);
        Assert.True(filled[behind]);
        Assert.Equal(before[crater], after[crater], 9);
        Assert.Equal(before[far], after[far], 9);

        // 어린 화산 뒤에는 흙이 아직 적어 호수가 얕아지기만 합니다. 쌓인 흙의 부피는 흙의 양 × 나이입니다.
        (double[] young, _) = VolcanicCones.FillLakes(g, zc, outlet, Cones(10.0), flux, 0);
        double[] shallow = Depth(young);
        Assert.InRange(shallow[behind], 1.0, before[behind]);
        Assert.Equal(1.0e7, young.Select((v, c) => (v - zc[c]) * g.Area[c]).Sum(), 0);
    }

    [Fact]
    public void OlderVolcanoesLoseMoreAndNeverCutBelowTheOldGround()
    {
        CellGraph g = Graph.FlatGraph(N, N, Dx, 0.0, 0, (-0.5 * N * Dx, 0.5 * N * Dx));
        double[] z = new double[g.NCells];
        double last = -1.0;
        foreach (double age in new[] { 0.0, 1.0e5, 1.0e6 })
        {
            ConeResult r = Apply(g, z, age, shield: false);
            double lost = r.ErodedM3 / r.BuiltM3;
            Assert.True(lost > last, $"나이 {age} 년: 깎인 비율 {lost:F4} 이 더 젊은 화산의 {last:F4} 보다 크지 않습니다");
            last = lost;
            for (int c = 0; c < g.NCells; c++)
            {
                Assert.True(r.Z[c] >= z[c]);
                Assert.Equal(r.Z[c] - z[c], r.Thickness[c], 9);
            }
        }
        Assert.InRange(last, 0.02, 0.9);
    }

    [Fact]
    public void LavaLayerSitsOnTopAndOnlyUnderTheVolcano()
    {
        CellGraph g = Graph.FlatGraph(N, N, Dx, 0.0, 0, (-0.5 * N * Dx, 0.5 * N * Dx));
        double[] z = Enumerable.Repeat(100.0, g.NCells).ToArray();
        ConeResult r = Apply(g, z, 1.0e5);
        double[] bottom = Enumerable.Repeat(20.0, g.NCells).ToArray();
        byte[] rock = Enumerable.Range(0, g.NCells * 2).Select(k => k % 2 == 0 ? Rocks.Limestone : Rocks.Granite).ToArray();
        LayerColumns col = VolcanicCones.WithLava(LayerColumns.FromColumns(bottom, rock, 1), r, r.Z);
        Assert.Equal(2, col.NLayers);
        byte[] top = col.RockAt(r.Z);
        for (int c = 0; c < g.NCells; c++)
        {
            Assert.Equal(r.Thickness[c] > 0.0 ? Rocks.Volcanic : Rocks.Limestone, top[c]);
        }
    }

    [Fact]
    public void TubesRunDownhillUnderARoofAndOnlyInShields()
    {
        CellGraph g = Graph.FlatGraph(N, N, Dx, 0.0, 0, (-0.5 * N * Dx, 0.5 * N * Dx));
        Config many = Cfg.WithOverrides([new("volcanoes.tube_density_per_m2", 1.0e-6)]);
        bool[] outlet = Enumerable.Range(0, g.NCells).Select(c => c / N is 0 or N - 1 || c % N is 0 or N - 1).ToArray();
        long[] self = Enumerable.Range(0, g.NCells).Select(c => (long)c).ToArray();
        ConeResult Run(bool shield) => VolcanicCones.Apply(
            g, new double[g.NCells], outlet, self, Enumerable.Repeat(1.0, g.NCells).ToArray(), new double[g.NCells], null,
            [new SiteVolcano(Make(0.0, shield), 0.0, 0.0)], many)!;
        Assert.Empty(Run(shield: false).Tubes);
        List<LavaTube> tubes = Run(shield: true).Tubes;
        Assert.NotEmpty(tubes);
        foreach (LavaTube t in tubes)
        {
            for (int k = 1; k < t.NPoints; k++)
            {
                Assert.True(t.Points[(k * 4) + 2] <= t.Points[((k - 1) * 4) + 2], "용암 동굴의 바닥은 내려가기만 해야 합니다");
            }
        }
        // 목차에 적었다가 다시 읽어도 같은 길이어야 합니다 (0.01 m 까지).
        var diag = new OrderedDictionary<string, object?>
        {
            ["stages"] = new OrderedDictionary<string, object?> { ["volcanoes"] = VolcanicCones.Describe(Run(shield: true)) },
        };
        List<LavaTube> back = VolcanicCones.TubesFrom(diag);
        Assert.Equal(tubes.Count, back.Count);
        for (int i = 0; i < tubes.Count; i++)
        {
            Assert.Equal(tubes[i].Points.Length, back[i].Points.Length);
            Assert.All(tubes[i].Points.Zip(back[i].Points), p => Assert.Equal(p.First, p.Second, 0.0051));
        }
    }

    // 행성에서 고른 화산 유역을 끝까지 만들어, 용암 동굴이 화산암 속의 빈 곳으로 실제로 뚫렸는지 봅니다.
    [Fact]
    public void VolcanoHeroHasHollowTubesInVolcanicRock()
    {
        // tiny 의 행성 칸은 한 변이 약 300 km 라 화산을 작고 촘촘하게 두고, 유역은 한 변 25.6 km 로 넓혀 화산이 출구를 덮지 않게 합니다.
        Config cfg = Cfg.WithOverrides(
        [
            new("planet.seed", 1L), new("volcanoes.tube_density_per_m2", 1.0e-6), new("volcanoes.rift_spacing_m", 3_000.0),
            new("volcanoes.cone_volume_m3", 2.0e9), new("profile.hero.size_m", 25_600.0), new("profile.hero.spacing_m", 200.0),
        ]);
        PlanetState planet = Pipeline.GeneratePlanet(cfg, null);
        // tiny 에서는 히어로 후보 칸이 몇 개뿐이라, 완만한 화산이 칸 가운데에서 8 km 안에 있는 후보 칸을 찾아 자리를 직접 줍니다.
        VolcanoSettings st = Volcanoes.Settings(cfg)!;
        double[] unit = planet.Graph.Unit();
        (_, _, bool[] candidate) = Finder.ScoreCells(planet, cfg);
        double near = Math.Cos(8_000.0 / cfg.F("planet.radius_m"));
        int cell = Enumerable.Range(0, planet.Graph.NCells).First(c => candidate[c] && Volcanoes.InCell(planet.Graph, planet.Fields, c, st, cfg.I("planet.seed"))
            .Any(v => v.IsShield && v.AgeYr < 2.0e5
                && (v.Unit[0] * unit[c * 3]) + (v.Unit[1] * unit[(c * 3) + 1]) + (v.Unit[2] * unit[(c * 3) + 2]) > near));
        double lat = Math.Asin(unit[(cell * 3) + 2]) * 180.0 / Math.PI;
        double lon = Math.Atan2(unit[(cell * 3) + 1], unit[cell * 3]) * 180.0 / Math.PI;
        cfg = cfg.WithOverrides([new("hero.site_lat_lon_deg", new List<object?> { lat, lon })]);
        HeroState hero = Pipeline.GenerateHero(cfg, planet, null);
        double[] rise = hero.Fields.GetFloat64("volcano_rise_m");
        Assert.Contains(rise, v => v > 0.0);
        var vol = new HeroVolume(hero, cfg);
        Assert.True(vol.LavaTubeM > 0.0, "tiny 시드 1 의 화산 유역에 용암 동굴이 없어 시험이 아무것도 확인하지 않습니다");
        var mid = new List<double>();
        var under = new List<double>();
        for (int e = 0; e < vol.CapR.Length; e++)
        {
            if (vol.CapLava[e])
            {
                double[] p = Enumerable.Range(0, 3).Select(k => 0.5 * (vol.CapA[(e * 3) + k] + vol.CapB[(e * 3) + k])).ToArray();
                mid.AddRange(p);
                under.AddRange([p[0], p[1], Math.Min(vol.CapA[(e * 3) + 2], vol.CapB[(e * 3) + 2]) - vol.CapR[e] - 3.0]);
            }
        }
        // 거리 값은 빈 곳에서 양수, 바위 안에서 음수입니다.
        Assert.All(vol.Sample(mid.ToArray()).D, v => Assert.True(v > 0.0f, $"용암 동굴 가운데가 바위로 막혀 있습니다 (거리 값 {v})"));
        float[] below = vol.Sample(under.ToArray()).D;
        Assert.True(below.Count(v => v < 0.0f) > 0.95 * below.Length, "용암 동굴 3 m 아래는 거의 모두 바위여야 합니다");
    }
}
