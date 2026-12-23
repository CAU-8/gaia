using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.Planet;
using Xunit;

namespace Gaia.Tests.Planet;

/// <summary>바람이 바다에서 실어 온 물기 (docs/pipeline.md 4.5).</summary>
public sealed class MoistureTests
{
    private static Config Cfg(params (string Key, object Value)[] overrides) =>
        Config.LoadConfig("earth", "tiny").WithOverrides(overrides.Select(o => new KeyValuePair<string, object?>(o.Key, o.Value)));

    // 경도 −60~60°, 위도 0~60° 에만 네모난 대륙이 있는 행성.
    private static (CellGraph Graph, bool[] Ocean, double[] Lat, double[] Lon) OneContinent(Config cfg)
    {
        CellGraph g = Graph.SphereGraph(32, cfg.F("planet.radius_m"));
        double[] unit = g.Unit();
        double[] lat = new double[g.NCells];
        double[] lon = new double[g.NCells];
        bool[] ocean = new bool[g.NCells];
        for (int c = 0; c < g.NCells; c++)
        {
            lat[c] = Math.Asin(Math.Clamp(unit[(c * 3) + 2], -1.0, 1.0)) * 180.0 / Math.PI;
            lon[c] = Math.Atan2(unit[(c * 3) + 1], unit[c * 3]) * 180.0 / Math.PI;
            ocean[c] = !(Math.Abs(lon[c]) < 60.0 && lat[c] > 0.0 && lat[c] < 60.0);
        }
        return (g, ocean, lat, lon);
    }

    private static double Mean(double[] v, Func<int, bool> pick) => Enumerable.Range(0, v.Length).Where(pick).Average(c => v[c]);

    /// <summary>바람이 바다에서 들어오는 쪽이 젖고 반대쪽이 마릅니다: 무역풍 띠에서는 동쪽, 편서풍 띠에서는 서쪽.</summary>
    [Fact]
    public void WindwardCoastsAreWetter()
    {
        Config cfg = Cfg(("planet.axis", new List<object?> { 0.0, 0.0, 1.0 }));
        (CellGraph g, bool[] ocean, double[] lat, double[] lon) = OneContinent(cfg);
        double[] f = Moisture.Compute(g, ocean, null, cfg)!.Value.Factor;
        Assert.All(f, v => Assert.InRange(v, 0.0, 1.0));
        double Coast(double latLo, double latHi, bool east) => Mean(f, c =>
            !ocean[c] && lat[c] > latLo && lat[c] < latHi && (east ? lon[c] > 45.0 : lon[c] < -45.0));
        Assert.True(Coast(10.0, 22.0, east: true) > 1.2 * Coast(10.0, 22.0, east: false));
        Assert.True(Coast(42.0, 55.0, east: false) > 1.2 * Coast(42.0, 55.0, east: true));
        // 바다 위의 공기는 대륙 안쪽보다 물기가 많습니다.
        Assert.True(Mean(f, c => ocean[c] && lat[c] > 10.0 && lat[c] < 50.0) > 1.5 * Mean(f, c => !ocean[c] && Math.Abs(lon[c]) < 20.0));
    }

    /// <summary>위도 28° 둘레에서 동쪽 바다를 낀 땅은 여름비가 내려, 같은 위도의 서쪽 땅보다 훨씬 젖습니다 (상하이와 사하라).</summary>
    [Fact]
    public void SummerRainFallsOnTheEasternSubtropics()
    {
        Config cfg = Cfg(("planet.axis", new List<object?> { 0.0, 0.0, 1.0 }));
        (CellGraph g, bool[] ocean, double[] lat, double[] lon) = OneContinent(cfg);
        double[] summer = Moisture.Compute(g, ocean, null, cfg)!.Value.SummerRain;
        double[] rain = Climate.GenerateClimate(g, cfg, ocean: ocean).GetFloat64("precip_m_per_yr");
        bool Belt(int c) => !ocean[c] && lat[c] > 23.0 && lat[c] < 33.0;
        double east = Mean(rain, c => Belt(c) && lon[c] > 45.0);
        double west = Mean(rain, c => Belt(c) && lon[c] < -30.0);
        Assert.True(east > 0.6 && east > 3.0 * west, $"동쪽 {east:F2} m/yr, 서쪽 {west:F2} m/yr");
        Assert.True(Mean(summer, c => Math.Abs(lat[c]) > 65.0) < 0.05);
    }

    /// <summary>산맥을 넘은 바람은 마릅니다.</summary>
    [Fact]
    public void MountainsCastARainShadow()
    {
        Config cfg = Cfg(("planet.axis", new List<object?> { 0.0, 0.0, 1.0 }));
        (CellGraph g, bool[] ocean, double[] lat, double[] lon) = OneContinent(cfg);
        double[] z = new double[g.NCells];
        for (int c = 0; c < z.Length; c++)
        {
            z[c] = !ocean[c] && lon[c] > -45.0 && lon[c] < -30.0 ? 4_000.0 : 0.0;
        }
        double[] flat = Moisture.Compute(g, ocean, null, cfg)!.Value.Factor;
        double[] high = Moisture.Compute(g, ocean, z, cfg)!.Value.Factor;
        bool Lee(int c) => !ocean[c] && lat[c] > 42.0 && lat[c] < 55.0 && lon[c] > -20.0 && lon[c] < 10.0;
        Assert.True(Mean(high, Lee) < 0.85 * Mean(flat, Lee));
    }

    [Fact]
    public void OffWithoutTheSection()
    {
        Config off = Cfg(("moisture.enabled", false));
        (CellGraph g, bool[] ocean, _, _) = OneContinent(off);
        Assert.Null(Moisture.Compute(g, ocean, null, off));
        Assert.Null(Moisture.Compute(Graph.FlatGraph(8, 8, 25.0), new bool[64], null, Cfg()));
        Assert.Throws<ArgumentException>(() => Moisture.Settings(Cfg(("moisture.dry_floor", 0.0))));
    }
}
