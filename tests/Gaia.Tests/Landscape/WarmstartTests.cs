using System;
using System.Linq;
using Gaia.Core;
using Gaia.Landscape;
using Xunit;

namespace Gaia.Tests.Landscape;

/// <summary>거친 격자의 풀이를 고운 격자로 옮길 때, 노드 흔들기로 옮긴 대표점의 자리를 지키는지 봅니다.</summary>
public sealed class WarmstartTests
{
    private const int Side = 40;
    private const double Dx = 100.0;

    /// <summary>
    /// 기울어진 평면은 대표점이 어디로 옮겨졌든 같은 평면으로 되살아나야 합니다. 대표점의 값을 칸 중심의 값으로 읽으면
    /// 이 평면(칸 100 m, 경사 0.5)에서 제곱평균제곱근 9.6 m 만큼 어긋납니다.
    /// </summary>
    [Theory]
    [InlineData(0.0)]
    [InlineData(1.0)]
    public void SampledPlaneKeepsItsSlope(double jitter)
    {
        CellGraph coarse = Graph.FlatGraph(Side, Side, Dx, jitter, 5);
        CellGraph fine = Graph.FlatGraph(Side * 4, Side * 4, Dx / 4.0, jitter, 6);
        double[] z = Warmstart.SampleNodes(coarse, Plane(coarse), fine.Pos);
        double[] expected = Plane(fine);
        // 가장자리 두 칸은 대표점 바깥이라 외삽합니다. 안쪽만 봅니다.
        double[] error = [.. Enumerable.Range(0, fine.NCells)
            .Where(c => Inside(c % (Side * 4)) && Inside(c / (Side * 4)))
            .Select(c => Math.Abs(z[c] - expected[c]))];
        double rms = Math.Sqrt(error.Average(e => e * e));
        Assert.True(rms < 0.5, $"평면에서 벗어난 높이의 제곱평균제곱근이 {rms:F3} m 입니다 (최대 {error.Max():F2} m)");
    }

    private static bool Inside(int i) => i is >= 8 and < (Side * 4) - 8;

    private static double[] Plane(CellGraph g) =>
        [.. Enumerable.Range(0, g.NCells).Select(c => (0.4 * g.Pos[c * 3]) + (0.3 * g.Pos[(c * 3) + 1]))];
}
