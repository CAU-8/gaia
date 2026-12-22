using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.Planet;
using Xunit;

namespace Gaia.Tests.Planet;

/// <summary>바다의 화산 줄이 지각을 두껍게 하고 섬을 만드는지 봅니다 (docs/pipeline.md 4.11).</summary>
public sealed class IslandArcsTests
{
    private static readonly Lazy<(Config Cfg, PlanetState Planet)> Tiny = new(() =>
    {
        Config cfg = Config.LoadConfig("earth", "tiny");
        return (cfg, Pipeline.GeneratePlanet(cfg, null));
    });

    // 값이 고른 판: 모든 칸이 바다 지각이고 위쪽 판이며, 해구까지의 거리만 칸마다 다릅니다.
    private static (CellGraph Graph, FieldSet Fields) Uniform(Config cfg, double ageMyr, double speed, double offsetM = 0.0)
    {
        CellGraph g = Graph.SphereGraph(8, cfg.F("planet.radius_m"));
        int n = g.NCells;
        T[] Fill<T>(T v) => Enumerable.Repeat(v, n).ToArray();
        return (g, new FieldSet
        {
            ["crust_type"] = Fill((byte)0),
            ["crust_thickness_m"] = Fill(cfg.F("crust.oceanic_thickness_m")),
            ["convergence_kind"] = Fill(Plates.KindOceanOcean),
            ["subduction_side"] = Fill((sbyte)1),
            ["convergence_m_per_yr"] = Fill(speed),
            ["dist_convergent_m"] = Fill(Uplift.ArcDistanceM(cfg) + offsetM),
            ["ocean_age_myr"] = Fill(ageMyr),
        });
    }

    private static Config Even(params KeyValuePair<string, object?>[] more) =>
        Config.LoadConfig("earth", "tiny").WithOverrides([new("island_arcs.segment_spread", 0.0), .. more]);

    [Fact]
    public void ThicknessFollowsSpeedAndAge()
    {
        Config cfg = Even();
        double At(double age, double speed, double offset = 0.0)
        {
            (CellGraph g, FieldSet f) = Uniform(cfg, age, speed, offset);
            return IslandArcs.Thickening(g, f, cfg).ThickeningM[0];
        }
        // 60 m²/yr × (0.03 ÷ 0.03) × 2천만 년 ÷ 150 km = 8 km.
        Assert.Equal(8_000.0, At(20.0, 0.03), 6);
        Assert.Equal(4_000.0, At(20.0, 0.015), 6);
        Assert.Equal(4_000.0, At(10.0, 0.03), 6);
        // 바다 바닥이 아주 오래돼도 화산 줄은 max_age_yr 까지만 자랍니다.
        Assert.Equal(At(50.0, 0.02), At(180.0, 0.02), 6);
        // 가장 두꺼운 값에서 멈춥니다.
        Assert.Equal(cfg.F("island_arcs.max_thickness_m") - cfg.F("crust.oceanic_thickness_m"), At(180.0, 0.2), 6);
        // 줄에서 멀수록 얇습니다.
        Assert.True(At(20.0, 0.03, 100_000.0) < 0.3 * At(20.0, 0.03));
    }

    // 알류샨 열도 동쪽: 지각 35 km, 수심 0~500 m. 여기서는 오래된 바다 바닥(기준 고도에서 약 5 km)이 떠오른 높이만 봅니다.
    [Fact]
    public void RiseIsIsostatic()
    {
        Config cfg = Even();
        (CellGraph g, FieldSet f) = Uniform(cfg, 180.0, 0.2);
        (double[] thick, double[] rise) = IslandArcs.Thickening(g, f, cfg);
        double want = thick[0] * (3_300.0 - 2_950.0) / (3_300.0 - 1_030.0);
        Assert.All(rise, r => Assert.Equal(want, r, 6));
        Assert.InRange(rise[0], 4_000.0, 5_000.0);
    }

    [Fact]
    public void OnlyTheUpperOceanicPlateThickens()
    {
        (Config cfg, PlanetState planet) = Tiny.Value;
        FieldSet f = planet.Fields.Copy();
        (double[] thick, _) = IslandArcs.Thickening(planet.Graph, f, cfg);
        byte[] crust = f.Get<byte>("crust_type");
        sbyte[] side = f.Get<sbyte>("subduction_side");
        for (int c = 0; c < thick.Length; c++)
        {
            if (thick[c] > 0.0)
            {
                Assert.Equal(0, crust[c]);
                Assert.Equal(1, side[c]);
            }
        }
        Assert.True(f.GetFloat64("crust_thickness_m").Where((_, c) => crust[c] == 0).Max() <= cfg.F("island_arcs.max_thickness_m") + 1e-6);
        Assert.True(f.GetFloat64("crust_thickness_m").Where((_, c) => crust[c] == 0).Max() > 1.5 * cfg.F("crust.oceanic_thickness_m"));
    }

    // 작은 섬의 수·넓이·높이는 칸 번호에서 다시 만든 화산과 맞아야 하고, 바다의 화산 줄에만 있어야 합니다.
    [Fact]
    public void IsletsMatchTheVolcanoesUnderTheSea()
    {
        (Config cfg, PlanetState planet) = Tiny.Value;
        FieldSet f = planet.Fields;
        VolcanoSettings st = Volcanoes.Settings(cfg)!;
        byte[] count = f.Get<byte>("islet_count");
        double[] area = f.GetFloat64("islet_area_m2");
        double[] peak = f.GetFloat64("islet_peak_m");
        bool[] ocean = f.Get<bool>("is_ocean");
        byte[] kind = f.Get<byte>("volcano_kind");
        for (int c = 0; c < count.Length; c++)
        {
            Assert.Equal(count[c] > 0, area[c] > 0.0);
            Assert.Equal(count[c] > 0, peak[c] > 0.0);
            if (count[c] > 0)
            {
                Assert.True(ocean[c]);
                Assert.Equal(Volcanoes.KindArc, kind[c]);
                List<Volcano> all = Volcanoes.UnderSea(planet.Graph, f, c, st, cfg.I("planet.seed"));
                Assert.True(count[c] <= all.Count);
                Assert.True(peak[c] <= all.Max(v => v.HeightM));
            }
        }
        Assert.True(count.Sum(k => (int)k) > 0, "tiny 시드 0 에 작은 섬이 없어 시험이 아무것도 확인하지 않습니다");
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(400.0)]
    [InlineData(900.0)]
    public void WaterlineIsWhereTheConeMeetsTheSea(double depth)
    {
        var v = new Volcano([0, 0, 1], Volcanoes.KindArc, 0.0, 1_600.0, 6_700.0, Volcanoes.SummitRatio * 6_700.0, 100.0, 1);
        double r = Volcanoes.WaterlineRadius(v, depth);
        Assert.Equal(depth, Volcanoes.ConeProfile(r, v.HeightM, v.BaseRadiusM, v.SummitRadiusM), 3);
        Assert.Equal(0.0, Volcanoes.WaterlineRadius(v, 1_600.0));
    }

    [Fact]
    public void DisabledSettingLeavesTheSeaFloorAlone()
    {
        Config cfg = Even(new KeyValuePair<string, object?>("island_arcs.enabled", false));
        (CellGraph g, FieldSet f) = Uniform(cfg, 100.0, 0.05);
        (double[] thick, double[] rise) = IslandArcs.Thickening(g, f, cfg);
        Assert.All(thick, v => Assert.Equal(0.0, v));
        Assert.All(rise, v => Assert.Equal(0.0, v));
    }

    [Fact]
    public void DensityAboveMantleIsRejected()
    {
        Config cfg = Even(new KeyValuePair<string, object?>("island_arcs.crust_density", 3_400.0));
        (CellGraph g, FieldSet f) = Uniform(cfg, 100.0, 0.05);
        ArgumentException e = Assert.Throws<ArgumentException>(() => IslandArcs.Thickening(g, f, cfg));
        Assert.Contains("3400", e.Message, StringComparison.Ordinal);
    }
}
