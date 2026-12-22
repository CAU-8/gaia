using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.Planet;
using Xunit;

namespace Gaia.Tests.Planet;

/// <summary>대륙에서 떨어져 나간 조각이 바다 가운데에 온전히 놓이는지 봅니다 (docs/pipeline.md 4.13).</summary>
public sealed class FragmentsTests
{
    private static Config Cfg(params (string Key, object? Value)[] more) =>
        Config.LoadConfig("earth", "tiny").WithOverrides(more.Select(m => new KeyValuePair<string, object?>(m.Key, m.Value)));

    // 북반구가 대륙이고 판이 하나인 행성. 칸 한 변은 약 104 km 입니다.
    private static (CellGraph Graph, bool[] Continental, FieldSet Plates) Halves(double distConvergentM = double.PositiveInfinity)
    {
        CellGraph g = Graph.SphereGraph(96, 6_371_000.0);
        double[] unit = g.Unit();
        bool[] cont = Enumerable.Range(0, g.NCells).Select(c => unit[(c * 3) + 2] > 0.0).ToArray();
        return (g, cont, new FieldSet { ["plate_id"] = new int[g.NCells], ["dist_convergent_m"] = Enumerable.Repeat(distConvergentM, g.NCells).ToArray() });
    }

    [Fact]
    public void PiecesAreSurroundedBySeaAndKeepTheCrustArea()
    {
        (CellGraph g, bool[] cont, FieldSet plates) = Halves();
        Fragments.Result r = Fragments.Place(g, cont, plates, Cfg(("fragments.area_median_m2", 4.0e11), ("fragments.count", 12L)))!;
        Assert.InRange(r.Pieces.Count, 6, 12);
        double before = Enumerable.Range(0, g.NCells).Where(c => cont[c]).Sum(c => g.Area[c]);
        double after = Enumerable.Range(0, g.NCells).Where(c => r.Continental[c]).Sum(c => g.Area[c]);
        double moved = r.Pieces.Sum(p => p.AreaM2);
        Assert.InRange(after - before, -0.1 * moved, 0.1 * moved); // 떼어 낸 만큼 놓입니다.
        for (int c = 0; c < g.NCells; c++)
        {
            bool piece = !double.IsNaN(r.ThicknessM[c]);
            if (!piece)
            {
                continue;
            }
            Assert.True(r.Continental[c] && !cont[c]);
            for (int s = 0; s < CellGraph.NSlots; s++)
            {
                int v = g.Nbr[(c * CellGraph.NSlots) + s];
                Assert.True(v < 0 || !double.IsNaN(r.ThicknessM[v]) || !r.Continental[v], "조각이 대륙에 붙었습니다");
            }
        }
    }

    [Fact]
    public void TheSameSeedGivesTheSamePiecesAndAnotherSeedDoesNot()
    {
        (CellGraph g, bool[] cont, FieldSet plates) = Halves();
        double[] a = Fragments.Place(g, cont, plates, Cfg())!.ThicknessM;
        Assert.Equal(a, Fragments.Place(g, cont, plates, Cfg())!.ThicknessM);
        Assert.NotEqual(a, Fragments.Place(g, cont, plates, Cfg(("planet.seed", 7L)))!.ThicknessM);
    }

    [Fact]
    public void NoPiecesNearCollidingPlatesOrWhenOff()
    {
        (CellGraph g, bool[] cont, FieldSet plates) = Halves(distConvergentM: 100_000.0);
        Assert.Null(Fragments.Place(g, cont, plates, Cfg()));
        (g, cont, plates) = Halves();
        Assert.Null(Fragments.Place(g, cont, plates, Cfg(("fragments.enabled", false))));
        ArgumentException e = Assert.Throws<ArgumentException>(() => Fragments.Place(g, cont, plates, Cfg(("fragments.thickness_m", -3.0))));
        Assert.Contains("fragments.thickness_m", e.Message, StringComparison.Ordinal);
        Assert.Contains("-3", e.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(36_000.0, true)]
    [InlineData(20_000.0, false)]
    public void ThickPiecesStandAboveWaterAndThinOnesDrown(double thicknessM, bool above)
    {
        Config cfg = Cfg(("fragments.thickness_m", thicknessM), ("fragments.thickness_spread_m", 0.0), ("fragments.area_median_m2", 1.0e12), ("fragments.area_spread", 0.0));
        CellGraph g = Graph.SphereGraph(64, cfg.F("planet.radius_m"));
        (FieldSet f, OrderedDictionary<string, object?> info) = Materials.BuildMaterials(g, cfg);
        bool[] piece = f.Get<bool>("continental_fragment");
        bool[] sea = f.Get<bool>("is_ocean");
        Assert.NotEmpty((List<object?>)info["fragments"]!);
        int dry = Enumerable.Range(0, g.NCells).Count(c => piece[c] && !sea[c]);
        Assert.Equal(above, dry > 0);
    }
}
