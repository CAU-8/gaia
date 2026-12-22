using System;
using System.Collections.Generic;
using Gaia.Core;
using Gaia.Geology;

namespace Gaia.Subsurface;

/// <summary>틈 동굴 설정 [fissures].</summary>
/// <param name="TensionPerKm2">판이 당기는 땅 1 km² 에 있는 틈 수.</param>
/// <param name="SlopePerKm2">가파른 산비탈 1 km² 에 있는 틈 수.</param>
/// <param name="SlopeMin">틈이 벌어지는 산비탈의 가장 완만한 경사 [m/m].</param>
/// <param name="LengthMinM">가장 짧은 틈 [m].</param>
/// <param name="LengthMaxM">가장 긴 틈 [m].</param>
/// <param name="WidthRatio">틈의 폭 ÷ 길이.</param>
/// <param name="TensionWidthMaxM">판이 당겨 벌어진 틈의 가장 넓은 폭 [m].</param>
/// <param name="SlopeWidthMaxM">산비탈이 벌린 틈의 가장 넓은 폭 [m].</param>
/// <param name="DepthMaxM">틈의 가장 깊은 깊이 [m].</param>
public sealed record FissureParams(
    double TensionPerKm2, double SlopePerKm2, double SlopeMin, double LengthMinM, double LengthMaxM, double WidthRatio,
    double TensionWidthMaxM, double SlopeWidthMaxM, double DepthMaxM)
{
    /// <summary>설정 [fissures] 에서 읽습니다. 절이 없거나 enabled = false 면 null (틈 동굴을 두지 않음).</summary>
    public static FissureParams? FromConfig(Config cfg)
    {
        if (!cfg.Contains("fissures") || !cfg.B("fissures.enabled"))
        {
            return null;
        }
        double[] len = cfg.FArray("fissures.length_m");
        if (len.Length != 2)
        {
            throw new ArgumentException($"fissures.length_m 은 [가장 짧은 길이, 가장 긴 길이] 두 값이어야 합니다. 받은 값의 수: {len.Length}");
        }
        var p = new FissureParams(
            cfg.F("fissures.tension_per_km2"), cfg.F("fissures.slope_per_km2"), cfg.F("fissures.slope_min"), len[0], len[1],
            cfg.F("fissures.width_ratio"), cfg.F("fissures.tension_width_max_m"), cfg.F("fissures.slope_width_max_m"),
            cfg.F("fissures.depth_max_m"));
        if (!(p.TensionPerKm2 >= 0.0 && p.SlopePerKm2 >= 0.0 && p.SlopeMin > 0.0 && p.LengthMinM > 0.0 && p.LengthMaxM >= p.LengthMinM
            && p.WidthRatio > 0.0 && p.TensionWidthMaxM >= Fissures.WidthMinM && p.SlopeWidthMaxM >= Fissures.WidthMinM
            && p.DepthMaxM >= Fissures.DepthMinM))
        {
            throw new ArgumentException(
                "틈 동굴 설정은 tension_per_km2 ≥ 0, slope_per_km2 ≥ 0, slope_min > 0, length_m 이 0 초과이고 작은 값부터, width_ratio > 0, "
                + $"폭의 위 한계 ≥ {Fissures.WidthMinM} m, depth_max_m ≥ {Fissures.DepthMinM} m 여야 합니다. 받은 값: "
                + $"{p.TensionPerKm2}, {p.SlopePerKm2}, {p.SlopeMin}, [{p.LengthMinM}, {p.LengthMaxM}], {p.WidthRatio}, "
                + $"{p.TensionWidthMaxM}, {p.SlopeWidthMaxM}, {p.DepthMaxM}");
        }
        return p;
    }
}

/// <summary>틈 동굴 하나.</summary>
/// <param name="ByTension">판이 당겨 벌어졌으면 참, 산비탈이 벌렸으면 거짓.</param>
/// <param name="X">가운데의 동쪽 자리 [m].</param>
/// <param name="Y">가운데의 북쪽 자리 [m].</param>
/// <param name="LengthM">길이 [m].</param>
/// <param name="WidthM">가장 넓은 폭 [m].</param>
/// <param name="DepthM">지표에서 바닥까지 가장 깊은 깊이 [m].</param>
/// <param name="Ux">틈이 뻗은 방향의 동쪽 성분 (길이 1).</param>
/// <param name="Uy">틈이 뻗은 방향의 북쪽 성분.</param>
public sealed record Fissure(
    bool ByTension, double X, double Y, double LengthM, double WidthM, double DepthM, double Ux, double Uy)
{
    /// <summary>틈의 가운데 선(길이 LengthM)이 직사각형을 지나는지 봅니다 (히어로 국소 좌표, m).</summary>
    public bool Touches(double xMin, double xMax, double yMin, double yMax)
    {
        // 선 위의 자리 t [m] 가운데 직사각형 안에 드는 범위를 축마다 좁혀 갑니다.
        double from = -0.5 * LengthM;
        double to = 0.5 * LengthM;
        foreach ((double p, double u, double lo, double hi) in new[] { (X, Ux, xMin, xMax), (Y, Uy, yMin, yMax) })
        {
            if (Math.Abs(u) < 1.0e-12)
            {
                if (p < lo || p > hi)
                {
                    return false;
                }
                continue;
            }
            double a = (lo - p) / u;
            double b = (hi - p) / u;
            from = Math.Max(from, Math.Min(a, b));
            to = Math.Min(to, Math.Max(a, b));
        }
        return from <= to;
    }
}

/// <summary>
/// 틈 동굴: 물이 녹인 것이 아니라 바위가 벌어져서 생긴 좁고 깊은 틈 (docs/pipeline.md 8.7).
/// </summary>
/// <remarks>
/// 두 가지 까닭으로 벌어집니다. 판이 땅을 양쪽에서 당기는 곳(stress_regime 2)에서는 당기는 방향과 직각으로 땅이 갈라집니다.
/// 아이슬란드의 틈은 폭이 15 m 까지 벌어집니다 (Weismüller 외 2019). 가파른 산비탈에서는 판이 내어 둔 금을 따라 바깥쪽 바위가 조금씩
/// 밀려나며 틈이 벌어집니다. 체코 카르파티아의 이런 동굴은 가장 긴 것이 520 m, 가장 깊은 것이 57.5 m 입니다 (Lenart 와 Pánek 2013, 표 3).
/// 그래서 석회암이 아닌 단단한 바위에도 동굴이 생깁니다. 틈의 위쪽은 굴러떨어진 돌과 흙이 막고, 군데군데만 열려 있습니다.
/// </remarks>
public sealed class Fissures
{
    /// <summary>사람이 들어갈 수 있는 가장 좁은 폭 [m]. 동굴 메시의 칸(1 m)보다 좁으면 메시가 토막 납니다.</summary>
    public const double WidthMinM = 2.4;

    /// <summary>이보다 얕은 틈은 동굴로 보지 않습니다 [m].</summary>
    public const double DepthMinM = 8.0;

    /// <summary>산비탈의 등고선과 금의 방향이 이보다 크게 어긋나면 그 금은 벌어지지 않습니다 (cos 35°, 가정).</summary>
    private const double ContourCosMin = 0.819;

    /// <summary>틈 위를 막은 돌과 흙의 두께 [m] (가정).</summary>
    private const double PlugMinM = 4.0;
    private const double PlugMaxM = 8.0;

    /// <summary>틈을 잇는 조각의 길이 [m] 와, 어귀 사이의 평균 거리 [m] (가정).</summary>
    private const double PieceM = 12.0;
    private const double MouthSpacingM = 80.0;
    private const double MouthHalfLengthM = 5.0;

    private const long StreamPlace = 7271;
    private const long StreamPiece = 7272;

    private Fissures(List<Fissure> items, List<CaveForm> forms, List<(double X, double Y)> mouths, List<(double X, double Y, double M)> passages)
    {
        Items = items;
        Forms = forms;
        Mouths = mouths;
        Passages = passages;
    }

    public List<Fissure> Items { get; }

    public List<CaveForm> Forms { get; }

    /// <summary>지표로 열린 자리.</summary>
    public List<(double X, double Y)> Mouths { get; }

    /// <summary>조각마다 가운데 자리와 길이 [m] (회랑을 고를 때 통로 길이로 셈).</summary>
    public List<(double X, double Y, double M)> Passages { get; }

    /// <summary>
    /// 틈 동굴을 놓습니다. z, surfaceRock, regime: 칸마다의 지표 높이 [m], 지표 암석, 판이 주는 힘의 종류 (없으면 판이 당기는 틈을
    /// 두지 않음). ground: 자리마다의 지표 높이 [m]. 칸은 북쪽 줄부터, 줄 안에서는 서쪽부터입니다.
    /// </summary>
    public static Fissures Build(
        int ny, int nx, double dx, double x0, double y0, double[] z, byte[] surfaceRock, double[]? regime, JointSystem joints,
        FissureParams p, long seed, Func<double[], double[], double[]> ground)
    {
        var o = new Fissures([], [], [], []);
        double w = nx * dx;
        double h = ny * dx;
        double km2 = w * h / 1.0e6;
        for (int kind = 0; kind < 2; kind++)
        {
            bool tension = kind == 0;
            int tries = (int)Math.Round((tension ? p.TensionPerKm2 : p.SlopePerKm2) * km2);
            for (int i = 0; i < tries; i++)
            {
                long id = ((long)i * 2) + kind;
                double U(int q) => Hashing.HashUnit(seed, StreamPlace, (id * 8) + q);
                double cx = w * U(0);
                double cy = h * U(1);
                int col = Math.Min((int)(cx / dx), nx - 1);
                int row = Math.Min((int)(cy / dx), ny - 1);
                int c = (row * nx) + col;
                if (!Hard(surfaceRock[c]))
                {
                    continue;
                }
                double ux = joints.AxisX[c];
                double uy = joints.AxisY[c];
                if (tension)
                {
                    // 당기는 땅에서 가장 세게 눌리는 수평 방향은 당기는 방향과 직각이라, 틈은 그 방향으로 뻗습니다.
                    if (regime is null || regime[c] != 2.0)
                    {
                        continue;
                    }
                }
                else
                {
                    (double gx, double gy) = Gradient(z, ny, nx, dx, row, col);
                    double g = Math.Sqrt((gx * gx) + (gy * gy));
                    if (!(g >= p.SlopeMin))
                    {
                        continue;
                    }
                    // 산비탈을 가로지르는 금(등고선과 나란한 금)만 벌어집니다.
                    double kx = -gy / g;
                    double ky = gx / g;
                    double first = Math.Abs((ux * kx) + (uy * ky));
                    double second = Math.Abs((-uy * kx) + (ux * ky));
                    if (second > first)
                    {
                        (ux, uy) = (-uy, ux);
                    }
                    if (Math.Max(first, second) < ContourCosMin)
                    {
                        continue;
                    }
                }
                // 길이는 긴 것일수록 드뭅니다: 길이 L 보다 긴 틈의 수가 1/L 에 비례합니다 (가정).
                double len = 1.0 / ((1.0 / p.LengthMinM) - (U(2) * ((1.0 / p.LengthMinM) - (1.0 / p.LengthMaxM))));
                double width = Math.Min(
                    Math.Max(len * p.WidthRatio * (0.5 + U(3)), WidthMinM), tension ? p.TensionWidthMaxM : p.SlopeWidthMaxM);
                double depth = Math.Min(Math.Max(len * (0.3 + (0.4 * U(4))), DepthMinM + PlugMinM), p.DepthMaxM);
                o.Add(new Fissure(tension, x0 + cx, y0 - cy, len, width, depth, ux, uy), ux, uy, id, seed, ground, (x0, x0 + w, y0 - h, y0));
            }
        }
        return o;
    }

    /// <summary>틈이 벌어진 채 버틸 만큼 단단한 바위인지. 셰일과 흙은 무너져 틈을 메웁니다.</summary>
    public static bool Hard(byte rock) => rock is not (Rocks.Alluvium or Rocks.Shale or Rocks.Soil);

    // 두 칸 떨어진 이웃으로 잰 경사 (칸 하나의 잔굴곡을 줄임).
    private static (double X, double Y) Gradient(double[] z, int ny, int nx, double dx, int row, int col)
    {
        int l = Math.Max(col - 2, 0);
        int r = Math.Min(col + 2, nx - 1);
        int u = Math.Max(row - 2, 0);
        int d = Math.Min(row + 2, ny - 1);
        return ((z[(row * nx) + r] - z[(row * nx) + l]) / ((r - l) * dx), (z[(u * nx) + col] - z[(d * nx) + col]) / ((d - u) * dx));
    }

    private void Add(
        Fissure f, double ux, double uy, long id, long seed, Func<double[], double[], double[]> ground,
        (double XMin, double XMax, double YMin, double YMax) extent)
    {
        int m = Math.Max((int)Math.Round(f.LengthM / PieceM), 2);
        double[] x = new double[m + 1];
        double[] y = new double[m + 1];
        double U(int q) => Hashing.HashUnit(seed, StreamPiece, (id * 4096) + q);
        double off = 0.0;
        for (int i = 0; i <= m; i++)
        {
            // 틈은 자로 그은 듯 곧지 않습니다. 짧은 금들이 조금씩 어긋나며 이어집니다.
            off += f.WidthM * 0.5 * ((2.0 * U(i)) - 1.0);
            double s = f.LengthM * (((double)i / m) - 0.5);
            x[i] = f.X + (s * ux) - (off * uy);
            y[i] = f.Y + (s * uy) + (off * ux);
            if (x[i] < extent.XMin || x[i] > extent.XMax || y[i] < extent.YMin || y[i] > extent.YMax)
            {
                return; // 히어로 유역 밖으로 나가는 틈은 두지 않습니다.
            }
        }
        double[] g = ground(x, y);
        double[] half = new double[m + 1];
        double[] top = new double[m + 1];
        double[] bottom = new double[m + 1];
        for (int i = 0; i <= m; i++)
        {
            // 양 끝으로 갈수록 좁고 얕아집니다.
            double s = (2.0 * i / m) - 1.0;
            double open = Math.Sqrt(Math.Max(1.0 - (s * s), 0.0));
            half[i] = 0.5 * Math.Max(f.WidthM * open * (0.7 + (0.6 * U(1000 + i))), WidthMinM);
            top[i] = g[i] - PlugMinM - ((PlugMaxM - PlugMinM) * U(2000 + i));
            bottom[i] = Math.Min(g[i] - (f.DepthM * (0.35 + (0.65 * open)) * (0.85 + (0.3 * U(3000 + i)))), top[i] - 3.0);
        }
        for (int i = 0; i < m; i++)
        {
            Forms.Add(Piece(i, i + 1, 0.0, 1.0, top[i], top[i + 1], CaveOpening.AnyRockCovered));
            Passages.Add((0.5 * (x[i] + x[i + 1]), 0.5 * (y[i] + y[i + 1]), f.LengthM / m));
        }
        // 어귀: 위를 막은 돌이 빠진 자리. 틈마다 적어도 하나 있어 들어갈 수 있습니다.
        int mouths = 1 + (int)(f.LengthM / MouthSpacingM);
        for (int q = 0; q < mouths; q++)
        {
            int i = Math.Min((int)((q + U(3900 + q)) * m / mouths), m - 1);
            double t = Math.Min(MouthHalfLengthM / Math.Max(f.LengthM / m, 1.0), 0.5);
            Forms.Add(Piece(i, i + 1, 0.5 - t, 0.5 + t, g[i] + 6.0, g[i + 1] + 6.0, CaveOpening.AnyRockOpen));
            Mouths.Add((0.5 * (x[i] + x[i + 1]), 0.5 * (y[i] + y[i + 1])));
        }
        Items.Add(f);

        CaveForm Piece(int a, int b, double ta, double tb, double topA, double topB, CaveOpening opening)
        {
            double L(double[] v, double t) => v[a] + (t * (v[b] - v[a]));
            double T(double t) => topA + (t * (topB - topA));
            return new CaveForm
            {
                Shape = CaveShapeKind.Slot,
                Opening = opening,
                Ax = L(x, ta),
                Ay = L(y, ta),
                Az = 0.5 * (T(ta) + L(bottom, ta)),
                Bx = L(x, tb),
                By = L(y, tb),
                Bz = 0.5 * (T(tb) + L(bottom, tb)),
                WidthA = L(half, ta),
                WidthB = L(half, tb),
                HeightA = 0.5 * (T(ta) - L(bottom, ta)),
                HeightB = 0.5 * (T(tb) - L(bottom, tb)),
                Rough = Math.Min(CaveForms.RoughFor(0.2, Math.Min(L(half, ta), L(half, tb))), 0.8),
            };
        }
    }
}
