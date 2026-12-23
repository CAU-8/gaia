using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.Volume;
using Xunit;

namespace Gaia.Tests.Volume;

/// <summary>
/// 3D 샘플 함수가 대표점(흔들어 둔 격자점)의 값을 칸 중심의 값으로 옮겨 쓰는지 봅니다 (docs/pipeline.md 10장 '입력').
/// tiny 프로필의 행성과 히어로 유역을 만들어 씁니다. 지하수면과 층 바닥은 시드 <see cref="FoldSeed"/>, 강가 샘은 시드 <see cref="KarstSeed"/> 의
/// 히어로 유역을 봅니다 (둘을 만드는 데 모두 약 2초).
/// </summary>
public sealed class HeroVolumeCentersTests
{
    /// <summary>
    /// 강가 샘을 보는 tiny 시드. 강가 샘은 동굴 통로가 강둑으로 열리는 구멍입니다. 동굴은 지하수면 높이에 석회암처럼 물에 녹는
    /// 암석이 있는 히어로 유역에만 생깁니다. 시드 21 의 이 자리에는 아래층 동굴 3,532칸과 강가 샘이
    /// 있습니다 (2026-12-23). 파이썬 시험의 karst_hero(tests/conftest.py 의 KARST_SEED)와 같은 시드입니다.
    /// </summary>
    private const long KarstSeed = 21;

    /// <summary>지층이 습곡(물결처럼 휜 지층)으로 기울고, 가파른 땅에 지하수면이 얕은 칸이 있는 tiny 시드.</summary>
    private const long FoldSeed = 10;

    private static readonly Lazy<(HeroState Hero, Config Cfg)> Tiny = new(() => Generate(Config.LoadConfig("earth", "tiny", [new("planet.seed", FoldSeed), new("hero.site_lat_lon_deg", new List<object?> { -42.84, -124.05 })])));

    private static readonly Lazy<(HeroState Hero, Config Cfg)> Karst =
        new(() => Generate(Config.LoadConfig("earth", "tiny", [new("planet.seed", KarstSeed), new("hero.site_lat_lon_deg", new List<object?> { 3.77, 176.68 })])));

    private static (HeroState Hero, Config Cfg) Generate(Config cfg)
    {
        PlanetState planet = Pipeline.GeneratePlanet(cfg, null);
        return (Pipeline.GenerateHero(cfg, planet, null), cfg);
    }

    private static HeroVolume Volume() => new(Tiny.Value.Hero, Tiny.Value.Cfg);

    private static bool[] WaterCells(HeroState hero)
    {
        bool[] B(string name) => (bool[])FieldSet.CastTo(hero.Fields[name], typeof(bool));
        bool[] river = B("is_river");
        bool[] lake = B("is_lake");
        bool[] ocean = hero.Fields.Contains("is_ocean") ? B("is_ocean") : new bool[river.Length];
        bool[] water = new bool[river.Length];
        for (int c = 0; c < water.Length; c++)
        {
            water[c] = river[c] || lake[c] || ocean[c];
        }
        return water;
    }

    [Fact]
    public void WaterTablesStayBelowTheCenteredSurface()
    {
        HeroState hero = Tiny.Value.Hero;
        HeroVolume vol = Volume();
        bool[] water = WaterCells(hero);
        double[] node = hero.Fields.GetFloat64("water_table_m");
        int nodeAbove = 0;
        for (int c = 0; c < water.Length; c++)
        {
            if (water[c])
            {
                continue;
            }
            // 대표점의 지하수면을 칸 중심 값처럼 쓰면 이 칸들에서 지표 위로 나옵니다 (가파른 땅에서 칸 하나의 높이 차만큼).
            nodeAbove += node[c] > vol.Z[c] + 0.01 ? 1 : 0;
            Assert.True(vol.ZGwMap[c] <= vol.Z[c], $"칸 {c}: 지하수면 {vol.ZGwMap[c]} > 지표 {vol.Z[c]}");
            Assert.True(vol.ZGwLowerMap[c] <= vol.ZGwMap[c], $"칸 {c}: 아래 {vol.ZGwLowerMap[c]} > 맨 위 {vol.ZGwMap[c]}");
        }
        Assert.True(nodeAbove > 0, "이 히어로에는 대표점의 지하수면이 칸 중심 지표 위에 있는 칸이 없어 시험이 아무것도 확인하지 않습니다");
    }

    /// <summary>회랑 둘레의 땅(Surroundings)은 물이 있는 칸에서만 바닥을 낮추고, 수면은 늘 바닥보다 높습니다.</summary>
    [Fact]
    public void SurroundingsLowerOnlyTheCellsUnderWater()
    {
        HeroVolume vol = new(Karst.Value.Hero, Karst.Value.Cfg);
        (double[] ground, double[] water) = vol.Surroundings();
        for (int c = 0; c < ground.Length; c++)
        {
            if (double.IsFinite(water[c]))
            {
                Assert.True(water[c] > ground[c] && ground[c] <= vol.Z[c], $"칸 {c}: 수면 {water[c]}, 바닥 {ground[c]}, 지표 {vol.Z[c]}");
            }
            else
            {
                Assert.Equal(vol.Z[c], ground[c]);
            }
        }
    }

    [Fact]
    public void BankSpringHolesEndInTheRiverWater()
    {
        var vol = new HeroVolume(Karst.Value.Hero, Karst.Value.Cfg);
        int nBank = vol.NBankSprings;
        Assert.True(nBank > 0, $"tiny 시드 {KarstSeed} 히어로 유역에 강가 샘이 없어 시험이 아무것도 확인하지 않습니다. 강가 샘이 있는 시드로 KarstSeed 를 바꾸세요");
        int first = vol.EntranceCapsules.Length - nBank;
        double[] x = new double[nBank];
        double[] y = new double[nBank];
        for (int q = 0; q < nBank; q++)
        {
            int e = vol.EntranceCapsules[first + q];
            x[q] = vol.CapB[e * 3];
            y[q] = vol.CapB[(e * 3) + 1];
        }
        double[] ground = vol.SurfaceHeight(x, y);
        double[] level = vol.WaterSurface(x, y);
        for (int q = 0; q < nBank; q++)
        {
            Assert.True(
                double.IsFinite(level[q]) && level[q] > ground[q],
                $"강가 샘 {q}: 굴 끝 ({x[q]:F1}, {y[q]:F1}) 이 물 밖입니다 (수면 {level[q]}, 지표 {ground[q]})");
        }
    }

    /// <summary>
    /// 걸어 들어갈 수 있는 입구만 WalkInCapsules 에 남는지 봅니다. 남은 굴은 지표가 축 높이에 닿는 곳에 빈 곳이 있어야 합니다.
    /// 빠진 굴은 지표가 끝까지 축보다 낮거나(땅 위에 뜬 굴), 흙과 충적층이 굴을 덮어 그 자리가 막혀 있어야 합니다.
    /// </summary>
    [Fact]
    public void WalkInEntrancesHaveAnOpenHoleWhereTheGroundMeetsTheAxis()
    {
        var vol = new HeroVolume(Karst.Value.Hero, Karst.Value.Cfg);
        var walkIn = new HashSet<int>(vol.WalkInCapsules);
        int[] mouths = [.. vol.EntranceCapsules, .. vol.LavaMouthCapsules];
        Assert.True(walkIn.IsSubsetOf(mouths));
        Assert.NotEmpty(walkIn);
        Assert.True(walkIn.Count < mouths.Length, "막힌 입구 굴이 하나도 없어 테스트가 아무것도 확인하지 않습니다. KarstSeed 를 바꾸세요");
        const int Steps = 400;
        foreach (int e in mouths)
        {
            double At(int k, int i) => vol.CapB[(e * 3) + k] + ((vol.CapA[(e * 3) + k] - vol.CapB[(e * 3) + k]) * i / Steps);
            double[] ground = vol.SurfaceHeight(
                [.. Enumerable.Range(0, Steps + 1).Select(i => At(0, i))], [.. Enumerable.Range(0, Steps + 1).Select(i => At(1, i))]);
            int hit = Array.FindIndex(ground, g => g >= vol.CapA[(e * 3) + 2]);
            if (walkIn.Contains(e))
            {
                Assert.True(hit >= 0, $"굴 {e}: 지표가 축 높이에 닿지 않는데 걸어 들어갈 수 있다고 적었습니다");
                double inside = double.Hypot(At(0, Steps) - At(0, hit), At(1, Steps) - At(1, hit));
                Assert.True(inside >= 1.0, $"굴 {e}: 지표가 굴의 안쪽 끝에서야 닿아 들어갈 깊이가 {inside:F2} m 뿐입니다");
                double d = vol.Evaluate([At(0, hit), At(1, hit), At(2, hit)]).DCave[0];
                Assert.True(
                    ground[hit] < At(2, hit) + vol.CapR[e], $"굴 {e}: 바깥 끝까지 땅속이라 구멍이 없습니다 (지표 {ground[hit]:F1} m, 굴 {At(2, hit):F1} m)");
                Assert.True(d < 0.5, $"굴 {e}: 입구 구멍 자리가 막혀 있습니다 (동굴까지 {d:F2} m)");
            }
        }
        int cells = vol.WalkInCells.Count(open => open);
        Assert.InRange(cells, 1, walkIn.Count);
    }

    /// <summary>회랑 점수의 입구 수는 받은 입구 칸만 셉니다. 걸어 들어갈 입구가 없다고 주면 입구 몫이 0 이라 동굴 항이 절반을 넘지 못합니다.</summary>
    [Fact]
    public void CorridorScoreCountsOnlyTheEntrancesItIsGiven()
    {
        (HeroState hero, Config cfg) = Karst.Value;
        var vol = new HeroVolume(hero, cfg);
        Gaia.Bake.Corridor.Choice open = Gaia.Bake.Corridor.ChooseCorridor(hero, cfg, vol.PassageM, vol.WalkInCells);
        Gaia.Bake.Corridor.Choice none = Gaia.Bake.Corridor.ChooseCorridor(hero, cfg, vol.PassageM, new bool[vol.WalkInCells.Length]);
        Assert.True(open.NEntranceCells > 0, "걸어 들어갈 수 있는 입구가 있는데 회랑이 하나도 담지 않았습니다");
        Assert.Equal(0, none.NEntranceCells);
        Assert.InRange(none.Caves, 0.0, 0.5);
    }

    [Fact]
    public void StrataBoundariesLoseTheCellSizeSawtooth()
    {
        HeroVolume vol = Volume();
        int nx = vol.Nx;
        int ny = vol.Ny;
        int nL = vol.NLayers;
        bool SameColumn(int a, int b)
        {
            for (int i = 0; i <= nL; i++)
            {
                if (vol.StrataRock[(a * (nL + 1)) + i] != vol.StrataRock[(b * (nL + 1)) + i])
                {
                    return false;
                }
            }
            return true;
        }
        // 칸 값 − 둘레 여덟 칸 평균의 RMS (가장 아래 층의 바닥, 3 × 3 이 모두 같은 지층 순서인 칸). 기운 평면이면 0 입니다.
        double Rms(double[] bottom)
        {
            double s2 = 0.0;
            int count = 0;
            for (int j = 1; j < ny - 1; j++)
            {
                for (int i = 1; i < nx - 1; i++)
                {
                    int c = (j * nx) + i;
                    double mean = 0.0;
                    bool ok = true;
                    for (int dj = -1; dj <= 1 && ok; dj++)
                    {
                        for (int di = -1; di <= 1 && ok; di++)
                        {
                            int k = ((j + dj) * nx) + i + di;
                            ok = SameColumn(c, k);
                            mean += k == c ? 0.0 : bottom[(k * nL) + nL - 1];
                        }
                    }
                    if (ok)
                    {
                        double r = bottom[(c * nL) + nL - 1] - (mean / 8.0);
                        s2 += r * r;
                        count++;
                    }
                }
            }
            Assert.True(count > 100, $"같은 지층 순서인 칸이 {count}개뿐입니다");
            return Math.Sqrt(s2 / count);
        }
        double before = Rms(vol.StrataBottom);
        double after = Rms(vol.StrataBottomCenter);
        Assert.True(before > 0.5, $"대표점의 층 바닥에 톱니가 없어({before:F2} m) 시험이 아무것도 확인하지 않습니다");
        Assert.True(after < 0.3 * before, $"칸 크기 톱니의 RMS 가 {before:F2} m → {after:F2} m 로, 충분히 줄지 않았습니다");
    }
}
