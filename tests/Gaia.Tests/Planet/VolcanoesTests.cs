using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.Planet;
using Xunit;

namespace Gaia.Tests.Planet;

/// <summary>화산의 크기와 단면, 그리고 판에서 정한 자리(Volcanoes)를 봅니다.</summary>
public sealed class VolcanoesTests
{
    private static readonly Lazy<(Config Cfg, PlanetState Planet)> Tiny = new(() =>
    {
        Config cfg = Config.LoadConfig("earth", "tiny");
        return (cfg, Pipeline.GeneratePlanet(cfg, null));
    });

    // 부피에서 정한 높이와 반지름으로 단면을 돌려 부피를 다시 재면 처음 부피가 나와야 합니다.
    [Theory]
    [InlineData(1.8e10, 0.12, false)]
    [InlineData(1.8e10, 0.07, true)]
    [InlineData(2.0e8, 0.12, false)]
    public void ProfileEnclosesTheAskedVolume(double volume, double ratio, bool shield)
    {
        (double h, double r) = Volcanoes.SizeFromVolume(volume, ratio, shield);
        Assert.Equal(ratio, h / (2.0 * r), 12);
        double rs = Volcanoes.SummitRatio * r;
        double Z(double x) => shield ? Volcanoes.ShieldProfile(x, h, r) : Volcanoes.ConeProfile(x, h, r, rs);
        const int N = 20_000;
        double sum = 0.0;
        double last = double.PositiveInfinity;
        for (int i = 0; i < N; i++)
        {
            double x = (i + 0.5) * r / N;
            double z = Z(x);
            Assert.True(z <= last + 1e-9 && z >= 0.0, $"반지름 {x:F0} m 에서 높이 {z:F2} m 가 안쪽 {last:F2} m 보다 높거나 음수입니다");
            last = z;
            sum += 2.0 * Math.PI * x * z * r / N;
        }
        Assert.Equal(1.0, sum / volume, 4);
        Assert.Equal(h, Z(0.0), 9);
        Assert.Equal(0.0, Z(r), 6);
        Assert.True(Z(1.2 * r) < 0.0, "밑면 밖에서는 용암이 골짜기로 내려가게 음수여야 합니다");
    }

    [Fact]
    public void VolcanoesStandWherePlatesPutThem()
    {
        (Config cfg, PlanetState planet) = Tiny.Value;
        FieldSet f = planet.Fields;
        byte[] count = f.Get<byte>("volcano_count");
        byte[] kind = f.Get<byte>("volcano_kind");
        double[] age = f.GetFloat64("volcano_age_yr");
        double[] dConv = f.GetFloat64("dist_convergent_m");
        double[] dDiv = f.GetFloat64("dist_divergent_m");
        sbyte[] side = f.Get<sbyte>("subduction_side");
        byte[] crust = f.Get<byte>("crust_type");
        double half = Math.Max(cfg.F("volcanoes.belt_half_width_m"), 0.6 * planet.Graph.Spacing);
        double arc = Uplift.ArcDistanceM(cfg);
        for (int c = 0; c < count.Length; c++)
        {
            Assert.Equal(count[c] > 0, kind[c] > 0);
            Assert.Equal(count[c] > 0, double.IsFinite(age[c]));
            if (kind[c] == Volcanoes.KindArc)
            {
                Assert.Equal(1, side[c]);
                Assert.InRange(dConv[c], arc - half, arc + half);
            }
            else if (kind[c] == Volcanoes.KindRift)
            {
                Assert.Equal(1, crust[c]);
                Assert.True(dDiv[c] <= half);
            }
            if (kind[c] is Volcanoes.KindArc or Volcanoes.KindRift)
            {
                Assert.InRange(age[c], 0.0, cfg.F("volcanoes.keep_yr"));
            }
        }
        Assert.Contains(Volcanoes.KindArc, kind);
        Assert.Contains(Volcanoes.KindHotspot, kind);
    }

    [Fact]
    public void IslandsRiseOnlyFromOceanicCrust()
    {
        FieldSet f = Tiny.Value.Planet.Fields;
        double[] rise = f.GetFloat64("volcano_rise_m");
        byte[] crust = f.Get<byte>("crust_type");
        bool[] ocean = f.Get<bool>("is_ocean");
        double[] z = f.GetFloat64("z_m");
        int n = 0;
        for (int c = 0; c < rise.Length; c++)
        {
            if (rise[c] > 0.0)
            {
                n++;
                Assert.Equal(0, crust[c]);
                Assert.False(ocean[c]);
                Assert.True(z[c] > 0.0);
            }
        }
        Assert.True(n > 0, "tiny 시드 0 에 화산섬이 없어 시험이 아무것도 확인하지 않습니다");
    }

    // 칸에 적힌 개수와 가장 젊은 나이가, 칸 번호에서 다시 만든 화산과 맞아야 합니다. 묶음을 다시 읽은 실행이 이 약속에 기댑니다.
    [Fact]
    public void CellsRebuildTheSameVolcanoes()
    {
        (Config cfg, PlanetState planet) = Tiny.Value;
        VolcanoSettings st = Volcanoes.Settings(cfg)!;
        byte[] count = planet.Fields.Get<byte>("volcano_count");
        byte[] crust = planet.Fields.Get<byte>("crust_type");
        byte[] kind = planet.Fields.Get<byte>("volcano_kind");
        bool[] ocean = planet.Fields.Get<bool>("is_ocean");
        double[] age = planet.Fields.GetFloat64("volcano_age_yr");
        int n = 0;
        for (int c = 0; c < count.Length; c++)
        {
            List<Volcano> list = Volcanoes.InCell(planet.Graph, planet.Fields, c, st, cfg.I("planet.seed"));
            // 바다 지각이라도 화산 줄이 물 위로 솟은 칸은 육지 화산을 가집니다.
            bool land = crust[c] == 1 || (kind[c] == Volcanoes.KindArc && !ocean[c]);
            Assert.Equal(land ? count[c] : 0, list.Count);
            if (list.Count > 0)
            {
                n++;
                Assert.Equal(age[c], list.Min(v => v.AgeYr), 6);
                Assert.All(list, v => Assert.InRange(v.HeightM, 50.0, 6_000.0));
            }
        }
        Assert.True(n > 0);
    }

    [Fact]
    public void DisabledSettingLeavesNoVolcano()
    {
        Config cfg = Config.LoadConfig("earth", "tiny").WithOverrides([new("volcanoes.enabled", false)]);
        Assert.Null(Volcanoes.Settings(cfg));
        FieldSet f = Pipeline.GeneratePlanet(cfg, null).Fields;
        Assert.All(f.Get<byte>("volcano_count"), v => Assert.Equal(0, v));
        Assert.All(f.GetFloat64("volcano_rise_m"), v => Assert.Equal(0.0, v));
    }
}
