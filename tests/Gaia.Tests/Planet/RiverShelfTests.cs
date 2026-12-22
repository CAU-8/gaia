using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.Planet;
using Xunit;

namespace Gaia.Tests.Planet;

/// <summary>강 앞바다가 토사의 양만큼 메워지는지 봅니다 (docs/pipeline.md 7.7).</summary>
public sealed class RiverShelfTests
{
    private const double Depth = 4_000.0;

    private static Config Cfg(params (string Key, object? Value)[] more) =>
        Config.LoadConfig("earth", "tiny").WithOverrides(more.Select(m => new KeyValuePair<string, object?>(m.Key, m.Value)));

    // 북반구 육지(높이 100 m), 남반구 수심 4 km. 하구 하나에서만 토사가 나옵니다. 칸 한 변은 약 104 km 입니다.
    private static (CellGraph G, double[] Z, bool[] Sea, long[] Receiver, double[] Flux, int Mouth) OneRiver(double fluxM3PerYr)
    {
        CellGraph g = Graph.SphereGraph(96, 6_371_000.0);
        double[] unit = g.Unit();
        bool[] sea = Enumerable.Range(0, g.NCells).Select(c => unit[(c * 3) + 2] <= 0.0).ToArray();
        long[] rcv = Enumerable.Range(0, g.NCells).Select(c => (long)c).ToArray();
        double[] flux = new double[g.NCells];
        for (int c = 0; c < g.NCells; c++)
        {
            for (int s = 0; s < CellGraph.NSlots; s++)
            {
                int v = g.Nbr[(c * CellGraph.NSlots) + s];
                if (!sea[c] && v >= 0 && sea[v])
                {
                    rcv[c] = v;
                    flux[c] = fluxM3PerYr;
                    return (g, Array.ConvertAll(sea, b => b ? -Depth : 100.0), sea, rcv, flux, v);
                }
            }
        }
        throw new InvalidOperationException("해안이 없습니다");
    }

    private static double Volume(CellGraph g, double[] rise) => Enumerable.Range(0, rise.Length).Sum(c => rise[c] * g.Area[c]);

    [Fact]
    public void TheSedimentVolumeIsKept()
    {
        Config cfg = Cfg();
        (CellGraph g, double[] z, bool[] sea, long[] rcv, double[] flux, int mouth) = OneRiver(2.0e9);
        double[] rise = RiverShelf.Fill(g, z, sea, rcv, flux, cfg)!;
        double want = 2.0e9 * 2.58e6 * 0.5 * RiverShelf.RisePerRock(2_800.0, 2_300.0, 1_030.0, 3_300.0);
        Assert.Equal(want, Volume(g, rise), want * 1.0e-6);
        Assert.Equal(Depth - 85.0, rise[mouth], 6); // 하구 앞은 수심 85 m 까지 찹니다.
        Assert.All(Enumerable.Range(0, z.Length), c => Assert.True(rise[c] >= 0.0 && (sea[c] || rise[c] == 0.0) && z[c] + rise[c] <= Math.Max(z[c], -85.0)));
    }

    [Fact]
    public void BigRiversReachFartherThanSmallOnes()
    {
        int Shallow(double flux)
        {
            (CellGraph g, double[] z, bool[] sea, long[] rcv, double[] q, _) = OneRiver(flux);
            double[] rise = RiverShelf.Fill(g, z, sea, rcv, q, Cfg())!;
            return Enumerable.Range(0, z.Length).Count(c => sea[c] && z[c] + rise[c] > -200.0);
        }
        Assert.Equal(0, Shallow(1.0e6)); // 작은 강은 깊은 바다를 얕게 만들지 못합니다.
        int mid = Shallow(1.0e9);
        Assert.True(mid > 0 && Shallow(8.0e9) > 3 * mid);
    }

    [Fact]
    public void FilledSeabedIsAlluviumOnTheWholePlanet()
    {
        PlanetState p = Pipeline.GeneratePlanet(Cfg(), null);
        double[] rise = p.Fields.GetFloat64("sea_fill_m");
        byte[] rock = p.Fields.Get<byte>("surface_rock");
        bool[] sea = p.Fields.Get<bool>("is_ocean");
        int[] filled = Enumerable.Range(0, rise.Length).Where(c => rise[c] > 1.0).ToArray();
        Assert.NotEmpty(filled);
        Assert.All(filled, c => Assert.True(sea[c] && rock[c] == Gaia.Geology.Rocks.Alluvium));
        Assert.Equal(rock, p.Columns.RockAt(p.Fields.GetFloat64("z_m")));

        // 육지는 땅속까지 그대로입니다. 평균 높이 위의 능선에서 읽는 암석이 같아야 히어로 유역 자리가 바뀌지 않습니다.
        PlanetState off = Pipeline.GeneratePlanet(Cfg(("river_shelf.enabled", false)), null);
        foreach (double up in new[] { -500.0, 0.0, 800.0 })
        {
            double[] at = Array.ConvertAll(off.Fields.GetFloat64("z_m"), v => v + up);
            byte[] a = p.Columns.RockAt(at);
            byte[] b = off.Columns.RockAt(at);
            Assert.All(Enumerable.Range(0, at.Length).Where(c => !sea[c]), c => Assert.Equal(b[c], a[c]));
        }
        Assert.Equal(Gaia.Hero.Finder.FindHero(off, Cfg()).Score, Gaia.Hero.Finder.FindHero(p, Cfg()).Score);
    }

    [Fact]
    public void RisePerRockMatchesTheWorkedNumberAndOffIsNull()
    {
        Assert.Equal(0.614, RiverShelf.RisePerRock(2_800.0, 2_300.0, 1_030.0, 3_300.0), 3);
        (CellGraph g, double[] z, bool[] sea, long[] rcv, double[] flux, _) = OneRiver(1.0e9);
        Assert.Null(RiverShelf.Fill(g, z, sea, rcv, flux, Cfg(("river_shelf.enabled", false))));
        ArgumentException e = Assert.Throws<ArgumentException>(() => RiverShelf.Fill(g, z, sea, rcv, flux, Cfg(("river_shelf.trapped_fraction", 1.5))));
        Assert.Contains("1.5", e.Message, StringComparison.Ordinal);
    }
}
