using System;
using System.Linq;
using Gaia.Core;
using Gaia.Subsurface;
using Xunit;

namespace Gaia.Tests.Subsurface;

/// <summary>바위 금의 방향이 동굴 길을 고르는 값에 맞게 들어가는지, 동굴 층의 간격이 맞는지 봅니다.</summary>
public sealed class JointSystemTests
{
    private static JointSystem Build(CellGraph g, double azimuth, double density, double[]? gx = null, double[]? gy = null) =>
        JointSystem.Build(g, Enumerable.Repeat(azimuth, g.NCells).ToArray(), gx, gy, new JointParams(0.5, 0.25, density, 50.0, 800.0, 15.0), 3);

    // 방위각 90° (동쪽) 이면 첫째 금은 동서, 둘째 금은 남북입니다. 두 방향은 싸고, 그 사이 45° 는 배율이 1 입니다.
    [Fact]
    public void StepsAlongEitherJointAreCheaperThanDiagonals()
    {
        CellGraph g = Graph.FlatGraph(9, 9, 25.0);
        JointSystem j = Build(g, 90.0, 0.0);
        const int C = 40;
        Assert.Equal(0, j.NCorridors);
        Assert.Equal(1.0, j.AxisX[C], 12);
        Assert.Equal(0.5, j.StepFactor(C, C + 1), 9);
        Assert.Equal(0.5, j.StepFactor(C, C + 9), 9);
        Assert.Equal(1.0, j.StepFactor(C, C + 10), 9);
        Assert.Equal(j.StepFactor(C, C + 10), j.StepFactor(C + 10, C), 12);
    }

    // 지층이 3° 넘게 접힌 자리에서는 판의 방향 대신 지층이 기운 방향을 씁니다.
    [Fact]
    public void FoldedBedsOverrideThePlateDirection()
    {
        CellGraph g = Graph.FlatGraph(9, 9, 25.0);
        double[] gx = new double[g.NCells];
        double[] gy = Enumerable.Repeat(0.3, g.NCells).ToArray();
        Assert.Equal(1.0, Build(g, 90.0, 0.0, gx, gy).AxisY[40], 12);
        double[] gentle = Enumerable.Repeat(0.01, g.NCells).ToArray();
        Assert.Equal(1.0, Build(g, 90.0, 0.0, gx, gentle).AxisX[40], 12);
    }

    [Fact]
    public void CorridorsAreCheapAndFollowTheJoints()
    {
        CellGraph g = Graph.FlatGraph(120, 120, 25.0);
        JointSystem j = Build(g, 90.0, 1.66e-5);
        Assert.True(j.NCorridors > 0);
        int n = 0;
        for (int c = 0; c + 1 < g.NCells; c++)
        {
            if (c % 120 != 119 && j.SameCorridor(c, c + 1))
            {
                n++;
                Assert.Equal(0.25, j.StepFactor(c, c + 1), 12);
                (double x, double y) = j.OntoCorridor(c, g.Pos[c * 3], g.Pos[(c * 3) + 1]);
                Assert.True(double.Hypot(x - g.Pos[c * 3], y - g.Pos[(c * 3) + 1]) <= 25.0 * Math.Sqrt(2.0));
            }
        }
        Assert.True(n > 0);
    }

    [Theory]
    [InlineData(1.0e-4, 30.0)]
    [InlineData(1.0e-5, 16.0)]
    [InlineData(1.0e-3, 300.0)]
    public void LevelGapIsTheIncisionBetweenPauses(double uplift, double expected) =>
        Assert.Equal(expected, Caves.LevelGap(uplift, 3.0e5, 10.0, 3.0), 9);

    [Fact]
    public void SinkingGroundKeepsNoOldLevel() => Assert.True(double.IsNaN(Caves.LevelGap(-1.0e-4, 3.0e5, 10.0, 3.0)));
}
