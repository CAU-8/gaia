using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;

namespace Gaia.Subsurface;

/// <summary>통로와 방의 생김새 설정 [cave_shape].</summary>
/// <param name="SizeSpread">통로 굵기가 흩어진 정도 (굵기의 로그의 표준편차).</param>
/// <param name="SizeMaxM">통로의 폭·높이 절반의 위 한계 [m].</param>
/// <param name="SizeWavelengthM">굵은 곳과 가는 곳이 번갈아 나오는 간격 [m].</param>
/// <param name="CanyonRatio">마른 층의 바닥을 옛 개울이 파 내려간 깊이 ÷ 아래층까지의 높이.</param>
/// <param name="CanyonMaxM">그 깊이의 위 한계 [m].</param>
/// <param name="RoomSpacingM">방 사이의 최소 거리 [m].</param>
/// <param name="RoomChance">통로가 만나거나 파쇄대가 엇갈리는 자리에 방이 생기는 비율.</param>
/// <param name="RoomWidthMinM">방의 가장 좁은 폭 [m].</param>
/// <param name="RoomWidthMaxM">방의 가장 넓은 폭 [m].</param>
/// <param name="Roughness">벽이 들고 나는 크기 ÷ 통로 폭의 절반.</param>
public sealed record CaveShapeParams(
    double SizeSpread, double SizeMaxM, double SizeWavelengthM, double CanyonRatio, double CanyonMaxM, double RoomSpacingM,
    double RoomChance, double RoomWidthMinM, double RoomWidthMaxM, double Roughness)
{
    /// <summary>설정 [cave_shape] 에서 읽습니다. 절이 없는 옛 묶음은 null (굵기가 고른 둥근 관).</summary>
    public static CaveShapeParams? FromConfig(Config cfg)
    {
        if (!cfg.Contains("cave_shape"))
        {
            return null;
        }
        double[] room = cfg.FArray("cave_shape.room_width_m");
        if (room.Length != 2)
        {
            throw new ArgumentException($"cave_shape.room_width_m 은 [가장 좁은 폭, 가장 넓은 폭] 두 값이어야 합니다. 받은 값의 수: {room.Length}");
        }
        var p = new CaveShapeParams(
            cfg.F("cave_shape.size_spread"), cfg.F("cave_shape.size_max_m"), cfg.F("cave_shape.size_wavelength_m"),
            cfg.F("cave_shape.canyon_ratio"), cfg.F("cave_shape.canyon_max_m"), cfg.F("cave_shape.room_spacing_m"),
            cfg.F("cave_shape.room_chance"), room[0], room[1], cfg.F("cave_shape.roughness"));
        if (!(p.SizeSpread >= 0.0 && p.SizeMaxM >= CaveForms.HalfMinM && p.SizeWavelengthM > 0.0 && p.CanyonRatio >= 0.0 && p.CanyonMaxM >= 0.0
            && p.RoomSpacingM > 0.0 && p.RoomChance >= 0.0 && p.RoomChance <= 1.0 && p.RoomWidthMinM > 0.0
            && p.RoomWidthMaxM >= p.RoomWidthMinM && p.Roughness >= 0.0 && p.Roughness <= 0.5))
        {
            throw new ArgumentException(
                $"통로 모양 설정은 size_spread ≥ 0, size_max_m ≥ {CaveForms.HalfMinM} m, size_wavelength_m > 0, canyon_ratio ≥ 0, canyon_max_m ≥ 0, "
                + "room_spacing_m > 0, room_chance 0~1, room_width_m 이 0 초과이고 작은 값부터, roughness 0~0.5 여야 합니다. 받은 값: "
                + $"{p.SizeSpread}, {p.SizeMaxM}, {p.SizeWavelengthM}, {p.CanyonRatio}, {p.CanyonMaxM}, {p.RoomSpacingM}, {p.RoomChance}, "
                + $"[{p.RoomWidthMinM}, {p.RoomWidthMaxM}], {p.Roughness}");
        }
        return p;
    }
}

/// <summary>동굴의 방 하나.</summary>
/// <param name="X">가운데의 동쪽 자리 [m].</param>
/// <param name="Y">가운데의 북쪽 자리 [m].</param>
/// <param name="Z">바닥 높이 [m].</param>
/// <param name="LengthM">긴 쪽 길이 [m].</param>
/// <param name="WidthM">폭 [m].</param>
/// <param name="HeightM">바닥에서 천장까지 [m].</param>
/// <param name="OnFracture">파쇄대나 틈이 지나는 자리이면 참.</param>
public sealed record CaveRoom(double X, double Y, double Z, double LengthM, double WidthM, double HeightM, bool OnFracture);

/// <summary>
/// 통로 그물에 생김새를 입힙니다: 굵기의 변화, 단면, 방, 울퉁불퉁한 벽 (docs/pipeline.md 8.8).
/// </summary>
/// <remarks>
/// 통로 그물(CaveNetwork)은 물이 지나는 선과 굵기만 정합니다. 그대로 그리면 굵기가 고른 배관이 됩니다. 실제 통로는 굵고 가는 곳이
/// 번갈아 나오고, 물에 잠겨 자란 통로는 둥글고, 물이 빠진 뒤 개울이 바닥을 판 통로는 아래로 좁은 골이 있습니다.
/// 통로가 만나거나 파쇄대가 지나는 자리에서는 천장이 무너져 내리며 큰 방이 생깁니다.
/// 통로의 굵기는 실제 동굴 49개를 잰 값을 따릅니다 (Frantz 외 2021: 반지름의 평균 1.52 m, 가운데값 1.20 m, 로그정규분포에 가까움).
/// </remarks>
public static class CaveForms
{
    /// <summary>통로의 폭·높이 절반의 아래 한계 [m]. 이보다 가늘면 1 m 칸으로 만드는 동굴 메시가 토막 나고, 사람이 지나가기 어렵습니다.</summary>
    public const double HalfMinM = 1.2;

    /// <summary>통로 높이의 절반의 아래 한계 [m]. 키 1.8 m 인 사람이 천장이 가장 낮은 자리도 걸어서 지납니다.</summary>
    public const double HalfHeightMinM = 1.4;

    /// <summary>벽이 가장 많이 튀어나온 자리에서도 남기는 폭의 절반 [m]. 몸 반지름 0.4 m 인 사람이 벽 사이에 끼지 않습니다.</summary>
    public const double ClearHalfM = 1.0;

    /// <summary>
    /// 폭의 절반이 half 인 굴의 벽이 들고 나는 크기 [m]. 벽은 이 크기의 1.6배까지 안으로 튀어나오므로(HeroVolume 의 벽 무늬 둘을 더한
    /// 값의 한계), 그만큼 튀어나와도 ClearHalfM 이 남게 줄입니다. 예: 비율 0.3, half 1.2 m 면 0.36 m 대신 0.13 m 입니다.
    /// </summary>
    public static double RoughFor(double ratio, double half) =>
        Math.Min(ratio * half, Math.Max(half - ClearHalfM, 0.0) / 1.6);

    /// <summary>통로의 폭 ÷ 높이의 가운데값 (Frantz 외 2021).</summary>
    public const double WidthToHeight = 1.10;

    /// <summary>통로 바닥에서 천장까지의 가장 낮은 높이 [m]. 바닥을 이보다 높게 깎지 않습니다 (한계보다 낮은 통로는 바닥을 깎지 않음).</summary>
    private const double StandingM = 2.6;

    /// <summary>폭 ÷ 높이가 흩어진 정도 (로그의 표준편차, 가정).</summary>
    private const double AspectSpread = 0.35;

    /// <summary>잡음(Noise.GradientNoise3)의 표준편차. 이것으로 나누면 표준편차가 1 이 됩니다 (100만 점에서 잰 값).</summary>
    public const double NoiseStd = 0.27;

    /// <summary>칸 하나를 지나는 통로를 나누는 조각 수. 꺾인 자리를 둥글게 하고 굵기를 매끄럽게 바꿉니다.</summary>
    private const int Pieces = 4;

    /// <summary>수직굴을 나누는 조각의 길이 [m].</summary>
    private const double ShaftPieceM = 12.0;

    /// <summary>방의 길이 ÷ 폭. 사라왁 방이 600 × 435 m 로 1.4 입니다.</summary>
    private const double RoomLengthRatio = 1.4;

    /// <summary>방의 높이 ÷ 폭 (가정)과 높이의 위 한계 [m].</summary>
    private const double RoomHeightRatio = 0.55;
    private const double RoomHeightMaxM = 45.0;

    /// <summary>방의 천장 위에 남아야 하는 바위의 두께 ÷ 방의 폭 (가정).</summary>
    private const double RoomRoofRatio = 0.3;

    /// <summary>폭이 W 보다 넓은 방의 수가 W 의 −RoomSizeExponent 제곱에 비례합니다 (가정).</summary>
    private const double RoomSizeExponent = 1.5;

    /// <summary>파쇄대가 지나지 않는 자리의 방은 이보다 넓지 않습니다 [m]. 아주 큰 방은 주로 파쇄대에 있습니다 (Eavis 2006).</summary>
    private const double PlainRoomMaxM = 35.0;

    private const long StreamSize = 7281;
    private const long StreamAspect = 7282;
    private const long StreamWobble = 7283;
    private const long StreamCanyon = 7284;
    private const long StreamRoom = 7285;
    private const long StreamRoomSize = 7286;

    /// <summary>
    /// 층 통로, 수직굴, 방의 모양을 만듭니다. levels: (K·N) 층의 높이 [m]. ground: 자리마다의 지표 높이 [m]. crossed: 틈 동굴이 지나는 칸.
    /// </summary>
    public static (List<CaveForm> Forms, List<CaveRoom> Rooms) Build(
        CellGraph graph, CaveNetwork net, JointSystem? joints, double[] levels, bool[] crossed, CaveShapeParams p, long seed,
        Func<double[], double[], double[]> ground)
    {
        int n = graph.NCells;
        double[] xy = net.NodeXy;
        double[] axis = net.AxisZ;
        long sizeSeed = (long)(Hashing.Hash3(seed, StreamSize, 0) >> 1);
        long aspectSeed = (long)(Hashing.Hash3(seed, StreamAspect, 0) >> 1);
        long wobbleSeed = (long)(Hashing.Hash3(seed, StreamWobble, 0) >> 1);
        long canyonSeed = (long)(Hashing.Hash3(seed, StreamCanyon, 0) >> 1);
        var forms = new List<CaveForm>();

        // 칸마다 상류에서 물이 가장 많이 오는 통로와, 합쳐지는 통로 수. 통로를 부드럽게 휘는 데 씁니다.
        int[] main = new int[net.Parent.Length];
        int[] joined = new int[net.Parent.Length];
        Array.Fill(main, -1);
        for (int i = 0; i < net.Parent.Length; i++)
        {
            int q = net.Parent[i];
            if (!(net.Flow[i] > 0.0) || q < 0)
            {
                continue;
            }
            int j = i - (i % n) + q;
            joined[j]++;
            if (main[j] < 0 || net.Flow[i] > net.Flow[main[j]])
            {
                main[j] = i;
            }
        }

        double Noise1(double x, double y, double z, double wavelength, long s) =>
            Noise.GradientNoise3(x / wavelength, y / wavelength, z / wavelength, s) / NoiseStd;
        (double W, double H) Size(double x, double y, double z, double radius)
        {
            // 긴 물결과 짧은 물결을 섞어 표준편차가 1 인 값으로 만듭니다 (0.8² + 0.6² = 1).
            double g = (0.8 * Noise1(x, y, z, p.SizeWavelengthM, sizeSeed)) + (0.6 * Noise1(x, y, z, 0.3 * p.SizeWavelengthM, sizeSeed + 1));
            double r = radius * Math.Exp(p.SizeSpread * g);
            double a = Math.Sqrt(WidthToHeight * Math.Exp(AspectSpread * Noise1(x, y, z, 0.7 * p.SizeWavelengthM, aspectSeed)));
            return (Math.Min(Math.Max(r * a, HalfMinM), p.SizeMaxM), Math.Min(Math.Max(r / a, HalfHeightMinM), p.SizeMaxM));
        }

        for (int k = 0; k < net.NLevels; k++)
        {
            int off = k * n;
            for (int c = 0; c < n; c++)
            {
                int q = net.Parent[off + c];
                if (!(net.Flow[off + c] > 0.0) || q < 0)
                {
                    continue;
                }
                int a = off + c;
                int b = off + q;
                int before = main[a];
                int after = net.Parent[b] >= 0 ? off + net.Parent[b] : -1;
                double ax = xy[a * 2];
                double ay = xy[(a * 2) + 1];
                double bx = xy[b * 2];
                double by = xy[(b * 2) + 1];
                double az = axis[a];
                double bz = axis[b];
                // 양 끝의 방향: 앞뒤 칸을 잇는 방향. 끝 칸은 이 조각의 방향입니다.
                double tax = before >= 0 ? 0.5 * (bx - xy[before * 2]) : bx - ax;
                double tay = before >= 0 ? 0.5 * (by - xy[(before * 2) + 1]) : by - ay;
                double tbx = after >= 0 ? 0.5 * (xy[after * 2] - ax) : bx - ax;
                double tby = after >= 0 ? 0.5 * (xy[(after * 2) + 1] - ay) : by - ay;
                double taz = before >= 0 ? Gentle(az - axis[before], bz - az) : bz - az;
                double tbz = after >= 0 ? Gentle(bz - az, axis[after] - bz) : bz - az;
                double ra = net.CellRadius[a];
                double rb = net.CellRadius[b];
                double gapA = k > 0 ? levels[a] - levels[a - n] : double.NaN;
                double gapB = k > 0 ? levels[b] - levels[b - n] : double.NaN;
                double gap = double.IsFinite(gapA) && double.IsFinite(gapB) ? Math.Max(Math.Min(gapA, gapB), 0.0) : 0.0;
                bool onLine = joints is not null && joints.SameCorridor(c, q);
                double len = Math.Max(Math.Sqrt(((bx - ax) * (bx - ax)) + ((by - ay) * (by - ay))), 1.0e-9);
                var pts = new (double X, double Y, double Z, double W, double H, double Trench, double Floor)[Pieces + 1];
                for (int i = 0; i <= Pieces; i++)
                {
                    double t = (double)i / Pieces;
                    double x = Hermite(ax, bx, tax, tbx, t);
                    double y = Hermite(ay, by, tay, tby, t);
                    double z = Hermite(az, bz, taz, tbz, t);
                    // 칸 사이에서 통로가 조금씩 비켜 갑니다. 파쇄대를 따르는 통로는 곧게 둡니다.
                    double sway = onLine ? 0.3 : 2.0;
                    double side = sway * 4.0 * t * (1.0 - t) * Noise1(x, y, z, 15.0, wobbleSeed);
                    side = Math.Min(Math.Max(side, -3.0), 3.0);
                    x -= side * (by - ay) / len;
                    y += side * (bx - ax) / len;
                    (double w, double h) = Size(x, y, z, ra + (t * (rb - ra)));
                    double trench = 0.0;
                    if (gap > 0.0)
                    {
                        double u = 0.5 + (0.5 * Noise1(x, y, z, 1.5 * p.SizeWavelengthM, canyonSeed));
                        trench = Math.Min(p.CanyonRatio * gap * Math.Min(Math.Max(u, 0.0), 1.5), p.CanyonMaxM);
                        trench = trench > h ? trench : 0.0;
                    }
                    pts[i] = (x, y, z, w, h, trench, Math.Max(Math.Max((k == 0 ? 0.75 : 0.6) * h, trench), Math.Min(StandingM - h, h)));
                }
                for (int i = 0; i < Pieces; i++)
                {
                    var s = pts[i];
                    var e = pts[i + 1];
                    double small = Math.Min(Math.Min(s.W, e.W), Math.Min(s.H, e.H));
                    forms.Add(new CaveForm
                    {
                        Shape = CaveShapeKind.Passage,
                        Opening = CaveOpening.Covered,
                        Ax = s.X,
                        Ay = s.Y,
                        Az = s.Z,
                        Bx = e.X,
                        By = e.Y,
                        Bz = e.Z,
                        WidthA = s.W,
                        WidthB = e.W,
                        HeightA = s.H,
                        HeightB = e.H,
                        FloorA = s.Floor,
                        FloorB = e.Floor,
                        TrenchA = s.Trench,
                        TrenchB = e.Trench,
                        TrenchHalfWidth = Math.Min(Math.Max(0.5 * small, HalfMinM), 2.5),
                        Rough = Math.Min(RoughFor(p.Roughness, small), 1.2),
                    });
                }
            }
        }

        // 수직굴: 위에서 아래까지 굵기가 바뀝니다. 층 통로보다 물이 세게 떨어지는 자리라 가장 가는 곳도 통로만큼은 됩니다.
        for (int e = 0; e < net.NSegments; e++)
        {
            if (!net.SegIsShaft[e])
            {
                continue;
            }
            double x = net.SegA[e * 3];
            double y = net.SegA[(e * 3) + 1];
            double top = net.SegA[(e * 3) + 2];
            double bottom = net.SegB[(e * 3) + 2];
            int m = Math.Max((int)Math.Ceiling((top - bottom) / ShaftPieceM), 1);
            double Half(double z) => Math.Max(Size(x, y, z, net.SegRadius[e]).W, net.SegRadius[e]);
            // 수직굴의 둥근 밑을 이어지는 통로의 바닥에 맞춥니다. 통로의 가운데 선까지만 내리면 밑이 바닥보다 깊은 구덩이가 되어,
            // 떨어진 사람이 걸어 나오지 못합니다. 예: 반지름 3 m 인 수직굴과 바닥이 가운데 선 1.2 m 아래인 통로면 1.8 m 올립니다.
            double h0 = Size(x, y, bottom, net.SegRadius[e]).H;
            double passageFloor = Math.Max(0.6 * h0, Math.Min(StandingM - h0, h0));
            bottom = Math.Min(bottom + Math.Max(Half(bottom) - passageFloor, 0.0), top - 1.0);
            for (int i = 0; i < m; i++)
            {
                double z0 = top + ((bottom - top) * i / m);
                double z1 = top + ((bottom - top) * (i + 1) / m);
                double w0 = Half(z0);
                double w1 = Half(z1);
                forms.Add(CaveForm.Tube((x, y, z0), (x, y, z1), w0, CaveOpening.Open, Math.Min(RoughFor(p.Roughness, Math.Min(w0, w1)), 1.2))
                    with
                { WidthB = w1, HeightB = w1 });
            }
        }

        List<CaveRoom> rooms = AddRooms(graph, net, joints, crossed, main, joined, p, seed, ground, forms);
        return (forms, rooms);
    }

    private static List<CaveRoom> AddRooms(
        CellGraph graph, CaveNetwork net, JointSystem? joints, bool[] crossed, int[] main, int[] joined, CaveShapeParams p, long seed,
        Func<double[], double[], double[]> ground, List<CaveForm> forms)
    {
        int n = graph.NCells;
        double[] xy = net.NodeXy;
        var rooms = new List<CaveRoom>();
        for (int k = 0; k < net.NLevels; k++)
        {
            int off = k * n;
            var spots = new List<int>();
            bool[] broken = new bool[n];
            for (int c = 0; c < n; c++)
            {
                int i = off + c;
                int q = net.Parent[i];
                if (!(net.Flow[i] > 0.0) || q < 0)
                {
                    continue;
                }
                // 싱크홀 바로 아래: 떨어지는 물이 바닥과 벽을 깎아 넓어진 자리.
                if (main[i] < 0)
                {
                    broken[c] = crossed[c];
                    if (Hashing.HashUnit(seed, StreamRoom + (16L * k), c) < p.RoomChance)
                    {
                        spots.Add(c);
                    }
                    continue;
                }
                // 파쇄대가 바뀌는 자리는 두 파쇄대가 엇갈리는 자리입니다.
                int up = main[i] - off;
                bool cross = joints is not null && joints.CorridorOf[c] >= 0
                    && ((joints.CorridorOf[q] >= 0 && joints.CorridorOf[q] != joints.CorridorOf[c])
                        || (joints.CorridorOf[up] >= 0 && joints.CorridorOf[up] != joints.CorridorOf[c]));
                broken[c] = cross || crossed[c];
                bool meets = joined[i] >= 2;
                if ((meets || broken[c]) && Hashing.HashUnit(seed, StreamRoom + (16L * k), c) < p.RoomChance)
                {
                    spots.Add(c);
                }
            }
            int[] kept = CaveNetwork.Thin(spots, graph.Pos, p.RoomSpacingM, seed, StreamRoomSize + (16L * k));
            foreach (int c in kept)
            {
                int i = off + c;
                double x = xy[i * 2];
                double y = xy[(i * 2) + 1];
                double u = Hashing.HashUnit(seed, StreamRoomSize + (16L * k) + 1, c);
                double max = broken[c] ? p.RoomWidthMaxM : Math.Min(p.RoomWidthMaxM, Math.Max(PlainRoomMaxM, p.RoomWidthMinM));
                double lo = Math.Pow(p.RoomWidthMinM, -RoomSizeExponent);
                double hi = Math.Pow(max, -RoomSizeExponent);
                double width = Math.Pow(lo - (u * (lo - hi)), -1.0 / RoomSizeExponent);
                double ux = joints is null ? 1.0 : joints.AxisX[c];
                double uy = joints is null ? 0.0 : joints.AxisY[c];
                if (Hashing.HashUnit(seed, StreamRoomSize + (16L * k) + 2, c) < 0.5)
                {
                    (ux, uy) = (-uy, ux);
                }
                double floorZ = net.AxisZ[i] - net.CellRadius[i];
                // 천장 위에 바위가 얇게 남는 방은 버티지 못하므로, 버틸 때까지 줄입니다. 그래도 얇으면 방을 두지 않습니다.
                for (; width >= p.RoomWidthMinM; width *= 0.85)
                {
                    double r = 0.5 * width;
                    double g = ground([x, x - r, x + r, x, x], [y, y, y, y - r, y + r]).Min();
                    if (g - (floorZ + Height(width)) >= RoomRoofRatio * width)
                    {
                        break;
                    }
                }
                if (width < p.RoomWidthMinM)
                {
                    continue;
                }
                double height = Height(width);
                double half = 0.5 * width;
                double length = width * RoomLengthRatio;
                // 바닥은 타원의 가운데보다 조금 아래라, 벽이 바닥에서 거의 곧게 섭니다.
                double semi = height / 1.25;
                double cz = floorZ + (0.25 * semi);
                forms.Add(new CaveForm
                {
                    Shape = CaveShapeKind.Room,
                    Opening = CaveOpening.Covered,
                    Ax = x,
                    Ay = y,
                    Az = cz,
                    Bx = x + (0.5 * length * ux),
                    By = y + (0.5 * length * uy),
                    Bz = cz,
                    WidthA = half,
                    WidthB = half,
                    HeightA = semi,
                    HeightB = semi,
                    FloorA = 0.25 * semi,
                    FloorB = 0.25 * semi,
                    Mound = 0.2 * height,
                    Rough = Math.Min(Math.Max(p.Roughness * 0.5 * half, 0.3), 2.0),
                });
                rooms.Add(new CaveRoom(x, y, floorZ, length, width, height, broken[c]));
            }
        }
        return rooms;

        static double Height(double width) => Math.Min(RoomHeightRatio * width, RoomHeightMaxM);
    }

    private static double Hermite(double a, double b, double ta, double tb, double t)
    {
        double t2 = t * t;
        double t3 = t2 * t;
        return (((2.0 * t3) - (3.0 * t2) + 1.0) * a) + ((t3 - (2.0 * t2) + t) * ta) + (((3.0 * t2) - (2.0 * t3)) * b) + ((t3 - t2) * tb);
    }

    // 앞뒤 조각의 높이 차가 같은 쪽이면 그 조화평균, 다른 쪽이면 0. 높이가 양 끝 밖으로 넘치지 않습니다.
    private static double Gentle(double before, double after) => before * after > 0.0 ? 2.0 * before * after / (before + after) : 0.0;
}
