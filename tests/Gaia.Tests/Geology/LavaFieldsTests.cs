using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.Geology;
using Xunit;

namespace Gaia.Tests.Geology;

/// <summary>용암이 덮은 땅 (docs/pipeline.md 5.4).</summary>
public sealed class LavaFieldsTests
{
    private static readonly Lazy<(Config Cfg, PlanetState Planet)> Tiny = new(() =>
    {
        Config cfg = Config.LoadConfig("earth", "tiny");
        return (cfg, Pipeline.GeneratePlanet(cfg, null));
    });

    /// <summary>
    /// 용암이 있는 칸의 지표는 화산암이고, 용암층의 바닥 아래는 원래 암석입니다. 용암이 없는 칸의 바닥은 어느 산보다 높습니다.
    /// </summary>
    [Fact]
    public void LavaIsTheSurfaceWhereItIsThick()
    {
        FieldSet f = Tiny.Value.Planet.Fields;
        double[] thick = f.GetFloat64(LavaFields.ThicknessField);
        double[] floor = f.GetFloat64(LavaFields.BaseField);
        double[] z = f.GetFloat64("z_m");
        byte[] rock = f.Get<byte>("surface_rock");
        bool[] ocean = f.Get<bool>("is_ocean");
        double[] area = Tiny.Value.Planet.Graph.Area;
        double land = 0.0;
        double lava = 0.0;
        for (int c = 0; c < z.Length; c++)
        {
            if (ocean[c])
            {
                Assert.Equal(0.0, thick[c]);
                continue;
            }
            land += area[c];
            if (thick[c] > 1.0)
            {
                lava += area[c];
                Assert.Equal(Rocks.Volcanic, rock[c]);
                Assert.InRange(floor[c], z[c] - LavaFields.ProvinceMaxM - 1.0, z[c]);
            }
            else if (thick[c] == 0.0)
            {
                Assert.True(floor[c] >= z[c], $"칸 {c}: 용암이 없는데 바닥 {floor[c]} m 가 지표 {z[c]} m 보다 낮습니다");
            }
        }
        // 지구 육지의 6~8% 가 화산암입니다. 대지의 수를 뽑기 때문에 행성마다 다릅니다.
        Assert.InRange(lava / land, 0.02, 0.15);
    }

    [Fact]
    public void SameSeedSamePlacesAndOldPlateausShrink()
    {
        (Config cfg, PlanetState planet) = Tiny.Value;
        var a = LavaFields.Place(planet.Graph, planet.Fields, cfg)!.Value;
        var b = LavaFields.Place(planet.Graph, planet.Fields, cfg)!.Value;
        Assert.Equal(a.ThicknessM, b.ThicknessM);
        Assert.NotEmpty(a.Provinces);
        // 오래될수록 많이 깎이므로, 반으로 줄어드는 햇수를 줄이면 남는 넓이도 줄어듭니다.
        Config fast = cfg.WithOverrides([new KeyValuePair<string, object?>("lava_fields.province_half_life_myr", 10.0)]);
        double kept = a.Provinces.Sum(p => p.KeptM2);
        double less = LavaFields.Place(planet.Graph, planet.Fields, fast)!.Value.Provinces.Sum(p => p.KeptM2);
        Assert.True(less < kept, $"{less} m² 는 {kept} m² 보다 작아야 합니다");
    }

    [Fact]
    public void WithLavaCoversOnlyAboveTheBase()
    {
        LayerColumns columns = LayerColumns.FromColumns([0.0, 0.0], [Rocks.Limestone, Rocks.Granite, Rocks.Limestone, Rocks.Granite], 1);
        LayerColumns covered = LavaFields.WithLava(columns, [500.0, 10_000.0]);
        Assert.Equal([Rocks.Volcanic, Rocks.Limestone], Model.SurfaceRock(covered, [900.0, 900.0]));
        Assert.Equal([Rocks.Limestone, Rocks.Limestone], Model.SurfaceRock(covered, [400.0, 400.0]));
        Assert.Equal([Rocks.Granite, Rocks.Granite], Model.SurfaceRock(covered, [-1.0, -1.0]));
    }

    [Fact]
    public void BadSettingsAreExplained()
    {
        Config cfg = Config.LoadConfig("earth", "tiny");
        var e = Assert.Throws<ArgumentException>(() =>
            LavaFields.Settings(cfg.WithOverrides([new KeyValuePair<string, object?>("lava_fields.arc_share", 1.5)])));
        Assert.Contains("1.5", e.Message);
        Assert.Null(LavaFields.Settings(cfg.WithOverrides([new KeyValuePair<string, object?>("lava_fields.enabled", false)])));
    }
}
