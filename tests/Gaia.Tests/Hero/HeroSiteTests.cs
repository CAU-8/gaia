using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.Hero;
using Xunit;

namespace Gaia.Tests.Hero;

/// <summary>설정 hero.site_lat_lon_deg 로 히어로 자리를 고르는 길 (Finder.FindHero, Finder.UnitFromLatLon).</summary>
public sealed class HeroSiteTests
{
    private static readonly Lazy<PlanetState> Planet = new(() => Pipeline.GeneratePlanet(Tiny(), null));

    private static Config Tiny(params double[] site)
    {
        var list = new List<object?>();
        foreach (double v in site)
        {
            list.Add(v);
        }
        return Config.LoadConfig("earth", "tiny")
            .WithOverrides(new List<KeyValuePair<string, object?>> { new("hero.site_lat_lon_deg", list) });
    }

    [Fact]
    public void UnitFromLatLonInvertsSiteFromCell()
    {
        Config cfg = Tiny();
        foreach (long cell in new long[] { 0, 591, 2721, Planet.Value.Graph.NCells - 1 })
        {
            HeroSite site = Finder.SiteFromCell(Planet.Value, cell, cfg);
            double[] u = Finder.UnitFromLatLon(site.LatDeg, site.LonDeg, cfg);
            for (int k = 0; k < 3; k++)
            {
                Assert.Equal(site.CenterUnit[k], u[k], 12);
            }
        }
    }

    [Fact]
    public void EmptySiteKeepsScoreChoiceAndSameSiteGivesSameCell()
    {
        Assert.Null(Finder.RequestedSite(Tiny()));
        HeroSite auto = Finder.FindHero(Planet.Value, Tiny());
        HeroSite picked = Finder.FindHero(Planet.Value, Tiny(auto.LatDeg, auto.LonDeg));
        Assert.Equal(auto.L0Cell, picked.L0Cell);
        Assert.Equal(auto.Score, picked.Score);
    }

    [Fact]
    public void OceanSiteStopsWithNearestCandidateThatWorks()
    {
        RunError e = Assert.Throws<RunError>(() => Finder.FindHero(Planet.Value, Tiny(0.0, 0.0)));
        Assert.Contains("바다 위", e.Message);
        int open = e.Message.LastIndexOf('[');
        int close = e.Message.LastIndexOf(']');
        string[] parts = e.Message[(open + 1)..close].Split(", ");
        double lat = double.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture);
        double lon = double.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
        HeroSite site = Finder.FindHero(Planet.Value, Tiny(lat, lon));
        Assert.Equal(lat, site.LatDeg, 2);
        Assert.Equal(lon, site.LonDeg, 2);
    }

    /// <summary>점수로 고른 자리에는 강이 흐르고 기복이 있습니다. 사람이 정한 자리에는 이 조건을 걸지 않습니다.</summary>
    [Fact]
    public void ScoreChoiceHasARiverAndRelief()
    {
        Config cfg = Tiny();
        PlanetState p = Planet.Value;
        bool[] candidate = Finder.CandidateMask(p, cfg);
        bool[] scenic = Finder.ScenicMask(p, cfg, candidate);
        int cell = (int)Finder.FindHero(p, cfg).L0Cell;
        Assert.True(scenic[cell]);
        Assert.True(p.Fields.GetFloat64("discharge_m3_per_yr")[cell]
            >= Finder.MinCentreFlow * cfg.F("rivers.min_discharge_m3_per_s") * Constants.SecondsPerYear);
        Assert.True(p.Fields.GetFloat64("relief_m")[cell] >= Finder.MinReliefM);
        Assert.True(p.Fields.GetFloat64("runoff_eff_m_per_yr")[cell] >= Finder.MinRunoffM);
        double[] uplift = p.Fields.GetFloat64("uplift_m_per_yr");
        Assert.All(Enumerable.Range(cell * 8, 8), k => Assert.True(p.Graph.Nbr[k] < 0 || uplift[p.Graph.Nbr[k]] > 0.0));
        int plain = Enumerable.Range(0, scenic.Length).First(c => candidate[c] && !scenic[c]);
        HeroSite site = Finder.SiteFromCell(p, plain, cfg);
        Assert.Equal(plain, Finder.FindHero(p, Tiny(site.LatDeg, site.LonDeg)).L0Cell);
    }

    [Fact]
    public void BadSiteValuesStopWithRunError()
    {
        Assert.Throws<RunError>(() => Finder.RequestedSite(Tiny(1.0, 2.0, 3.0)));
        Assert.Throws<RunError>(() => Finder.RequestedSite(Tiny(91.0, 0.0)));
        Assert.Throws<RunError>(() => Finder.RequestedSite(Tiny(0.0, 181.0)));
    }
}
