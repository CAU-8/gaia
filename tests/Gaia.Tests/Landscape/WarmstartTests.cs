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

    /// <summary>
    /// 거친 격자를 대각선으로 가로지르는 골짜기 하나. 높이만 옮기면 골짜기 가운데가 양옆 비탈과 섞여 웅덩이가 되고, 물길을 새기면
    /// 메울 웅덩이가 없이 하구까지 내려가야 합니다.
    /// </summary>
    [Fact]
    public void CarvedDiagonalValleyHasNoPits()
    {
        CellGraph coarse = Graph.FlatGraph(Side, Side, Dx, 1.0, 5);
        CellGraph fine = Graph.FlatGraph(Side * 4, Side * 4, Dx / 4.0, 1.0, 6);
        // 대각선 칸은 남동쪽 이웃으로 1칸에 1 m 씩 내려가고, 나머지 칸은 대각선에서 멀수록 높습니다(한 칸에 50 m).
        double[] z = new double[coarse.NCells];
        long[] receiver = new long[coarse.NCells];
        for (int c = 0; c < z.Length; c++)
        {
            int i = c % Side;
            int j = c / Side;
            z[c] = (50.0 * Math.Abs(i - j)) + (Side - 1 - Math.Min(i, j));
            receiver[c] = i == j ? (i == Side - 1 ? c : c + Side + 1) : i > j ? c + Side : c + 1;
        }
        // 비탈 칸은 작은 물길이라 새기지 않고, 골짜기만 큰 물길로 둡니다.
        double[] area = [.. Enumerable.Range(0, z.Length).Select(c => c % Side == c / Side ? 1.0e6 : Dx * Dx)];
        bool[] outlet = new bool[fine.NCells];
        outlet[Enumerable.Range(0, fine.NCells).OrderBy(c => Hypot(fine, c, coarse, coarse.NCells - 1)).First()] = true;
        double[] plain = Warmstart.SampleNodes(coarse, z, fine.Pos);
        double[] carved = (double[])plain.Clone();
        Warmstart.CarveChannels(fine, coarse, receiver, area, z, carved);

        Assert.True(Deepest(fine, outlet, plain) > 5.0, "높이만 옮겨도 웅덩이가 없어, 이 테스트가 확인하려는 상황이 만들어지지 않았습니다");
        Assert.InRange(Deepest(fine, outlet, carved), 0.0, 1.0);
        Assert.All(Enumerable.Range(0, plain.Length), c => Assert.True(carved[c] <= plain[c]));
    }

    private static double Hypot(CellGraph a, int c, CellGraph b, int d) =>
        Math.Sqrt(Math.Pow(a.Pos[c * 3] - b.Pos[d * 3], 2) + Math.Pow(a.Pos[(c * 3) + 1] - b.Pos[(d * 3) + 1], 2));

    // 대각선 골짜기의 안쪽 칸에서 웅덩이를 메운 두께의 최댓값 [m].
    private static double Deepest(CellGraph g, bool[] outlet, double[] z)
    {
        double[] filled = Gaia.Hydro.Depressions.FillEpsilon(z, g.Nbr, outlet, 1.0e-3);
        return Enumerable.Range(0, z.Length).Where(c => Inside(c % (Side * 4)) && Inside(c / (Side * 4))).Max(c => filled[c] - z[c]);
    }

    private static bool Inside(int i) => i is >= 8 and < (Side * 4) - 8;

    private static double[] Plane(CellGraph g) =>
        [.. Enumerable.Range(0, g.NCells).Select(c => (0.4 * g.Pos[c * 3]) + (0.3 * g.Pos[(c * 3) + 1]))];
}
