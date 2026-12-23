using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.Planet;
using Xunit;

namespace Gaia.Tests.Planet;

/// <summary>판이 멀어지는 곳에서 대륙이 갈라지는지 봅니다 (docs/pipeline.md 4.2).</summary>
public sealed class BreakupTests
{
    private static Config Cfg(double myr, long seed) => Config.LoadConfig("earth", "tiny").WithOverrides(
        [new("plates.breakup_myr", myr), new("planet.seed", seed), new("fragments.enabled", false)]);

    private static (CellGraph Graph, FieldSet Fields) Build(double myr, long seed)
    {
        Config cfg = Cfg(myr, seed);
        CellGraph g = Graph.SphereGraph(48, cfg.F("planet.radius_m"));
        return (g, Materials.BuildMaterials(g, cfg).Fields);
    }

    // 가장 큰 대륙 덩어리가 대륙 전체에서 차지하는 몫
    private static double LargestShare(CellGraph g, byte[] crust)
    {
        bool[] seen = new bool[crust.Length];
        double best = 0.0;
        double all = 0.0;
        for (int start = 0; start < crust.Length; start++)
        {
            if (crust[start] != 1 || seen[start])
            {
                continue;
            }
            var mass = new List<int> { start };
            seen[start] = true;
            double area = 0.0;
            for (int k = 0; k < mass.Count; k++)
            {
                area += g.Area[mass[k]];
                for (int s = 0; s < CellGraph.NSlots; s++)
                {
                    int v = g.Nbr[(mass[k] * CellGraph.NSlots) + s];
                    if (v >= 0 && crust[v] == 1 && !seen[v])
                    {
                        seen[v] = true;
                        mass.Add(v);
                    }
                }
            }
            best = Math.Max(best, area);
            all += area;
        }
        return best / all;
    }

    [Fact]
    public void ZeroKeepsTheContinentsWhereTheNoisePutsThem()
    {
        (CellGraph g, FieldSet f) = Build(0.0, 3);
        Assert.Equal(Crust.ContinentMask(g, Cfg(0.0, 3)), f.Get<byte>("crust_type").Select(v => v == 1));
    }

    [Fact]
    public void ContinentsSplitAndKeepTheirArea()
    {
        double before = 0.0;
        double after = 0.0;
        long[] seeds = [1, 3, 6, 15];
        foreach (long seed in seeds)
        {
            (CellGraph g, FieldSet whole) = Build(0.0, seed);
            (_, FieldSet split) = Build(60.0, seed);
            before += LargestShare(g, whole.Get<byte>("crust_type")) / seeds.Length;
            after += LargestShare(g, split.Get<byte>("crust_type")) / seeds.Length;
            byte[] crust = split.Get<byte>("crust_type");
            double share = Enumerable.Range(0, crust.Length).Where(c => crust[c] == 1).Sum(c => g.Area[c]) / g.Area.Sum();
            Assert.InRange(share, 0.395, 0.405);
        }
        Assert.True(after < before - 0.1, $"가장 큰 대륙의 몫: 가르기 전 {before:F2}, 뒤 {after:F2}");
    }

    [Fact]
    public void NewOceanOpensEvenlyOnBothSidesOfTheRidge()
    {
        Config cfg = Cfg(60.0, 3);
        CellGraph g = Graph.SphereGraph(48, cfg.F("planet.radius_m"));
        bool[] whole = Crust.ContinentMask(g, cfg);
        FieldSet plates = Plates.GeneratePlates(g, whole, cfg).Fields;
        double[] penalty = Breakup.ScorePenalty(g, plates, whole, cfg)!;
        byte[] type = plates.Get<byte>("boundary_type");
        double[] dist = plates.GetFloat64("dist_divergent_m");
        double[] rate = plates.GetFloat64("spreading_m_per_yr");
        int nOpen = 0;
        for (int c = 0; c < penalty.Length; c++)
        {
            Assert.True(penalty[c] >= 0.0);
            if (penalty[c] > 0.0)
            {
                nOpen++;
                // 가장 오래 갈라진 짝도 기간의 2배, 테두리의 들쭉날쭉은 그 몇 할입니다. 그보다 오래된 바닥은 열린 바다가 아닙니다.
                Assert.True(dist[c] / rate[c] < 2.0 * 60.0e6 * (1.0 + (2.0 * Breakup.EdgeRoughness)));
            }
        }
        Assert.True(nOpen > 0);
        Assert.Contains(Enumerable.Range(0, penalty.Length), c => type[c] == Plates.Divergent && penalty[c] > 0.0);
    }

    /// <summary>대륙을 가른 뒤에도 바다가 아직 열리지 않은 경계(동아프리카 열곡 같은 곳)가 대륙 안에 남습니다.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(1030)]
    public void OneRiftInsideAContinentStaysClosed(long seed)
    {
        (CellGraph g, FieldSet f) = Build(60.0, seed);
        byte[] type = f.Get<byte>("boundary_type");
        byte[] crust = f.Get<byte>("crust_type");
        int[] plate = f.Get<int>("plate_id");
        int[] across = Plates.AcrossPlate(g.Nbr, plate);
        var rift = Enumerable.Range(0, type.Length).Where(c => type[c] == Plates.Divergent && crust[c] == 1).ToList();
        Assert.True(rift.Count >= 10, $"시드 {seed}: 대륙 안에서 갈라지는 칸이 {rift.Count}개뿐입니다");
        // 거의 모두 판 경계 하나에 있습니다.
        int most = rift.GroupBy(c => (Math.Min(plate[c], across[c]), Math.Max(plate[c], across[c]))).Max(k => k.Count());
        Assert.True(most > 0.5 * rift.Count, $"시드 {seed}: 갈라지는 칸 {rift.Count}개 가운데 가장 긴 경계에 {most}개");
    }

    [Fact]
    public void NegativeAgeIsRefused()
    {
        Config cfg = Cfg(-5.0, 0);
        CellGraph g = Graph.SphereGraph(16, cfg.F("planet.radius_m"));
        Assert.Contains("breakup_myr(-5", Assert.Throws<ArgumentException>(() => Materials.BuildMaterials(g, cfg)).Message);
    }
}
