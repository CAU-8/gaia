using System;
using Gaia.Core;
using Gaia.Numerics;

namespace Gaia.Subsurface;

/// <summary>바위 금이 동굴 길에 주는 영향의 세기.</summary>
/// <param name="JointCost">금과 나란히 가는 데 드는 힘 ÷ 금과 45° 로 가는 데 드는 힘 (0 초과 1 이하). 1 이면 방향을 따지지 않습니다.</param>
/// <param name="CorridorCost">크게 벌어진 금(파쇄대)을 따라가는 데 드는 힘의 비율 (0 초과 1 이하).</param>
/// <param name="CorridorDensityPerM2">금의 방향마다 1 m² 에 있는 파쇄대 수.</param>
/// <param name="CorridorLengthMinM">파쇄대의 가장 짧은 길이 [m].</param>
/// <param name="CorridorLengthMaxM">파쇄대의 가장 긴 길이 [m].</param>
/// <param name="ScatterDeg">파쇄대가 금의 방향에서 벗어나는 최대 각 [°].</param>
public sealed record JointParams(
    double JointCost, double CorridorCost, double CorridorDensityPerM2, double CorridorLengthMinM, double CorridorLengthMaxM,
    double ScatterDeg)
{
    /// <summary>설정 [caves] 에서 읽습니다. caves.joint_cost 가 없는 옛 묶음은 null (금의 방향을 따지지 않음).</summary>
    public static JointParams? FromConfig(Config cfg)
    {
        if (!cfg.Sec("caves").Contains("joint_cost"))
        {
            return null;
        }
        double[] len = cfg.FArray("caves.corridor_length_m");
        if (len.Length != 2)
        {
            throw new ArgumentException($"caves.corridor_length_m 은 [가장 짧은 길이, 가장 긴 길이] 두 값이어야 합니다. 받은 값의 수: {len.Length}");
        }
        var p = new JointParams(
            cfg.F("caves.joint_cost"), cfg.F("caves.corridor_cost"), cfg.F("caves.corridor_density_per_m2"), len[0], len[1],
            cfg.F("caves.joint_scatter_deg"));
        if (!(p.JointCost > 0.0 && p.JointCost <= 1.0 && p.CorridorCost > 0.0 && p.CorridorCost <= 1.0 && p.CorridorDensityPerM2 >= 0.0
            && p.CorridorLengthMinM > 0.0 && p.CorridorLengthMaxM >= p.CorridorLengthMinM && p.ScatterDeg >= 0.0 && p.ScatterDeg <= 45.0))
        {
            throw new ArgumentException(
                "바위 금 설정은 joint_cost 와 corridor_cost 가 0 초과 1 이하, corridor_density_per_m2 ≥ 0, corridor_length_m 이 0 초과이고 "
                + $"작은 값부터, joint_scatter_deg 가 0~45 여야 합니다. 받은 값: {p.JointCost}, {p.CorridorCost}, {p.CorridorDensityPerM2}, "
                + $"[{p.CorridorLengthMinM}, {p.CorridorLengthMaxM}], {p.ScatterDeg}");
        }
        return p;
    }
}

/// <summary>
/// 판이 누르는 힘으로 바위에 난 금(절리)과, 그 가운데 크게 벌어진 긴 금(파쇄대) (docs/pipeline.md 8.6).
/// </summary>
/// <remarks>
/// 바위는 가장 세게 눌리는 방향과 나란히 갈라집니다. 그 금을 첫째 금, 그것과 직각인 금을 둘째 금이라고 부릅니다. 지층이 접힌
/// 땅에서는 둘째 금이 접힌 축과 나란합니다 (Mercuri 외 2022: 두 금 모두 ±15° 안). 빗물은 이 금을 따라 스며들며 바위를 녹이므로,
/// 동굴은 두 방향으로 곧게 뻗다가 직각에 가깝게 꺾입니다. 스페인 피코스데에우로파에서는 통로 12.3 km 의 61% 가 세 방향의 금과
/// 그 교차선을 따랐습니다 (Ballesteros 외 2014).
/// 금 하나하나는 간격이 1 m 도 안 되어 25 m 칸에 담지 못합니다. 그래서 방향만 길 고르기에 넣고(<see cref="StepFactor"/>), 길이 수십~수백 m
/// 인 파쇄대만 선으로 하나씩 둡니다. 밀도와 길이 분포는 Fandel 외 2022 의 모형을 따릅니다.
/// </remarks>
public sealed class JointSystem
{
    /// <summary>지층이 이보다 가파르게(기운 각의 sin) 접힌 칸은 판의 방향 대신 그 자리의 접힌 축을 씁니다 (약 3°, 가정).</summary>
    public const double FoldDipSin = 0.05;

    private const long StreamCorridor = 7263;

    private readonly JointParams _p;
    private readonly double[] _pos;
    private readonly double[] _lineX;
    private readonly double[] _lineY;
    private readonly double[] _dirX;
    private readonly double[] _dirY;

    private JointSystem(JointParams p, double[] pos, double[] axisX, double[] axisY, int[] corridorOf, int count)
    {
        _p = p;
        _pos = pos;
        AxisX = axisX;
        AxisY = axisY;
        CorridorOf = corridorOf;
        _lineX = new double[count];
        _lineY = new double[count];
        _dirX = new double[count];
        _dirY = new double[count];
        NCorridors = count;
    }

    /// <summary>(N,) 첫째 금의 방향 (단위 벡터의 동쪽·북쪽 성분). 둘째 금은 이것과 직각입니다.</summary>
    public double[] AxisX { get; }

    public double[] AxisY { get; }

    /// <summary>(N,) 칸을 지나는 파쇄대 번호 (여럿이면 가장 긴 것, 없으면 −1).</summary>
    public int[] CorridorOf { get; }

    public int NCorridors { get; }

    /// <summary>
    /// 금과 파쇄대를 정합니다. azimuthDeg: (N,) 가장 세게 눌리는 방향 [°, 북쪽에서 시계 방향]. bedGx, bedGy: (N,) 층리면이 동쪽·북쪽으로
    /// 1 m 갈 때 높아지는 높이 [m/m] (없으면 접힌 축을 쓰지 않음).
    /// </summary>
    public static JointSystem Build(
        CellGraph graph, double[] azimuthDeg, double[]? bedGx, double[]? bedGy, JointParams p, long seed)
    {
        int n = graph.NCells;
        if (graph.Kind != "flat" || azimuthDeg.Length != n)
        {
            throw new ArgumentException(
                $"바위 금은 평면 그래프에서 칸마다 방향을 받아 만듭니다. 받은 그래프 '{graph.Kind}', 칸 수 {n}, 방향 수 {azimuthDeg.Length}");
        }
        double[] ax = new double[n];
        double[] ay = new double[n];
        Parallelism.For(0, n, c =>
        {
            double gx = bedGx is null ? 0.0 : NpMath.NanToNum(bedGx[c]);
            double gy = bedGy is null ? 0.0 : NpMath.NanToNum(bedGy[c]);
            double g2 = (gx * gx) + (gy * gy);
            if (g2 / (1.0 + g2) > FoldDipSin * FoldDipSin)
            {
                // 접힌 축은 지층이 기운 방향과 직각이므로, 첫째 금(축과 직각)은 기운 방향과 나란합니다.
                double g = Math.Sqrt(g2);
                (ax[c], ay[c]) = (gx / g, gy / g);
                return;
            }
            double a = NpMath.Radians(azimuthDeg[c]);
            (ax[c], ay[c]) = (Math.Sin(a), Math.Cos(a));
        });

        int ny = (int)graph.Shape[0];
        int nx = (int)graph.Shape[1];
        double dx = graph.Spacing;
        double x0 = graph.Origin.East;
        double y0 = graph.Origin.North;
        double w = nx * dx;
        double h = ny * dx;
        int perSet = (int)Math.Round(p.CorridorDensityPerM2 * w * h);
        int[] of = new int[n];
        Array.Fill(of, -1);
        var o = new JointSystem(p, graph.Pos, ax, ay, of, 2 * perSet);
        double[] length = new double[2 * perSet];
        for (int i = 0; i < length.Length; i++)
        {
            double cx = w * Hashing.HashUnit(seed, StreamCorridor, i * 4L);
            double cy = h * Hashing.HashUnit(seed, StreamCorridor, (i * 4L) + 1);
            // 길이는 긴 것일수록 드뭅니다: 길이 L 인 파쇄대의 수가 1/L² 에 비례합니다.
            double q = Hashing.HashUnit(seed, StreamCorridor, (i * 4L) + 2);
            double len = 1.0 / ((1.0 / p.CorridorLengthMinM) - (q * ((1.0 / p.CorridorLengthMinM) - (1.0 / p.CorridorLengthMaxM))));
            double turn = NpMath.Radians(p.ScatterDeg * ((2.0 * Hashing.HashUnit(seed, StreamCorridor, (i * 4L) + 3)) - 1.0));
            int at = (Math.Clamp((int)(cy / dx), 0, ny - 1) * nx) + Math.Clamp((int)(cx / dx), 0, nx - 1);
            (double jx, double jy) = i < perSet ? (ax[at], ay[at]) : (-ay[at], ax[at]);
            double ux = (jx * Math.Cos(turn)) - (jy * Math.Sin(turn));
            double uy = (jx * Math.Sin(turn)) + (jy * Math.Cos(turn));
            length[i] = len;
            (o._lineX[i], o._lineY[i], o._dirX[i], o._dirY[i]) = (x0 + cx, y0 - cy, ux, uy);
            int steps = Math.Max((int)Math.Ceiling(len / (0.5 * dx)), 1);
            for (int s = 0; s <= steps; s++)
            {
                double t = len * (((double)s / steps) - 0.5);
                int col = (int)Math.Floor((cx + (t * ux)) / dx);
                int row = (int)Math.Floor((cy - (t * uy)) / dx);
                if (col < 0 || col >= nx || row < 0 || row >= ny)
                {
                    continue;
                }
                int c = (row * nx) + col;
                if (of[c] < 0 || length[of[c]] < len)
                {
                    of[c] = i;
                }
            }
        }
        return o;
    }

    /// <summary>이웃한 두 칸이 같은 파쇄대 위에 있으면 참.</summary>
    public bool SameCorridor(int a, int b) => CorridorOf[a] >= 0 && CorridorOf[a] == CorridorOf[b];

    /// <summary>
    /// 칸 a 에서 이웃 b 로 가는 데 드는 힘에 곱하는 수. 같은 파쇄대를 따라가면 CorridorCost 입니다. 아니면 두 금 가운데 하나와
    /// 나란할 때 JointCost, 두 금의 한가운데(45°)로 갈 때 1 이고, 그 사이는 매끄럽게 바뀝니다: 1 − (1 − k)·(1 − 4c(1 − c)), c = cos²(사잇각).
    /// 예: k = 0.5 이면 금과 나란히 0.5, 45° 로 1, 22.5° 로 0.75 입니다.
    /// </summary>
    public double StepFactor(int a, int b) => SameCorridor(a, b) ? _p.CorridorCost : 1.0 - ((1.0 - _p.JointCost) * AlignmentSquare(a, b));

    // 1 (두 금 가운데 하나와 나란함) ~ 0 (45°)
    private double AlignmentSquare(int a, int b)
    {
        double ex = _pos[b * 3] - _pos[a * 3];
        double ey = _pos[(b * 3) + 1] - _pos[(a * 3) + 1];
        double l2 = (ex * ex) + (ey * ey);
        if (!(l2 > 0.0))
        {
            return 0.0;
        }
        double d = (ex * AxisX[a]) + (ey * AxisY[a]);
        double c = d * d / l2;
        return 1.0 - (4.0 * c * (1.0 - c));
    }

    /// <summary>점 (x, y) 를 칸 c 의 파쇄대 선 위로 옮깁니다.</summary>
    public (double X, double Y) OntoCorridor(int c, double x, double y)
    {
        int i = CorridorOf[c];
        double t = ((x - _lineX[i]) * _dirX[i]) + ((y - _lineY[i]) * _dirY[i]);
        return (_lineX[i] + (t * _dirX[i]), _lineY[i] + (t * _dirY[i]));
    }
}
