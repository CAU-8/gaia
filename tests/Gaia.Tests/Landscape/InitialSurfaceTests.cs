using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.Landscape;
using Xunit;

namespace Gaia.Tests.Landscape;

/// <summary>평면 격자의 시작 지형이 네 변을 능선으로 두어, 큰 물길이 변에 붙어 흐르지 않는지 확인합니다.</summary>
public sealed class InitialSurfaceTests
{
    private const int Side = 80;
    private const double Dx = 400.0;

    /// <summary>
    /// 남쪽 변 가운데에 출구를 둔 유역 여섯 개를 풀고, 상류 칸이 60개 이상인 물길이 변에 붙은 길이를 안쪽 줄과 비교합니다.
    /// 변을 높이지 않으면 변에 붙은 물길이 안쪽 줄의 절반쯤 됩니다(159칸 가운데 71칸).
    /// </summary>
    [Fact]
    public void LargeChannelsStayAwayFromTheEdges()
    {
        int edge = 0;
        double inside = 0.0;
        for (int seed = 0; seed < 6; seed++)
        {
            Config cfg = Config.LoadConfig("earth", "tiny").WithOverrides([new KeyValuePair<string, object?>("planet.seed", (long)seed)]);
            CellGraph graph = Graph.FlatGraph(Side, Side, Dx, 1.0, seed);
            bool[] outlet = Outlet();
            SolverResult result = Solver.SolveSteadyState(graph, outlet, [0.0], [0.0005], [0.5], null, cfg, maxIter: 400);
            bool[] large = [.. result.DrainageArea.Select((a, c) => a >= 60.0 * Dx * Dx && !outlet[c])];
            edge += OnLine(large, 0) + OnLine(large, Side - 1);
            inside += Enumerable.Range(1, 7).Average(k => OnLine(large, k * 10));
        }
        // edge 는 네 변, inside 는 가로줄과 세로줄 하나씩의 평균이라 두 배가 네 변과 같은 길이입니다.
        Assert.True(inside > 0.0);
        Assert.True(edge < 0.1 * 2.0 * inside, $"변에 붙은 큰 물길 {edge}칸, 같은 길이의 안쪽 줄 평균 {2.0 * inside:F1}칸");
    }

    /// <summary>높인 땅은 변 가까이에만 있고 출구의 높이는 그대로입니다.</summary>
    [Fact]
    public void OnlyTheEdgesAreRaised()
    {
        Config cfg = Config.LoadConfig("earth", "tiny");
        CellGraph graph = Graph.FlatGraph(Side, Side, Dx, 0.0, 1);
        bool[] outlet = Outlet();
        double[] z = Solver.InitialSurface(graph, outlet, [7.0], cfg);
        Assert.All(Enumerable.Range(0, z.Length).Where(c => outlet[c]), c => Assert.Equal(7.0, z[c]));
        double north = Enumerable.Range(0, Side).Average(i => z[i] - (Solver.InitSlope * OutletDistance(i, 0)));
        double middle = Enumerable.Range(0, Side).Average(i => z[(Side / 2 * Side) + i] - (Solver.InitSlope * OutletDistance(i, Side / 2)));
        Assert.InRange(north - middle, 0.7 * Solver.InitEdgeRiseM, 1.1 * Solver.InitEdgeRiseM);
    }

    private static bool[] Outlet()
    {
        bool[] outlet = new bool[Side * Side];
        outlet[((Side - 1) * Side) + (Side / 2)] = true;
        return outlet;
    }

    private static double OutletDistance(int i, int j) => Dx * Math.Sqrt(Math.Pow(i - (Side / 2), 2) + Math.Pow(Side - 1 - j, 2));

    // 가로줄 k 와 세로줄 k 에 놓인 큰 물길의 칸 수.
    private static int OnLine(bool[] large, int k) =>
        Enumerable.Range(0, Side).Count(i => large[(k * Side) + i]) + Enumerable.Range(0, Side).Count(j => large[(j * Side) + k]);
}
