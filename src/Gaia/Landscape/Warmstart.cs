using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Gaia.Core;
using Gaia.Geology;
using Gaia.Numerics;

namespace Gaia.Landscape;

/// <summary>
/// 거친 격자 먼저 풀기 (평면 히어로용 시작 지형, src/gaia/landscape/warmstart.py).
/// </summary>
public static class Warmstart
{
    public const int MinCoarseCells = 64;
    public const int MinWarmStartCells = 16;

    // 물길 선을 따라가며 점을 찍는 간격 (고운 칸 크기 대비). 선이 지나는 칸을 건너뛰지 않을 만큼 촘촘해야 합니다.
    private const double CarveStep = 0.25;

    // 상류 넓이가 거친 칸 이만큼 이상인 물길만 새깁니다. 산비탈의 작은 물길까지 새겨도 강의 쏠림은 더 줄지 않고, 솔버의 반복이 늘어
    // laptop 시드 7 은 800번 안에 멈추지 못했습니다 (2026-12-23).
    internal const double CarveMinCells = 16.0;

    // 옮긴 대표점의 좌표를 되돌리는 되풀이 횟수 (SampleNodes).
    private const int UnjitterSteps = 12;

    private static (int[] Blk, int Nyc, int Nxc) BlockIndex(CellGraph graph, int factor)
    {
        int ny = (int)graph.Shape[0];
        int nx = (int)graph.Shape[1];
        int nyc = Math.Max(ny / factor, 1);
        int nxc = Math.Max(nx / factor, 1);
        int[] blk = new int[graph.NCells];
        for (int c = 0; c < blk.Length; c++)
        {
            int j = Math.Min(c / nx / factor, nyc - 1);
            int i = Math.Min(c % nx / factor, nxc - 1);
            blk[c] = (j * nxc) + i;
        }
        return (blk, nyc, nxc);
    }

    /// <summary>
    /// 거친 평면 격자의 값 z 를 고운 점 pos (M, 3) 에서 읽습니다. z 는 칸 중심이 아니라 노드 흔들기로 옮긴 대표점의 값이라,
    /// 점의 좌표를 칸 중심 격자의 좌표로 되돌린 뒤 쌍선형 보간합니다. 가장자리 반 칸은 선형 외삽합니다.
    /// </summary>
    /// <remarks>
    /// 왜 되돌리나: 대표점의 값을 칸 중심의 값으로 읽으면 골짜기가 칸 중심을 잇는 곧은 선이 되고, 고운 격자의 강이
    /// 가로·세로·대각선으로 줄을 섭니다 (격자 정렬 지수, docs/pipeline.md 7.1).
    /// 칸 좌표 p 의 실제 위치는 p + o(p) 입니다. o 는 둘레 대표점 네 개가 칸 중심에서 옮겨진 거리를 쌍선형으로 섞은 값입니다.
    /// 실제 위치 x 를 아는 점의 p 는 p ← (p + x − o(p)) / 2 를 되풀이해 구합니다. 흔들기가 없으면 p = x 입니다.
    /// </remarks>
    internal static double[] SampleNodes(CellGraph coarse, double[] z, double[] pos)
    {
        int ny = (int)coarse.Shape[0];
        int nx = (int)coarse.Shape[1];
        double dx = coarse.Spacing;
        (double ox, double oy) = coarse.Origin;
        double[] xs = new double[nx];
        for (int i = 0; i < nx; i++)
        {
            xs[i] = ox + ((i + 0.5) * dx);
        }
        // 남 → 북 오름차순
        double[] ys = new double[ny];
        double[] img = new double[z.Length];
        for (int j = 0; j < ny; j++)
        {
            ys[j] = oy - ((ny - 1 - j + 0.5) * dx);
            Array.Copy(z, (ny - 1 - j) * nx, img, j * nx, nx);
        }
        double[] qx = new double[pos.Length / 3];
        double[] qy = new double[qx.Length];
        Parallelism.For(0, qx.Length, c =>
        {
            double x = pos[c * 3];
            double y = pos[(c * 3) + 1];
            double px = x;
            double py = y;
            for (int k = 0; k < UnjitterSteps; k++)
            {
                double fi = Math.Clamp(((px - ox) / dx) - 0.5, 0.0, nx - 1.000001);
                double fj = Math.Clamp(((oy - py) / dx) - 0.5, 0.0, ny - 1.000001);
                int i0 = (int)fi;
                int j0 = (int)fj;
                double a = fi - i0;
                double b = fj - j0;
                double shiftX = 0.0;
                double shiftY = 0.0;
                for (int s = 0; s < 4; s++)
                {
                    int i = i0 + (s & 1);
                    int j = j0 + (s >> 1);
                    int node = (j * nx) + i;
                    double w = ((s & 1) == 1 ? a : 1 - a) * ((s >> 1) == 1 ? b : 1 - b);
                    shiftX += w * (coarse.Pos[node * 3] - (ox + ((i + 0.5) * dx)));
                    shiftY += w * (coarse.Pos[(node * 3) + 1] - (oy - ((j + 0.5) * dx)));
                }
                px = (0.5 * px) + (0.5 * (x - shiftX));
                py = (0.5 * py) + (0.5 * (y - shiftY));
            }
            qx[c] = px;
            qy[c] = py;
        });
        return Interp.RegularGridLinear2D(ys, xs, img, qy, qx);
    }

    /// <summary>
    /// 거친 격자의 물길을 고운 격자의 높이 fine [m] (N,) 에 새깁니다. 거친 칸의 대표점과 물을 받는 칸(receiver)의 대표점을 직선으로
    /// 잇고(상류 넓이 area [m²] 가 거친 칸 CarveMinCells 개 이상인 칸만), 선이 지나는 고운 칸이 선보다 높으면
    /// 선의 높이로 낮춥니다. 선의 높이는 두 대표점의 높이를 거리로 섞은 값입니다.
    /// </summary>
    /// <remarks>
    /// 왜 새기나: 높이만 쌍선형 보간하면 대각선으로 흐르던 골짜기의 가운데가 양옆 높은 대표점과 섞여 턱이 되고, 물길이 끊겨 웅덩이가 생깁니다.
    /// 웅덩이를 메운 평평한 바닥에서는 물이 가로·세로·대각선으로 곧게 흐르고, 그 강이 다 푼 지형에도 남습니다 (docs/pipeline.md 7.1).
    /// </remarks>
    internal static void CarveChannels(CellGraph graph, CellGraph coarse, long[] receiver, double[] area, double[] z, double[] fine)
    {
        int ny = (int)graph.Shape[0];
        int nx = (int)graph.Shape[1];
        double dx = graph.Spacing;
        (double ox, double oy) = graph.Origin;
        // 낮은 쪽만 남기므로 칸의 순서와 상관없이 같은 값이 나옵니다.
        for (int c = 0; c < coarse.NCells; c++)
        {
            int r = (int)receiver[c];
            if (r == c || area[c] < CarveMinCells * coarse.Area[c])
            {
                continue;
            }
            double x0 = coarse.Pos[c * 3];
            double y0 = coarse.Pos[(c * 3) + 1];
            double ex = coarse.Pos[r * 3] - x0;
            double ey = coarse.Pos[(r * 3) + 1] - y0;
            int steps = Math.Max((int)Math.Ceiling(Math.Sqrt((ex * ex) + (ey * ey)) / (CarveStep * dx)), 1);
            for (int k = 0; k <= steps; k++)
            {
                double t = (double)k / steps;
                int i = (int)Math.Floor((x0 + (t * ex) - ox) / dx);
                int j = (int)Math.Floor((oy - y0 - (t * ey)) / dx);
                if (i >= 0 && i < nx && j >= 0 && j < ny)
                {
                    int f = (j * nx) + i;
                    fine[f] = Math.Min(fine[f], z[c] + (t * (z[r] - z[c])));
                }
            }
        }
    }

    /// <summary>
    /// 평면 그래프의 시작 지형 [m] (N,) 을 거친 격자 풀이로 만듭니다 (coarse_warm_start).
    /// 거친 격자 한 변이 MinWarmStartCells 보다 작으면 (null, {skipped: true, …}).
    /// </summary>
    public static (double[]? ZInit, OrderedDictionary<string, object?> Diag) CoarseWarmStart(
        CellGraph graph, bool[] isOutlet, double[] zOutlet, double[] uplift, double[] runoffEff, LayerColumns? columns,
        Config cfg, double[]? extraInflow = null, int factor = 4, int? maxIter = null, Action<string>? log = null)
    {
        if (graph.Kind != "flat")
        {
            throw new ArgumentException("coarse_warm_start 는 평면 그래프에서만 씁니다");
        }
        int ny = (int)graph.Shape[0];
        int nx = (int)graph.Shape[1];
        if (Math.Min(ny, nx) / factor < MinWarmStartCells)
        {
            return (null, new OrderedDictionary<string, object?>
            {
                ["levels"] = new List<object?>(),
                ["seconds"] = 0.0,
                ["skipped"] = true,
            });
        }
        long t0 = Stopwatch.GetTimestamp();
        int n = graph.NCells;
        double[] zo = zOutlet.Length == 1 ? Enumerable.Repeat(zOutlet[0], n).ToArray() : zOutlet;
        (int[] blk, int nyc, int nxc) = BlockIndex(graph, factor);
        int nc = nyc * nxc;
        double[] counts = new double[nc];
        double[] uC = new double[nc];
        double[] rC = new double[nc];
        for (int c = 0; c < n; c++)
        {
            counts[blk[c]] += 1.0;
        }
        for (int c = 0; c < n; c++)
        {
            uC[blk[c]] += uplift[c];
        }
        for (int c = 0; c < n; c++)
        {
            rC[blk[c]] += runoffEff[c];
        }
        for (int k = 0; k < nc; k++)
        {
            uC[k] /= counts[k];
            rC[k] /= counts[k];
        }
        bool[] outC = new bool[nc];
        double[] zoC = new double[nc];
        Array.Fill(zoC, double.PositiveInfinity);
        for (int c = 0; c < n; c++)
        {
            if (isOutlet[c])
            {
                outC[blk[c]] = true;
                zoC[blk[c]] = Math.Min(zoC[blk[c]], zo[c]);
            }
        }
        for (int k = 0; k < nc; k++)
        {
            if (!outC[k])
            {
                zoC[k] = 0.0;
            }
        }
        double[]? inflowC = null;
        if (extraInflow is not null)
        {
            inflowC = new double[nc];
            for (int c = 0; c < n; c++)
            {
                inflowC[blk[c]] += extraInflow[c];
            }
        }
        double dxc = graph.Spacing * factor;
        CellGraph coarse = Graph.FlatGraph(
            nyc, nxc, dxc, cfg.F("landscape.jitter"), cfg.I("planet.seed") + 7919, graph.Origin);
        LayerColumns? colsC = null;
        if (columns is not null)
        {
            int nl = columns.NLayers;
            int nr = nl + 1;
            double[] b = new double[nc * nl];
            byte[] r = new byte[nc * nr];
            double[] km = new double[nc * nr];
            double[] sc = new double[nc * nr];
            double[] kmAll = columns.KMult;
            double[] scAll = columns.SCrit;
            for (int k = 0; k < nc; k++)
            {
                int jc = k / nxc;
                int ic = k % nxc;
                int jf = Math.Min((jc * factor) + (factor / 2), ny - 1);
                int iff = Math.Min((ic * factor) + (factor / 2), nx - 1);
                int pick = (jf * nx) + iff;
                Array.Copy(columns.Bottom, pick * nl, b, k * nl, nl);
                Array.Copy(columns.Rock, pick * nr, r, k * nr, nr);
                Array.Copy(kmAll, pick * nr, km, k * nr, nr);
                Array.Copy(scAll, pick * nr, sc, k * nr, nr);
            }
            colsC = new LayerColumns(b, r, km, sc, nl);
        }
        var levels = new List<object?>();
        double[]? zInitC = null;
        if (Math.Min(nyc, nxc) / factor >= MinCoarseCells)
        {
            (zInitC, OrderedDictionary<string, object?> sub) = CoarseWarmStart(
                coarse, outC, zoC, uC, rC, colsC, cfg, inflowC, factor, maxIter);
            levels.AddRange((List<object?>)sub["levels"]!);
        }
        SolverResult res = Solver.SolveSteadyState(coarse, outC, zoC, uC, rC, colsC, cfg, zInitC, inflowC, maxIter);
        levels.Add(new OrderedDictionary<string, object?>
        {
            ["shape"] = new List<object?> { (long)nyc, (long)nxc },
            ["spacing_m"] = dxc,
            ["iterations"] = (long)res.Iterations,
            ["converged"] = res.Converged,
            ["n_frozen"] = (long)res.NFrozen,
        });
        double[] zInit = SampleNodes(coarse, res.Z, graph.Pos);
        CarveChannels(graph, coarse, res.Receiver, res.DrainageArea, res.Z, zInit);
        for (int c = 0; c < n; c++)
        {
            if (isOutlet[c])
            {
                zInit[c] = zo[c];
            }
        }
        double seconds = Stopwatch.GetElapsedTime(t0).TotalSeconds;
        var diag = new OrderedDictionary<string, object?> { ["levels"] = levels, ["seconds"] = seconds };
        if (log is not null)
        {
            IEnumerable<string> parts = levels.Cast<OrderedDictionary<string, object?>>()
                .Select(lv => $"{((List<object?>)lv["shape"]!)[0]}² 칸 반복 {lv["iterations"]}번");
            log($"[2단계] 거친 격자 먼저 풀기: {string.Join(", ", parts)}, {seconds:F1} s");
        }
        return (zInit, diag);
    }
}
