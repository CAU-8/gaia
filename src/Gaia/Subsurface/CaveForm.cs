using System;

namespace Gaia.Subsurface;

/// <summary>동굴 조각이 어느 바위를 뚫고, 지표로 열릴 수 있는지.</summary>
public enum CaveOpening : byte
{
    /// <summary>녹는 암석 안에만 있고 지표로 열리지 않음 (층 통로, 방).</summary>
    Covered = 0,

    /// <summary>녹는 암석 안에 있고 지표로 열림 (수직굴, 입구 굴, 강둑의 샘).</summary>
    Open = 1,

    /// <summary>암석을 가리지 않고 지표로도 열림 (용암 동굴, 틈 동굴의 어귀).</summary>
    AnyRockOpen = 2,

    /// <summary>암석을 가리지 않고 지표로는 열리지 않음 (틈 동굴의 몸통).</summary>
    AnyRockCovered = 3,
}

/// <summary>동굴 조각의 생김새.</summary>
public enum CaveShapeKind : byte
{
    /// <summary>굵기가 고른 둥근 관.</summary>
    Round = 0,

    /// <summary>타원 단면의 통로. 아래로 파인 골(협곡)과 평평한 바닥이 붙을 수 있음.</summary>
    Passage = 1,

    /// <summary>둥근 천장과 돌무더기 바닥이 있는 방.</summary>
    Room = 2,

    /// <summary>폭이 좁고 위아래로 긴 틈.</summary>
    Slot = 3,
}

/// <summary>
/// 동굴 조각 하나의 모양. 길이는 모두 m 입니다. 값이 A·B 두 개인 것은 양 끝의 값이고, 사이는 곧게 바뀝니다.
/// </summary>
/// <remarks>
/// 통로(Passage)는 A 에서 B 로 가는 축 둘레의 타원 단면입니다. 방(Room)은 A 가 가운데, B − A 가 긴 쪽 반지름입니다.
/// 틈(Slot)은 축을 따라 선 얇은 벽 모양으로, Width 는 폭의 절반, Height 는 높이의 절반입니다.
/// </remarks>
public readonly record struct CaveForm
{
    public CaveShapeKind Shape { get; init; }

    public CaveOpening Opening { get; init; }

    public double Ax { get; init; }

    public double Ay { get; init; }

    public double Az { get; init; }

    public double Bx { get; init; }

    public double By { get; init; }

    public double Bz { get; init; }

    /// <summary>폭의 절반.</summary>
    public double WidthA { get; init; }

    public double WidthB { get; init; }

    /// <summary>높이의 절반 (방은 가운데에서 천장까지).</summary>
    public double HeightA { get; init; }

    public double HeightB { get; init; }

    /// <summary>축에서 바닥까지의 깊이. 0 이면 바닥을 평평하게 깎지 않음.</summary>
    public double FloorA { get; init; }

    public double FloorB { get; init; }

    /// <summary>통로 바닥 아래로 물이 파 내려간 골의 깊이(축에서 잼)와 폭의 절반. 깊이가 0 이면 없음.</summary>
    public double TrenchA { get; init; }

    public double TrenchB { get; init; }

    public double TrenchHalfWidth { get; init; }

    /// <summary>방 가운데에 쌓인 돌무더기의 높이.</summary>
    public double Mound { get; init; }

    /// <summary>벽이 울퉁불퉁한 크기: 벽이 들고 나는 폭의 절반쯤.</summary>
    public double Rough { get; init; }

    /// <summary>굵기가 고른 둥근 관.</summary>
    public static CaveForm Tube(
        (double X, double Y, double Z) a, (double X, double Y, double Z) b, double radius, CaveOpening opening, double rough = 0.0) =>
        new()
        {
            Shape = CaveShapeKind.Round,
            Opening = opening,
            Ax = a.X,
            Ay = a.Y,
            Az = a.Z,
            Bx = b.X,
            By = b.Y,
            Bz = b.Z,
            WidthA = radius,
            WidthB = radius,
            HeightA = radius,
            HeightB = radius,
            Rough = rough,
        };

    /// <summary>축이 45° 보다 가파르면 참.</summary>
    public bool Steep
    {
        get
        {
            double x = Bx - Ax;
            double y = By - Ay;
            double z = Bz - Az;
            return z * z > (x * x) + (y * y);
        }
    }

    /// <summary>
    /// 높이 z 에서 벽이 들고 나는 크기 [m]. 평평한 바닥이 있는 조각은 바닥 가까이에서 FloorRoughRatio 배로 줄입니다. 바닥까지 벽처럼
    /// 울퉁불퉁하면 사람 키만 한 둔덕이 생겨 걸을 수 없습니다. 실제 바닥은 흙과 잔돌이 낮은 곳을 메웁니다.
    /// </summary>
    public double RoughAt(double z)
    {
        double floor = Math.Max(FloorA, FloorB);
        if (!(floor > 0.0))
        {
            return Rough;
        }
        double up = z - (Math.Min(Az, Bz) - floor + Mound);
        return Rough * (FloorRoughRatio + ((1.0 - FloorRoughRatio) * Math.Min(Math.Max(up / FloorRoughBandM, 0.0), 1.0)));
    }

    /// <summary>바닥의 울퉁불퉁한 정도 ÷ 벽의 그것 (가정)과, 바닥에서 벽으로 바뀌는 높이 [m].</summary>
    private const double FloorRoughRatio = 0.25;
    private const double FloorRoughBandM = 3.0;

    /// <summary>조각이 차지하는 상자. 벽이 울퉁불퉁한 만큼(Rough 의 2.5배)을 더합니다.</summary>
    public (double XMin, double XMax, double YMin, double YMax, double ZMin, double ZMax) Bounds()
    {
        double extra = 2.5 * Rough;
        double w = Math.Max(WidthA, WidthB) + extra;
        double h = Math.Max(HeightA, HeightB) + extra;
        if (Shape == CaveShapeKind.Room)
        {
            // 방은 어느 쪽으로 누워 있든 긴 반지름 안에 듭니다.
            double l = Math.Max(Math.Sqrt(((Bx - Ax) * (Bx - Ax)) + ((By - Ay) * (By - Ay))) + extra, w);
            return (Ax - l, Ax + l, Ay - l, Ay + l, Az - h, Az + h);
        }
        double down = Math.Max(h, Math.Max(TrenchA, TrenchB) + TrenchHalfWidth + extra);
        double side = Shape == CaveShapeKind.Round || Steep ? Math.Max(w, h) : w;
        return (Math.Min(Ax, Bx) - side, Math.Max(Ax, Bx) + side, Math.Min(Ay, By) - side, Math.Max(Ay, By) + side,
            Math.Min(Az, Bz) - down, Math.Max(Az, Bz) + h);
    }

    /// <summary>
    /// 점에서 조각의 벽까지 거리 [m] (안쪽이 음수). 벽이 울퉁불퉁한 정도는 넣지 않은 값입니다. 타원 단면과 방은 벽 가까이에서만
    /// 거리에 가깝고, 멀리서는 부호와 크기 순서만 맞습니다. minHalf: 이보다 좁거나 낮은 조각을 이만큼으로 넓혀 봅니다 (거친 칸에 칠할 때).
    /// </summary>
    public double Distance(double px, double py, double pz, double minHalf = 0.0)
    {
        double bx = Bx - Ax;
        double by = By - Ay;
        double bz = Bz - Az;
        double qx = px - Ax;
        double qy = py - Ay;
        double qz = pz - Az;
        if (Shape == CaveShapeKind.Room)
        {
            return RoomDistance(bx, by, qx, qy, qz);
        }
        double l2 = (bx * bx) + (by * by) + (bz * bz);
        double t = l2 <= 0.0 ? 0.0 : ((qx * bx) + (qy * by) + (qz * bz)) / l2;
        if (Shape == CaveShapeKind.Slot)
        {
            // 틈은 선 벽이므로 높이와 상관없이 평면에서 가장 가까운 자리를 봅니다.
            double f2 = (bx * bx) + (by * by);
            t = f2 <= 0.0 ? 0.0 : ((qx * bx) + (qy * by)) / f2;
        }
        t = Math.Min(Math.Max(t, 0.0), 1.0);
        double ex = qx - (t * bx);
        double ey = qy - (t * by);
        double ez = qz - (t * bz);
        double w = Math.Max(WidthA + (t * (WidthB - WidthA)), minHalf);
        if (Shape == CaveShapeKind.Round)
        {
            return Math.Sqrt((ex * ex) + (ey * ey) + (ez * ez)) - w;
        }
        double h = Math.Max(HeightA + (t * (HeightB - HeightA)), minHalf);
        double side = Math.Sqrt((ex * ex) + (ey * ey));
        if (Shape == CaveShapeKind.Slot)
        {
            // 틈은 아래로 갈수록 좁아집니다: 맨 위의 폭 w 가 맨 아래에서 SlotBottomRatio 배.
            double up = Math.Min(Math.Max((ez + h) / (2.0 * h), 0.0), 1.0);
            double wz = Math.Max(Math.Max(w * (SlotBottomRatio + ((1.0 - SlotBottomRatio) * up)), Math.Min(w, SlotFootHalfM)), minHalf);
            double q1 = side - wz;
            double q2 = Math.Abs(ez) - h;
            double o1 = Math.Max(q1, 0.0);
            double o2 = Math.Max(q2, 0.0);
            return Math.Min(Math.Max(q1, q2), 0.0) + Math.Sqrt((o1 * o1) + (o2 * o2));
        }
        double d = Ellipse(side / w, ez / h, 0.0, side / (w * w), ez / (h * h), 0.0, Math.Min(w, h));
        double trench = TrenchA + (t * (TrenchB - TrenchA));
        if (trench > 0.0)
        {
            double v = ez > 0.0 ? ez : (ez < -trench ? ez + trench : 0.0);
            d = Math.Min(d, Math.Sqrt((side * side) + (v * v)) - Math.Max(TrenchHalfWidth, minHalf));
        }
        double floor = FloorA + (t * (FloorB - FloorA));
        return floor > 0.0 ? Math.Max(d, -Math.Max(floor, minHalf) - ez) : d;
    }

    /// <summary>틈의 맨 아래 폭 ÷ 맨 위 폭 (가정).</summary>
    public const double SlotBottomRatio = 0.7;

    /// <summary>틈 바닥의 폭의 절반은 이보다 좁아지지 않습니다 [m]. 더 좁으면 떨어진 사람이 벽 사이에 끼어 걸어 나오지 못합니다.</summary>
    public const double SlotFootHalfM = 1.2;

    private double RoomDistance(double bx, double by, double qx, double qy, double qz)
    {
        double l = Math.Sqrt((bx * bx) + (by * by));
        double along = ((qx * bx) + (qy * by)) / l;
        double across = ((qy * bx) - (qx * by)) / l;
        double u = along / l;
        double v = across / WidthA;
        double d = Ellipse(u, v, qz / HeightA, along / (l * l), across / (WidthA * WidthA), qz / (HeightA * HeightA),
            Math.Min(Math.Min(l, WidthA), HeightA));
        double floor = FloorA - (Mound * Math.Max(1.0 - (u * u) - (v * v), 0.0));
        return Math.Max(d, -floor - qz);
    }

    // 타원까지의 거리 근삿값: k0 는 1 이면 벽 위, k1 은 k0 이 바뀌는 빠르기입니다.
    private static double Ellipse(double a, double b, double c, double ga, double gb, double gc, double inner)
    {
        double k0 = Math.Sqrt((a * a) + (b * b) + (c * c));
        double k1 = Math.Sqrt((ga * ga) + (gb * gb) + (gc * gc));
        return k1 > 0.0 ? k0 * (k0 - 1.0) / k1 : -inner;
    }
}
