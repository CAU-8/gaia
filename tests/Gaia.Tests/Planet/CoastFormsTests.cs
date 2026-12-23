using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.Planet;
using Xunit;

namespace Gaia.Tests.Planet;

/// <summary>해안의 모양 (docs/pipeline.md 4.8).</summary>
public sealed class CoastFormsTests
{
    [Fact]
    public void WavesGrowWithWindAndOpenWaterUntilTheyAreFull()
    {
        Assert.InRange(CoastForms.WaveHeight(10.0, 100_000.0), 1.5, 1.7);
        Assert.True(CoastForms.WaveHeight(10.0, 1_000.0) < CoastForms.WaveHeight(10.0, 10_000.0));
        Assert.Equal(CoastForms.WaveHeight(10.0, 1.0e6), CoastForms.WaveHeight(10.0, 1.0e7));
        Assert.Equal(0.0, CoastForms.WaveHeight(10.0, 0.0));
        Assert.True(CoastForms.WindSpeed(50.0) > CoastForms.WindSpeed(0.0));
        Assert.Equal(CoastForms.WindSpeed(50.0), CoastForms.WindSpeed(-50.0));
    }

    [Fact]
    public void DeltasNeedSedimentAndCalmSea()
    {
        // 문서의 예: 물 1,000 m³/s, 흙 0.1 m³/s, 파도 1 m, 조차 1.5 m 이면 74 %.
        Assert.InRange(CoastForms.DeltaProbability(1_000.0, 0.1, 1.0, 1.5), 0.73, 0.75);
        Assert.True(CoastForms.DeltaProbability(1_000.0, 0.1, 3.0, 1.5) < 0.5);
        Assert.Equal(1, CoastForms.DeltaChannels(10.0, 2.0));
        Assert.True(CoastForms.DeltaChannels(5_000.0, 1.0) > CoastForms.DeltaChannels(5_000.0, 2.0));
        Assert.Equal(40, CoastForms.DeltaChannels(1.0e9, 1.0));
    }

    /// <summary>모든 해안 칸에 모양이 하나씩 있고, 물 깊이·절벽·물길 수는 그 모양에만 있습니다. 끄면 필드를 만들지 않습니다.</summary>
    [Fact]
    public void EveryCoastalCellGetsOneForm()
    {
        Config cfg = Config.LoadConfig("earth", "tiny");
        PlanetState planet = Pipeline.GeneratePlanet(cfg, null);
        FieldSet f = planet.Fields;
        byte[] form = f.Get<byte>("coast_form");
        byte[] kind = f.Get<byte>("coast_kind");
        double[] cliff = f.GetFloat64("sea_cliff_m");
        double[] inlet = f.GetFloat64("inlet_depth_m");
        byte[] channels = f.Get<byte>("delta_channels");
        double[] lat = Climate.LatitudeRad(planet.Graph, cfg);
        for (int c = 0; c < form.Length; c++)
        {
            Assert.Equal(kind[c] != SeaFields.CoastNone, form[c] != CoastForms.None);
            Assert.Equal(form[c] == CoastForms.Delta, channels[c] > 0);
            Assert.Equal(form[c] is CoastForms.Fjord or CoastForms.DrownedValley, inlet[c] > 0.0);
            Assert.True(cliff[c] >= 0.0 && (form[c] != CoastForms.Cliff || cliff[c] >= CoastForms.CliffMinM));
        }
        Assert.Contains(CoastForms.Cliff, form);
        Assert.Contains(CoastForms.Fjord, form);
        double nearest = Enumerable.Range(0, form.Length).Where(c => form[c] == CoastForms.Fjord).Min(c => System.Math.Abs(lat[c])) * 180.0 / System.Math.PI;
        Assert.True(nearest > 30.0, $"피오르가 위도 {nearest:F0}° 에도 있습니다");
        Assert.Null(CoastForms.Compute(planet.Graph, f, cfg.WithOverrides([new KeyValuePair<string, object?>("coast.enabled", false)])));
    }

    /// <summary>화산이 이미 높은 땅에 더 쌓은 높이는 지각이 버티는 한계로 눌립니다.</summary>
    [Fact]
    public void VolcanoesOnHighGroundAreHeldDown()
    {
        Assert.InRange(Pipeline.SupportedRise(3_000.0, 6_000.0, 5_500.0), 2_250.0, 2_400.0);
        Assert.InRange(Pipeline.SupportedRise(1_000.0, 2_000.0, 5_500.0), 1_900.0, 2_000.0);
        Assert.Equal(0.0, Pipeline.SupportedRise(6_000.0, 500.0, 5_500.0));
        Assert.Equal(700.0, Pipeline.SupportedRise(3_000.0, 700.0, double.PositiveInfinity));
    }
}
