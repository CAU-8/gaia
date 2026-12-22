using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.Geology;
using Xunit;

namespace Gaia.Tests.Geology;

/// <summary>대륙 안쪽의 퇴적층 두께와 층 기둥 (docs/pipeline.md 5.3).</summary>
public sealed class SedimentCoverTests
{
    private static readonly SedimentCoverSettings St = new(WavelengthM: 1.0e6, ShieldFraction: 0.22, BasinFraction: 0.30);

    private static (double[] Bottom, byte[] Rock) Column(double basementTop)
    {
        double[] bottom = new double[Model.NLayers];
        byte[] rock = new byte[Model.NLayers + 1];
        SedimentCover.WriteColumn(basementTop, Model.NLayers, bottom, rock);
        return (bottom, rock);
    }

    private static byte RockAt(double basementTop, double z)
    {
        (double[] bottom, byte[] rock) = Column(basementTop);
        return Model.RockAt(bottom, rock, Model.NLayers, [z])[0];
    }

    [Theory]
    [InlineData(0.0, -3000.0)]
    [InlineData(0.11, -1500.0)]
    [InlineData(0.22, 0.0)]
    [InlineData(0.46, 1500.0)]
    [InlineData(0.70, 3000.0)]
    [InlineData(1.0, 8000.0)]
    public void ThicknessGrowsFromShieldToBasin(double q, double want) => Assert.Equal(want, SedimentCover.Thickness(q, St), 6);

    /// <summary>기반암 꼭대기 위로 사암 315 m, 셰일 315 m, 석회암 270 m 가 되풀이됩니다.</summary>
    [Fact]
    public void LayersRepeatAboveTheBasement()
    {
        const double top = -1200.0;
        Assert.Equal(Rocks.Limestone, RockAt(top, top + 1799.0));  // 두 벌(1,800 m)의 꼭대기 바로 아래
        Assert.Equal(Rocks.Shale, RockAt(top, top + 900.0 + 400.0));
        Assert.Equal(Rocks.Sandstone, RockAt(top, top + 900.0 + 100.0));
        // 기반암이 얕으면 기둥 안에 기반암까지 들어갑니다.
        Assert.Equal(Rocks.Sandstone, RockAt(200.0, 300.0));
        Assert.Equal(Rocks.Granite, RockAt(200.0, 199.0));
        // 더 깊이 깎인 순상지는 지표가 모두 편마암입니다.
        Assert.Equal(Rocks.Gneiss, RockAt(2500.0, 900.0));
        // 깊은 분지의 맨 위는 굳지 않은 흙과 자갈입니다.
        Assert.Equal(Rocks.Alluvium, RockAt(SedimentCover.ReferenceM - 8000.0, 0.0));
        Assert.NotEqual(Rocks.Alluvium, RockAt(SedimentCover.ReferenceM - 8000.0, -320.0));
    }

    [Fact]
    public void BottomsNeverRiseDownwards()
    {
        for (double top = -8000.0; top <= 3300.0; top += 37.0)
        {
            (double[] bottom, byte[] rock) = Column(top);
            for (int k = 1; k < bottom.Length; k++)
            {
                Assert.True(bottom[k] <= bottom[k - 1], $"기반암 꼭대기 {top} m: 층 {k} 의 바닥 {bottom[k]} m 가 위층 바닥 {bottom[k - 1]} m 보다 높습니다");
            }
            Assert.All(rock, r => Assert.InRange(r, (byte)0, (byte)(Rocks.NRocks - 1)));
        }
    }

    /// <summary>행성에서 순상지와 분지가 차지하는 넓이의 몫이 설정과 같고, 지표가 한 가지 암석으로 덮이지 않습니다.</summary>
    [Fact]
    public void PlanetSharesMatchTheSettings()
    {
        Config cfg = Config.LoadConfig("earth", "tiny");
        PlanetState p = Pipeline.GeneratePlanet(cfg, null);
        double[] top = p.Fields.GetFloat64(SedimentCover.Field);
        bool[] ocean = p.Fields.Get<bool>("is_ocean");
        byte[] template = p.Fields.Get<byte>("template_id");
        double all = 0.0;
        double shield = 0.0;
        double basin = 0.0;
        for (int c = 0; c < top.Length; c++)
        {
            if (ocean[c] || template[c] != Model.Platform)
            {
                continue;
            }
            double a = p.Graph.Area[c];
            all += a;
            shield += top[c] > SedimentCover.ReferenceM ? a : 0.0;
            basin += top[c] < SedimentCover.ReferenceM - SedimentCover.PlatformMaxM ? a : 0.0;
        }
        Assert.Equal(0.22, shield / all, 0.01);
        Assert.Equal(0.30, basin / all, 0.01);
        byte[] rock = p.Fields.Get<byte>("surface_rock");
        var land = Enumerable.Range(0, rock.Length).Where(c => !ocean[c]).GroupBy(c => rock[c]).ToDictionary(g => g.Key, g => g.Count());
        Assert.True(land.Values.Max() < 0.5 * land.Values.Sum(), "한 가지 암석이 육지의 절반을 넘게 덮었습니다");
        Assert.Contains(Rocks.Limestone, land.Keys);
        Assert.Contains(Rocks.Shale, land.Keys);
    }

    [Fact]
    public void WrongSharesAreRejected()
    {
        Config cfg = Config.LoadConfig("earth", "tiny").WithOverrides([new KeyValuePair<string, object?>("sediment_cover.shield_fraction", 0.8)]);
        ArgumentException e = Assert.Throws<ArgumentException>(() => SedimentCover.Settings(cfg));
        Assert.Contains("shield_fraction 0.8", e.Message, StringComparison.Ordinal);
    }
}
