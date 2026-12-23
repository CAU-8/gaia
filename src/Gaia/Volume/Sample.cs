using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.Geology;
using Gaia.Landscape;
using Gaia.Numerics;
using Gaia.Subsurface;

namespace Gaia.Volume;

/// <summary>기둥(수평 위치)마다 높이와 상관없는 값 (HeroVolume.columns 의 반환). (C, K)·(C, L) 은 행 우선.</summary>
public sealed class ColumnValues
{
    public required double[] ZSurface { get; init; }

    public required double[] ZMap { get; init; }

    public required double[] M { get; init; }

    public required double[] Soil { get; init; }

    public required double[] Alluvium { get; init; }

    public required double[] ZGw { get; init; }

    /// <summary>아래 지하수면 (막는 층 아래 녹는 암석의 물 높이) [m]. 동굴 안 물은 이 높이 아래입니다.</summary>
    public required double[] ZGwLower { get; init; }

    public required double[] LakeLevel { get; init; }

    public required double[] LakeDist { get; init; }

    public required double[] RiverDist { get; init; }

    public required double[] RiverHalfWidth { get; init; }

    public required double[] RiverDepth { get; init; }

    public required double[] RiverBank { get; init; }

    public required double[] RiverLevel { get; init; }

    public required double[] WaterDist { get; init; }

    public required double[] StrataBottom { get; init; }

    public required byte[] StrataRock { get; init; }
}

/// <summary>
/// evaluate 가 배열로 돌려줄 값. 요청하지 않은 값은 빈 배열로 둡니다. 요청한 값의 식과 연산 순서는 모두 계산할 때와 같습니다.
/// </summary>
[Flags]
public enum VolumeField
{
    None = 0,
    D0 = 1 << 0,
    D1 = 1 << 1,
    DCave = 1 << 2,
    D = 1 << 3,
    WaterLevel = 1 << 4,
    Material = 1 << 5,
    SolidMaterial = 1 << 6,
    Rock = 1 << 7,
    Water = 1 << 8,
    Surface = 1 << 9,
    Under = 1 << 10,
    ZGw = 1 << 11,
    All = (1 << 12) - 1,
}

/// <summary>점마다 계산의 모든 중간값 (HeroVolume.evaluate 의 반환).</summary>
public sealed class VolumeEval
{
    public required double[] D0 { get; init; }

    public required double[] D1 { get; init; }

    public required double[] DCave { get; init; }

    public required double[] D { get; init; }

    public required double[] WaterLevel { get; init; }

    public required byte[] Material { get; init; }

    public required byte[] SolidMaterial { get; init; }

    public required byte[] Rock { get; init; }

    public required bool[] Water { get; init; }

    public required double[] Surface { get; init; }

    public required bool[] Under { get; init; }

    public required double[] ZGw { get; init; }

    /// <summary>키 이름으로 배열을 꺼냅니다 (d0, d1, d_cave, d, water_level, material, solid_material, rock, water, surface, under, z_gw).</summary>
    public Array Get(string key) => key switch
    {
        "d0" => D0,
        "d1" => D1,
        "d_cave" => DCave,
        "d" => D,
        "water_level" => WaterLevel,
        "material" => Material,
        "solid_material" => SolidMaterial,
        "rock" => Rock,
        "water" => Water,
        "surface" => Surface,
        "under" => Under,
        "z_gw" => ZGw,
        _ => throw new KeyNotFoundException($"evaluate 에 '{key}' 가 없습니다"),
    };

    /// <summary><see cref="Get"/> 의 키 이름에 해당하는 <see cref="VolumeField"/>.</summary>
    public static VolumeField FieldOf(string key) => key switch
    {
        "d0" => VolumeField.D0,
        "d1" => VolumeField.D1,
        "d_cave" => VolumeField.DCave,
        "d" => VolumeField.D,
        "water_level" => VolumeField.WaterLevel,
        "material" => VolumeField.Material,
        "solid_material" => VolumeField.SolidMaterial,
        "rock" => VolumeField.Rock,
        "water" => VolumeField.Water,
        "surface" => VolumeField.Surface,
        "under" => VolumeField.Under,
        "z_gw" => VolumeField.ZGw,
        _ => throw new KeyNotFoundException($"evaluate 에 '{key}' 가 없습니다"),
    };
}

/// <summary>
/// 3D 샘플 함수 HeroVolume: 점 하나에 '땅인가, 무슨 돌인가, 물인가'를 답합니다 (src/gaia/volume/sample.py, docs/pipeline.md 10장).
/// </summary>
/// <remarks>
/// 지도는 (ny, nx) 행 우선 1차원 배열로 둡니다. math.hypot·np.hypot 은 double.Hypot 으로 옮겼습니다.
/// TODO(port): double.Hypot 은 libm hypot 과 마지막 비트가 다를 수 있습니다.
/// </remarks>
public sealed class HeroVolume
{
    public const double DetailAmplitudeM = 2.0;
    public const double DetailWavelengthM = 40.0;
    public const double WaterCalmM = 30.0;
    public const double RiverDensifyM = 1.0;
    public const double RiverSmoothKM = 0.5;
    public const double ConformCells = 0.5;
    // 상류 면적이 이보다 좁은 칸을 산비탈로 봅니다 [m²]. 1만 m² 는 25 m 칸 16개입니다. 이보다 넓으면 물길 칸으로 보고 높이를 섞지 않습니다.
    public const double HillslopeMaxAreaM2 = 1.0e4;
    public const double AlluviumClipBlendM = 1.0;
    public const double LakeWeightMin = 0.5;
    public const double EntranceOutCells = 4.0;
    // 동굴 조각을 구역에 등록할 때 조각 둘레로 잡는 여유 [m].
    public const double BucketPadM = 6.0;

    // 벽에서 이만큼 안까지의 거리를 맞게 셉니다 [m]. 동굴 메시가 벽 둘레 네 칸까지의 거리를 씁니다.
    private const double WallBandM = 4.0;

    // 벽이 울퉁불퉁한 무늬의 크기 [m]: 큰 무늬와 작은 무늬. 위아래로는 절반이라 지층을 따라 턱이 집니다 (가정).
    private const double WallWaveM = 9.0;
    private const double WallRippleM = 4.0;

    // 작은 무늬가 들고 나는 크기의 위 한계 [m]. 무늬의 폭(4 m)에 견주어 더 크면 벽이 스펀지처럼 구멍투성이가 됩니다.
    private const double WallRippleMaxM = 0.4;
    private const long StreamWall = 7291;
    public const int SurfaceFixedPointIters = 10;
    public const int SurfaceBisectIters = 48;
    public const int ChunkPoints = 1_000_000;

    // 점을 고르거나 확인하는 반복에서 덩어리 하나의 점 수.
    private const int SelectChunkPoints = 65_536;
    public const double FarM = 1.0e12;
    public const byte MaterialEmpty = 255;
    private const long StreamDetail = 7201;

    private static readonly string[] Required =
    [
        "z_m", "soil_thickness_m", "alluvium_m", "water_table_m", "water_level_m", "is_lake", "is_river",
        "river_width_m", "river_depth_m", "receiver", "cave_entrance", "drainage_area_m2", "surface_rock",
    ];

    private readonly double _amp;
    private readonly long _detailSeed;
    private KdTree? _tree;
    private double _riverReach;
    private (double X0, double Y0, double Size, int Nbx, int Nby) _bucket;
    private long[] _bStart = [];
    private long[] _bItems = [];

    public int Ny { get; }

    public int Nx { get; }

    public double Dx { get; }

    public double X0 { get; }

    public double Y0 { get; }

    public long Seed { get; }

    public double RPass { get; }

    /// <summary>물이 잘 통하는 자리와 덜 통하는 자리가 번갈아 놓이는 간격 [m] (caves.noise_wavelength_m). 통로가 굽이치는 크기를 정합니다.</summary>
    public double Wavelength { get; }

    /// <summary>통로가 가장 굵어지는, 싱크홀로 모인 빗물 넓이 [m²] (caves.full_size_area_m2).</summary>
    public double FullSizeAreaM2 { get; }

    public int NLevels { get; }

    public int NLayers { get; }

    /// <summary>칸 중심의 지표 높이 (ny·nx) [m]. 히어로 필드 z_m(흔든 격자점의 높이)을 칸 중심으로 옮긴 값입니다.</summary>
    public double[] Z { get; }

    public double[] Soil { get; }

    public double[] Alluvium { get; }

    /// <summary>
    /// 칸 중심의 맨 위 지하수면 (ny·nx) [m]. 히어로 필드 water_table_m(대표점의 값)을 칸 중심으로 옮기고, 물 칸이 아닌 칸은
    /// 칸 중심 지표 Z 를 넘지 않게 자른 값입니다 (WaterTablesAtCenters).
    /// </summary>
    public double[] ZGwMap { get; }

    /// <summary>
    /// 칸 중심의 아래 지하수면 (ny·nx) [m]. 동굴 안 물 높이입니다. ZGwMap 처럼 옮기고, 맨 위 지하수면을 넘지 않게 자릅니다.
    /// 필드가 없는 옛 묶음은 맨 위 지하수면과 같습니다.
    /// </summary>
    public double[] ZGwLowerMap { get; }

    public double[] LakeLevel { get; private set; } = [];

    public double[] LakeDist { get; private set; } = [];

    /// <summary>
    /// 동굴 층 높이 (K, ny, nx) 행 우선 (없으면 NaN). 대표점(흔들어 둔 격자점)에서 정한 값 그대로입니다. 동굴 통로가 칸의
    /// 대표점 자리를 지나므로 그 자리의 높이가 맞고, 그 자리의 3D 지표(칸 중심 높이를 보간한 값)도 대표점의 지표 높이와 거의
    /// 같습니다 (산비탈 섞기만큼 다름).
    /// </summary>
    public double[] CaveLevels { get; }

    /// <summary>층 바닥 (N, L) [m]. 대표점에서 정한 값 그대로입니다. 대표점 자리를 지나는 동굴 통로가 층리면을 찾을 때 씁니다.</summary>
    public double[] StrataBottom { get; }

    /// <summary>층 바닥 (N, L) [m] 을 칸 중심으로 옮긴 값. Columns 가 칸 사이를 보간할 때 씁니다 (StrataAtCenters).</summary>
    public double[] StrataBottomCenter { get; }

    public byte[] StrataRock { get; }

    public double[] RiverPts { get; private set; } = [];

    public double[] RiverHw { get; private set; } = [];

    public double[] RiverDepthArr { get; private set; } = [];

    public double[] RiverZq { get; private set; } = [];

    public double[] RiverLevelArr { get; private set; } = [];

    public bool[] RiverConn { get; private set; } = [];

    /// <summary>동굴 통로 그물 (싱크홀에서 샘까지의 물길).</summary>
    public CaveNetwork Network { get; private set; } = null!;

    /// <summary>동굴 조각의 모양 (E,): 층 통로와 수직굴, 방, 입구 굴, 강둑의 샘, 용암 동굴, 틈 동굴의 차례.</summary>
    public CaveForm[] Forms { get; private set; } = [];

    /// <summary>조각의 한쪽 끝 (E, 3) [m]. Forms 와 같은 순서.</summary>
    public double[] CapA { get; private set; } = [];

    /// <summary>조각의 다른 쪽 끝 (E, 3) [m].</summary>
    public double[] CapB { get; private set; } = [];

    /// <summary>조각의 폭 절반 (E,) [m] (양 끝 가운데 넓은 쪽).</summary>
    public double[] CapR { get; private set; } = [];

    /// <summary>조각이 용암 동굴이면 참 (E,).</summary>
    public bool[] CapLava { get; private set; } = [];

    /// <summary>동굴의 방.</summary>
    public List<CaveRoom> Rooms { get; private set; } = [];

    /// <summary>(N,) 칸에 가운데가 놓인 방 가운데 가장 넓은 것의 폭 [m]. 방이 없는 칸은 0.</summary>
    public double[] RoomWidthMap()
    {
        double[] o = new double[Ny * Nx];
        foreach (CaveRoom q in Rooms)
        {
            int j = Math.Clamp((int)Math.Floor((Y0 - q.Y) / Dx), 0, Ny - 1);
            int i = Math.Clamp((int)Math.Floor((q.X - X0) / Dx), 0, Nx - 1);
            o[(j * Nx) + i] = Math.Max(o[(j * Nx) + i], q.WidthM);
        }
        return o;
    }

    /// <summary>틈 동굴 (설정에서 끄면 null).</summary>
    public Fissures? FissureCaves { get; private set; }

    /// <summary>골짜기 벽에 열린 용암 동굴 어귀의 조각 번호.</summary>
    public int[] LavaMouthCapsules { get; private set; } = [];

    /// <summary>용암 동굴의 길이 [m] 와 천창의 수.</summary>
    public double LavaTubeM { get; private set; }

    public int NSkylights { get; private set; }

    /// <summary>용암 동굴의 어귀와 천창이 있는 칸 번호 (작은 순서).</summary>
    public int[] LavaOpeningCells { get; private set; } = [];

    /// <summary>입구 굴인 조각의 번호. 조각의 A 끝이 샘 칸(통로가 시작하는 자리), B 끝이 산비탈 밖입니다.</summary>
    public int[] EntranceCapsules { get; private set; } = [];

    public int NCapsules => Forms.Length;

    /// <summary>
    /// 걸어 들어갈 수 있는 입구의 조각 번호 (작은 순서): 입구 굴·강둑의 샘 굴·용암 동굴 어귀 가운데 <see cref="OpensToWalker"/> 를 만족하는 것.
    /// </summary>
    public int[] WalkInCapsules { get; private set; } = [];

    /// <summary>걸어 들어갈 수 있는 입구가 있는 칸 (N,). 굴의 가운데 점이 놓인 칸을 셉니다.</summary>
    public bool[] WalkInCells { get; private set; } = [];

    /// <summary>싱크홀마다 그 둘레의 그릇 모양으로 꺼진 땅(돌리네)의 반지름 [m]. Network.Sinks 와 같은 순서. 0 이면 꺼뜨리지 않습니다.</summary>
    public double[] DolineRadius { get; private set; } = [];

    /// <summary>싱크홀마다 꺼진 땅의 가장 깊은 곳(가운데)의 깊이 [m]. Network.Sinks 와 같은 순서.</summary>
    public double[] DolineDepth { get; private set; } = [];

    // 히어로 칸마다 그 칸에 걸치는 꺼진 땅의 싱크홀 순번 (없으면 −1), 그리고 싱크홀마다 그 가운데의 x, y [m].
    private int[] _dolineOf = [];
    private double[] _sinkX = [];
    private double[] _sinkY = [];

    /// <summary>(N,) 칸마다 그 칸에서 하류로 나가는 층 통로의 길이 [m].</summary>
    public double[] PassageM { get; private set; } = [];

    /// <summary>통로가 닿아 강둑에 열린 샘 수 (아래층).</summary>
    public int NBankSprings { get; private set; }

    /// <summary>히어로 묶음의 입구 후보 수 (동굴 층마다 따로 셈).</summary>
    public long NEntranceCandidates { get; private set; }

    /// <summary>산비탈 밖으로 열리지 않아 파지 않은 입구 후보 수.</summary>
    public long NUnopened { get; private set; }

    /// <summary>산비탈 밖으로는 열리지만 싱크홀에서 온 통로가 닿지 않아 파지 않은 입구 후보 수.</summary>
    public long NNoPassage { get; private set; }

    private static long SubSeed(long seed, long stream, long k = 0) => (long)(Hashing.Hash3(seed, stream, k) >> 1);

    /// <summary>[0, 1] 로 자른 smoothstep.</summary>
    public static double Smoothstep01(double t)
    {
        t = NpMath.Clip(t, 0.0, 1.0);
        return t * t * (3.0 - (2.0 * t));
    }

    private static double Smax(double a, double b, double k)
    {
        double h = NpMath.PyMax(k - Math.Abs(a - b), 0.0) / k;
        return NpMath.PyMax(a, b) + (h * h * k * 0.25);
    }

    /// <summary>히어로 지도로 3D 샘플 함수를 만듭니다. detailAmplitudeM: 지표 노이즈 진폭 A_d [m].</summary>
    public HeroVolume(HeroState heroState, Config cfg, double detailAmplitudeM = DetailAmplitudeM)
    {
        CellGraph graph = heroState.Graph;
        FieldSet fields = heroState.Fields;
        LayerColumns columns = heroState.Columns;
        if (graph.Kind != "flat")
        {
            throw new ArgumentException("HeroVolume 은 평면 히어로 그래프에서만 만듭니다");
        }
        var missing = Required.Where(k => !fields.Contains(k)).ToList();
        if (missing.Count > 0)
        {
            throw new ArgumentException($"hero_state.fields 에 필요한 필드가 없습니다: {Pipeline.PyListRepr(missing)}");
        }
        if (!(double.IsFinite(detailAmplitudeM) && detailAmplitudeM >= 0))
        {
            throw new ArgumentException($"detail_amplitude_m 은 0 이상이어야 합니다: {detailAmplitudeM}");
        }
        Ny = (int)graph.Shape[0];
        Nx = (int)graph.Shape[1];
        int n = Ny * Nx;
        Dx = graph.Spacing;
        (X0, Y0) = graph.Origin;
        Seed = cfg.I("planet.seed");
        _amp = detailAmplitudeM;
        RPass = cfg.F("caves.passage_radius_m");
        Wavelength = cfg.F("caves.noise_wavelength_m");
        FullSizeAreaM2 = cfg.F("caves.full_size_area_m2");
        if (!(RPass > 0.0 && Wavelength > 0.0 && FullSizeAreaM2 > 0.0))
        {
            throw new ArgumentException(
                "caves 설정은 passage_radius_m > 0, noise_wavelength_m > 0, full_size_area_m2 > 0 이어야 합니다. "
                + $"받은 값: {RPass}, {Wavelength}, {FullSizeAreaM2}");
        }
        NLevels = (int)cfg.I("caves.levels");
        if (NLevels < 1)
        {
            throw new ArgumentException($"caves.levels 는 1 이상이어야 합니다: {NLevels}");
        }
        double[] Img(string name)
        {
            Array a = fields[name];
            if (a.Length != n)
            {
                throw new ArgumentException($"fields['{name}'] 의 길이가 칸 수 {n} 와 다릅니다");
            }
            // float[] 는 ToFloat64 가 이미 새 배열로 넓히므로 한 번만 복사합니다.
            return a is double[] d ? (double[])d.Clone() : FieldSet.ToFloat64(a);
        }
        bool[] ImgB(string name) => (bool[])FieldSet.CastTo(fields[name], typeof(bool));
        double[] zNode = Img("z_m");
        if (zNode.Any(v => !double.IsFinite(v)))
        {
            throw new ArgumentException("z_m 에 NaN 이나 inf 가 있습니다");
        }
        // z_m 은 흔들어 둔 격자점의 높이입니다. 아래 계산은 값이 칸 정중앙에 있다고 보고 그 사이를 이으므로,
        // 먼저 칸 중심의 높이로 옮깁니다 (NodeResample). 물 칸은 수면·강바닥이 그 칸의 z 를 기준으로 하므로 그대로 둡니다.
        // 물 칸 = 강 + 호수 + 바다. 강 칸 배열에 바로 더하면 히어로 필드가 바뀌므로 새 배열에 담습니다.
        bool[] riverCell = ImgB("is_river");
        bool[] water = new bool[n];
        bool[] lakeCell = ImgB("is_lake");
        bool[] oceanCell = fields.Contains("is_ocean") ? ImgB("is_ocean") : new bool[n];
        for (int c = 0; c < n; c++)
        {
            water[c] = riverCell[c] || lakeCell[c] || oceanCell[c];
        }
        double[] zCenter = NodeResample.ToCellCenters(graph, zNode, water);
        // 산비탈 칸의 울퉁불퉁함을 줄입니다 (보기용, 설정 detail.hillslope_smooth_passes). 물 칸과, 상류 면적이
        // HillslopeMaxAreaM2 이상인 물길 칸은 그대로 둡니다. 키가 없는 설정(이 키가 생기기 전의 히어로 묶음)은 0 번으로 봅니다.
        int smoothPasses = cfg.Contains("detail") && cfg.Sec("detail").Contains("hillslope_smooth_passes")
            ? (int)cfg.I("detail.hillslope_smooth_passes")
            : 0;
        if (smoothPasses > 0 && fields.Contains("drainage_area_m2"))
        {
            double[] area = Img("drainage_area_m2");
            bool[] fixedCell = new bool[n];
            for (int c = 0; c < n; c++)
            {
                fixedCell[c] = water[c] || !(area[c] < HillslopeMaxAreaM2);
            }
            zCenter = NodeResample.SmoothHillslopes(Ny, Nx, zCenter, fixedCell, smoothPasses);
        }
        Z = zCenter;
        Soil = Array.ConvertAll(Img("soil_thickness_m"), NpMath.NanToNum);
        Alluvium = Array.ConvertAll(Img("alluvium_m"), NpMath.NanToNum);
        // 지하수면도 대표점에서 정한 높이라 지표처럼 칸 중심으로 옮깁니다. 옮기지 않으면 가파른 땅에서 지하수면이 옮긴 지표를
        // 칸 하나의 높이 차만큼 넘나듭니다 (물이 스며 나오는 칸에서는 대표점의 지표와 같은 높이라, 대표점이 칸 중심보다 비탈
        // 위쪽에 있으면 칸 중심의 지표보다 높아집니다). 값이 없는 칸은 대표점의 지표 높이로 둡니다.
        (ZGwMap, ZGwLowerMap) = WaterTablesAtCenters(graph, Img, fields.Contains("water_table_lower_m"), zNode, water, Z);
        double[] level = Img("water_level_m");
        bool[] isLake = ImgB("is_lake");
        bool[] isOcean = fields.Contains("is_ocean") ? ImgB("is_ocean") : new bool[n];
        bool[] body = new bool[n];
        for (int c = 0; c < n; c++)
        {
            body[c] = isLake[c] || isOcean[c];
        }
        BuildLakes(level, body);
        CaveLevels = new double[NLevels * n];
        for (int k = 0; k < NLevels; k++)
        {
            string name = $"cave_level_{k}_m";
            double[] lv = fields.Contains(name) ? Img(name) : Enumerable.Repeat(NpMath.NaN, n).ToArray();
            Array.Copy(lv, 0, CaveLevels, k * n, n);
        }
        if (columns.NCells != n)
        {
            throw new ArgumentException($"columns 의 칸 수 {columns.NCells} 가 {n} 와 다릅니다");
        }
        NLayers = columns.NLayers;
        StrataBottom = columns.Bottom;
        StrataRock = columns.Rock;
        StrataBottomCenter = fields.Contains(LavaFields.BaseField)
            ? StrataUnderLavaAtCenters(graph, StrataBottom, StrataRock, NLayers)
            : StrataAtCenters(graph, StrataBottom, StrataRock, NLayers);
        _detailSeed = SubSeed(Seed, StreamDetail);
        BuildRivers(heroState.Rivers, fields, Img, ImgB, graph.Pos, cfg);
        BuildCaveNetwork(fields, graph, columns.Bottom, heroState.Diag, cfg);
    }

    /// <summary>
    /// 지하수면을 칸 중심으로 옮길 때 믿는 가장 가파른 기울기 [m/m] (NodeResample.SurfaceToCellCenters 의 maxSlope).
    /// 이보다 가파르게 나오는 칸은 지하수면이 계단처럼 끊긴 자리로 보고 대표점의 값을 그대로 씁니다. laptop 시드 0 히어로에서
    /// 지표 기울기는 칸의 99.9% 가 1.2 이하이고, 지하수면 기울기는 칸의 99% 가 1.34 이하입니다 (2026-11-26).
    /// </summary>
    public const double WaterTableMaxSlope = 1.5;

    // 두 기둥의 층 두께가 같다고 보는 차이 [m]. 히어로 묶음은 층 바닥을 float32 로 저장하므로, 다시 읽은 층 바닥은 높이 1만 m
    // 안팎에서 1 mm 단위로 반올림되어 있습니다. 같은 지질 템플릿의 두께는 그만큼만 다르고, 다른 템플릿은 수백 m 다릅니다.
    private const double ColumnThicknessTolM = 0.01;

    /// <summary>
    /// 맨 위와 아래 지하수면 (ny·nx) [m] 을 대표점의 값에서 칸 중심의 값으로 옮깁니다 (NodeResample.SurfaceToCellCenters).
    /// 물 칸(water)은 수면 그대로 둡니다. 옮긴 뒤 물 칸이 아닌 칸의 맨 위 지하수면은 칸 중심 지표 zCenter 를 넘지 않게, 아래
    /// 지하수면은 맨 위 지하수면을 넘지 않게 자릅니다. 대표점에서 지키던 규칙(지하수면 ≤ 지표, 아래 ≤ 맨 위, 8.3)을 칸 중심에서도
    /// 지키기 위해서입니다. 값이 없는 칸(NaN)은 대표점의 지표 높이 zNode 로 둡니다.
    /// </summary>
    private static (double[] Upper, double[] Lower) WaterTablesAtCenters(
        CellGraph graph, Func<string, double[]> img, bool hasLower, double[] zNode, bool[] water, double[] zCenter)
    {
        int n = zNode.Length;
        double[] upperNode = img("water_table_m");
        for (int c = 0; c < n; c++)
        {
            if (!double.IsFinite(upperNode[c]))
            {
                upperNode[c] = zNode[c];
            }
        }
        double[] lowerNode = hasLower ? img("water_table_lower_m") : (double[])upperNode.Clone();
        for (int c = 0; c < n; c++)
        {
            if (!double.IsFinite(lowerNode[c]))
            {
                lowerNode[c] = upperNode[c];
            }
        }
        double[] upper = NodeResample.SurfaceToCellCenters(graph, upperNode, water, maxSlope: WaterTableMaxSlope);
        double[] lower = NodeResample.SurfaceToCellCenters(graph, lowerNode, water, maxSlope: WaterTableMaxSlope);
        for (int c = 0; c < n; c++)
        {
            if (!water[c])
            {
                upper[c] = Math.Min(upper[c], zCenter[c]);
            }
            lower[c] = Math.Min(lower[c], upper[c]);
        }
        return (upper, lower);
    }

    /// <summary>
    /// 층 바닥 (N, L) [m] 을 대표점의 값에서 칸 중심의 값으로 옮깁니다. 옮기지 않고 Columns 가 칸 정중앙의 값처럼 보간하면,
    /// 기운 지층의 경계가 칸 크기만큼 톱니처럼 꺾입니다. 한 기둥의 층들은 같은 두께로 겹쳐 있어(층 바닥 = 맨 위 높이 − 템플릿이
    /// 정한 깊이) 모든 층 바닥이 같은 기울기로 기웁니다. 그래서 옮길 양을 맨 위 층 바닥으로 한 번 구해 모든 층에 똑같이 더하고,
    /// 층 두께는 그대로 둡니다. 지층 순서나 층 두께가 다른 이웃(다른 지질 템플릿)의 층 바닥은 다른 면이라 기울기 계산에 쓰지 않습니다.
    /// 예: 동쪽으로 0.5 기운 지층에서 대표점이 칸 중심보다 동쪽으로 10 m 가 있으면, 칸 중심의 모든 층 바닥은 5 m 낮습니다.
    /// </summary>
    internal static double[] StrataAtCenters(CellGraph graph, double[] bottom, byte[] rock, int nL) =>
        StrataAtCenters(graph, bottom, rock, nL, reference: 0, cap: null);

    // reference: 기울기를 재는 층. cap: (N,) 위를 덮은 용암층의 바닥 [m] 또는 null. 용암층에 잘린 층의 두께는 견주지 않습니다.
    private static double[] StrataAtCenters(CellGraph graph, double[] bottom, byte[] rock, int nL, int reference, double[]? cap)
    {
        if (nL == 0)
        {
            return bottom;
        }
        int n = bottom.Length / nL;
        double[] top = new double[n];
        for (int c = 0; c < n; c++)
        {
            top[c] = bottom[(c * nL) + reference];
        }
        double[] moved = NodeResample.SurfaceToCellCenters(graph, top, sameSurface: SameColumn);
        double[] output = (double[])bottom.Clone();
        for (int c = 0; c < n; c++)
        {
            double shift = moved[c] - top[c];
            if (shift != 0.0)
            {
                for (int i = 0; i < nL; i++)
                {
                    output[(c * nL) + i] += shift;
                }
            }
        }
        return output;

        // 두 기둥이 같은 지층 순서(층마다 같은 암석)이고 층 두께도 같은지.
        bool SameColumn(int a, int b)
        {
            for (int i = 0; i <= nL; i++)
            {
                if (rock[(a * (nL + 1)) + i] != rock[(b * (nL + 1)) + i])
                {
                    return false;
                }
            }
            for (int i = 0; i < nL; i++)
            {
                if (cap is not null && (bottom[(a * nL) + i] >= cap[a] || bottom[(b * nL) + i] >= cap[b]))
                {
                    continue;
                }
                double ta = bottom[(a * nL) + i] - bottom[(a * nL) + reference];
                double tb = bottom[(b * nL) + i] - bottom[(b * nL) + reference];
                if (!(Math.Abs(ta - tb) <= ColumnThicknessTolM))
                {
                    return false;
                }
            }
            return true;
        }
    }

    /// <summary>
    /// 맨 위에 용암층(5.4)이 있는 층 바닥을 칸 중심의 값으로 옮깁니다. 용암층의 바닥은 아래의 지층과 따로 기울어 있으므로,
    /// 용암층과 나머지 지층을 저마다의 기울기로 옮깁니다. 옮긴 뒤에도 아래 지층이 용암층 바닥보다 높아지지 않게 합니다.
    /// </summary>
    internal static double[] StrataUnderLavaAtCenters(CellGraph graph, double[] bottom, byte[] rock, int nL)
    {
        int n = bottom.Length / nL;
        double[] lava = new double[n];
        double[] below = new double[n * (nL - 1)];
        byte[] belowRock = new byte[n * nL];
        for (int c = 0; c < n; c++)
        {
            lava[c] = bottom[c * nL];
            Array.Copy(bottom, (c * nL) + 1, below, c * (nL - 1), nL - 1);
            Array.Copy(rock, (c * (nL + 1)) + 1, belowRock, c * nL, nL);
        }
        // 위쪽 층은 용암층에 잘린 곳이 있으므로 가장 아래 층의 기울기를 씁니다.
        below = StrataAtCenters(graph, below, belowRock, nL - 1, reference: nL - 2, cap: lava);
        lava = NodeResample.SurfaceToCellCenters(graph, lava);
        double[] output = new double[bottom.Length];
        for (int c = 0; c < n; c++)
        {
            output[c * nL] = lava[c];
            for (int i = 1; i < nL; i++)
            {
                output[(c * nL) + i] = Math.Min(below[(c * (nL - 1)) + i - 1], lava[c]);
            }
        }
        return output;
    }

    /// <summary>꺼진 땅의 반지름 아래 한계 [m]. 2 m 지표에서 그릇 모양이 보이려면 지름이 칸 여러 개여야 합니다.</summary>
    public const double DolineRadiusMinM = 15.0;

    /// <summary>꺼진 땅의 깊이는 지표에서 가장 얕은 동굴 층까지 깊이의 이 몫을 넘지 않습니다. 바닥이 동굴 천장을 뚫지 않게 합니다.</summary>
    public const double DolineMaxDepthShare = 0.5;

    /// <summary>꺼진 땅의 반지름은 싱크홀 사이 최소 거리의 이 몫을 넘지 않습니다. 그릇끼리 겹치지 않게 합니다.</summary>
    public const double DolineMaxSpacingShare = 0.45;

    /// <summary>
    /// 싱크홀 둘레의 땅을 그릇 모양으로 꺼뜨릴 크기를 정합니다 (돌리네). 석회암 땅에서는 빗물이 구멍으로 빠지며 둘레의 암석을
    /// 녹여, 구멍 둘레가 그릇처럼 꺼집니다. 바닥에 구멍이 있어 물은 고이지 않습니다.
    /// 반지름 = radiusMaxM × sqrt(싱크홀로 모인 넓이 ÷ FullSizeAreaM2) 를 DolineRadiusMinM 과 radiusMaxM 사이로 자른 값,
    /// 깊이 = depthRatio × 지름. 보기용입니다: 3D 샘플 함수의 지표만 낮추고 히어로 묶음의 z_m 은 바꾸지 않습니다.
    /// </summary>
    private void BuildDolines(
        CellGraph graph, double[] areaM2, double sinkSpacingM, double radiusMaxM, double depthRatio, double maxSlope, double[]? slope)
    {
        int n = Ny * Nx;
        int[] sinks = Network.Sinks;
        DolineRadius = new double[sinks.Length];
        DolineDepth = new double[sinks.Length];
        _dolineOf = [];
        if (!(radiusMaxM >= 0.0 && depthRatio >= 0.0))
        {
            throw new ArgumentException(
                $"caves.doline_radius_m ≥ 0, caves.doline_depth_ratio ≥ 0 이어야 합니다. 받은 값: {radiusMaxM}, {depthRatio}");
        }
        if (!(radiusMaxM > 0.0 && depthRatio > 0.0 && sinkSpacingM > 0.0) || sinks.Length == 0)
        {
            return;
        }
        _dolineOf = new int[n];
        Array.Fill(_dolineOf, -1);
        double[] pos = graph.Pos;
        _sinkX = new double[sinks.Length];
        _sinkY = new double[sinks.Length];
        for (int i = 0; i < sinks.Length; i++)
        {
            int s = sinks[i];
            _sinkX[i] = pos[s * 3];
            _sinkY[i] = pos[(s * 3) + 1];
            double toCave = double.PositiveInfinity;
            for (int k = 0; k < NLevels; k++)
            {
                double lv = CaveLevels[(k * n) + s];
                if (double.IsFinite(lv))
                {
                    toCave = Math.Min(toCave, Z[s] - lv);
                }
            }
            (double radius, double depth) = DolineSize(areaM2[s], FullSizeAreaM2, radiusMaxM, depthRatio, sinkSpacingM, toCave);
            if (!(depth > 0.0))
            {
                continue;
            }
            // 가파른 땅에는 그릇이 생기지 않습니다: 그릇 넓이 안의 평균 경사가 maxSlope 를 넘으면 구멍만 둡니다.
            if (slope is not null && double.IsFinite(maxSlope) && MeanSlopeAround(slope, pos[s * 3], pos[(s * 3) + 1], radius) > maxSlope)
            {
                NSteepSinks++;
                continue;
            }
            DolineRadius[i] = radius;
            DolineDepth[i] = depth;
            // 그릇이 걸칠 수 있는 칸에 이 싱크홀의 순번을 적습니다. 두 그릇이 한 칸에 걸치면 가운데가 더 가까운 쪽을 남깁니다.
            double sx = pos[s * 3];
            double sy = pos[(s * 3) + 1];
            int reach = (int)Math.Ceiling(radius / Dx) + 1;
            int si = (int)Math.Floor((sx - X0) / Dx);
            int sj = (int)Math.Floor((Y0 - sy) / Dx);
            for (int jj = Math.Max(sj - reach, 0); jj <= Math.Min(sj + reach, Ny - 1); jj++)
            {
                for (int ii = Math.Max(si - reach, 0); ii <= Math.Min(si + reach, Nx - 1); ii++)
                {
                    int c = (jj * Nx) + ii;
                    int other = _dolineOf[c];
                    if (other >= 0)
                    {
                        double cx = X0 + ((ii + 0.5) * Dx);
                        double cy = Y0 - ((jj + 0.5) * Dx);
                        double dNew = double.Hypot(cx - sx, cy - sy);
                        double dOld = double.Hypot(cx - pos[sinks[other] * 3], cy - pos[(sinks[other] * 3) + 1]);
                        if (dOld <= dNew)
                        {
                            continue;
                        }
                    }
                    _dolineOf[c] = i;
                }
            }
        }
    }

    /// <summary>석회암 평지에 흩어진 꺼진 땅. 설정이나 필드가 없으면 null.</summary>
    public DolineField? Dolines { get; private set; }

    // 싱크홀과 상관없이 완만한 석회암 땅에 흩어진 꺼진 땅을 놓습니다 (DolineField).
    private void BuildDolineField(Config cfg, FieldSet fields, bool[] soluble)
    {
        Dolines = null;
        DolineFieldSettings? st = DolineFieldSettings.FromConfig(cfg);
        if (st is null || !fields.Contains("slope") || !fields.Contains("runoff_m_per_yr") || !fields.Contains("water_table_lower_m"))
        {
            return;
        }
        int n = Ny * Nx;
        double[] slope = fields.GetFloat64("slope");
        double[] table = fields.GetFloat64("water_table_lower_m");
        double[] ground = fields.GetFloat64("z_m");
        double[] vadose = new double[n];
        double[] room = new double[n];
        for (int c = 0; c < n; c++)
        {
            vadose[c] = double.IsFinite(table[c]) ? ground[c] - table[c] : 0.0;
            room[c] = vadose[c];
            for (int k = 0; k < NLevels; k++)
            {
                double lv = CaveLevels[(k * n) + c];
                room[c] = double.IsFinite(lv) ? Math.Min(room[c], ground[c] - lv) : room[c];
            }
        }
        Dolines = DolineField.Build(
            Ny, Nx, Dx, X0, Y0, soluble, (x, y, r) => MeanSlopeAround(slope, x, y, r), fields.GetFloat64("runoff_m_per_yr"), vadose, room, st, Seed);
    }

    /// <summary>싱크홀 가운데, 둘레 땅이 가팔라 그릇 모양으로 꺼뜨리지 않은 것의 수.</summary>
    public int NSteepSinks { get; private set; }

    /// <summary>점 (x, y) 에서 반지름 radiusM 안에 가운데가 드는 칸들의 경사 평균 [m/m]. 그런 칸이 없으면 그 점이 든 칸의 경사.</summary>
    private double MeanSlopeAround(double[] slope, double x, double y, double radiusM)
    {
        int ci = Math.Clamp((int)Math.Floor((x - X0) / Dx), 0, Nx - 1);
        int cj = Math.Clamp((int)Math.Floor((Y0 - y) / Dx), 0, Ny - 1);
        int reach = (int)Math.Ceiling(radiusM / Dx);
        double sum = 0.0;
        int count = 0;
        for (int jj = Math.Max(cj - reach, 0); jj <= Math.Min(cj + reach, Ny - 1); jj++)
        {
            for (int ii = Math.Max(ci - reach, 0); ii <= Math.Min(ci + reach, Nx - 1); ii++)
            {
                double ex = X0 + ((ii + 0.5) * Dx) - x;
                double ey = Y0 - ((jj + 0.5) * Dx) - y;
                if ((ex * ex) + (ey * ey) <= radiusM * radiusM)
                {
                    sum += slope[(jj * Nx) + ii];
                    count++;
                }
            }
        }
        return count > 0 ? sum / count : slope[(cj * Nx) + ci];
    }

    /// <summary>
    /// 점 (x, y) 에서 싱크홀 둘레의 꺼진 땅이 지표를 낮추는 깊이 [m]. 가운데에서 DolineDepth, 가장자리(반지름)에서 0 이고
    /// 그 사이는 깊이 × (1 − (거리 ÷ 반지름)²)² 입니다. 가운데와 가장자리에서 기울기가 0 이라 지표가 매끄럽게 이어집니다.
    /// </summary>
    public double DolineDepthAt(double x, double y)
    {
        if (_dolineOf.Length == 0)
        {
            return 0.0;
        }
        int ii = (int)Math.Floor((x - X0) / Dx);
        int jj = (int)Math.Floor((Y0 - y) / Dx);
        if (ii < 0 || ii >= Nx || jj < 0 || jj >= Ny)
        {
            return 0.0;
        }
        int i = _dolineOf[(jj * Nx) + ii];
        if (i < 0)
        {
            return 0.0;
        }
        return DolineProfile(DolineDepth[i], DolineRadius[i], double.Hypot(x - _sinkX[i], y - _sinkY[i]));
    }

    /// <summary>
    /// 꺼진 땅 하나의 반지름과 가운데 깊이 [m] 를 정합니다. areaM2: 싱크홀로 빗물이 모이는 넓이, depthToCaveM: 지표에서 가장 얕은
    /// 동굴 층까지의 깊이. 반지름은 radiusMaxM × sqrt(areaM2 ÷ fullSizeAreaM2) 를 DolineRadiusMinM 과 radiusMaxM 사이로 자른 뒤
    /// 싱크홀 사이 최소 거리의 DolineMaxSpacingShare 배를 넘지 않게 합니다. 깊이는 depthRatio × 지름이고, 동굴 층까지 깊이의
    /// DolineMaxDepthShare 배를 넘지 않습니다. 꺼뜨릴 수 없으면 (0, 0).
    /// </summary>
    public static (double RadiusM, double DepthM) DolineSize(
        double areaM2, double fullSizeAreaM2, double radiusMaxM, double depthRatio, double sinkSpacingM, double depthToCaveM)
    {
        if (!(radiusMaxM > 0.0 && depthRatio > 0.0 && sinkSpacingM > 0.0 && fullSizeAreaM2 > 0.0))
        {
            return (0.0, 0.0);
        }
        double radius = radiusMaxM * Math.Sqrt(Math.Max(areaM2, 0.0) / fullSizeAreaM2);
        radius = Math.Min(Math.Max(radius, Math.Min(DolineRadiusMinM, radiusMaxM)), radiusMaxM);
        radius = Math.Min(radius, DolineMaxSpacingShare * sinkSpacingM);
        double depth = Math.Min(depthRatio * 2.0 * radius, DolineMaxDepthShare * Math.Max(depthToCaveM, 0.0));
        return depth > 0.0 && double.IsFinite(depth) ? (radius, depth) : (0.0, 0.0);
    }

    /// <summary>
    /// 꺼진 땅의 단면: 가운데에서 distM 떨어진 곳을 낮추는 깊이 [m] = depthM × (1 − (distM ÷ radiusM)²)².
    /// 가운데에서 depthM, 반지름 밖에서 0 입니다.
    /// </summary>
    public static double DolineProfile(double depthM, double radiusM, double distM)
    {
        if (!(radiusM > 0.0) || distM >= radiusM)
        {
            return 0.0;
        }
        double u = 1.0 - ((distM * distM) / (radiusM * radiusM));
        return depthM * u * u;
    }

    /// <summary>히어로 영역 (x_min, x_max, y_min, y_max) [m].</summary>
    public (double XMin, double XMax, double YMin, double YMax) Extent => (X0, X0 + (Nx * Dx), Y0 - (Ny * Dx), Y0);

    /// <summary>칸 중심 (흔들지 않은) x, y [m] (cell_centers).</summary>
    public (double[] X, double[] Y) CellCenters()
    {
        int n = Ny * Nx;
        double[] x = new double[n];
        double[] y = new double[n];
        for (int c = 0; c < n; c++)
        {
            int jj = c / Nx;
            int ii = c % Nx;
            x[c] = X0 + ((ii + 0.5) * Dx);
            y[c] = Y0 - ((jj + 0.5) * Dx);
        }
        return (x, y);
    }

    private static double Fmax(double a, double b) => double.IsNaN(a) ? b : double.IsNaN(b) ? a : Math.Max(a, b);

    private void BuildLakes(double[] level, bool[] isBody)
    {
        int ny = Ny;
        int nx = Nx;
        int n = ny * nx;
        double[] lake = new double[n];
        for (int c = 0; c < n; c++)
        {
            lake[c] = isBody[c] && double.IsFinite(level[c]) ? level[c] : NpMath.NaN;
        }
        double[] dil = (double[])lake.Clone();
        for (int dj = -1; dj <= 1; dj++)
        {
            for (int di = -1; di <= 1; di++)
            {
                if (dj == 0 && di == 0)
                {
                    continue;
                }
                for (int j = 0; j < ny; j++)
                {
                    for (int i = 0; i < nx; i++)
                    {
                        int c = (j * nx) + i;
                        if (!double.IsNaN(lake[c]))
                        {
                            continue;
                        }
                        int j2 = j + dj;
                        int i2 = i + di;
                        double nb = j2 >= 0 && j2 < ny && i2 >= 0 && i2 < nx ? lake[(j2 * nx) + i2] : NpMath.NaN;
                        dil[c] = Fmax(dil[c], nb);
                    }
                }
            }
        }
        LakeLevel = dil;
        if (Array.IndexOf(isBody, true) >= 0)
        {
            bool[] notBody = Array.ConvertAll(isBody, b => !b);
            double[] dist = SciPy.DistanceTransformEdt(notBody, ny, nx);
            LakeDist = Array.ConvertAll(dist, d => Math.Max((d * Dx) - (0.5 * Dx), 0.0));
        }
        else
        {
            LakeDist = Enumerable.Repeat(FarM, n).ToArray();
        }
    }

    /// <summary>centripetal Catmull-Rom (α = 0.5) 으로 제어점을 지나는 곡선 (catmull_rom_centripetal). ctrl·points 는 (n, 2).</summary>
    public static (double[] Points, double[] Span) CatmullRomCentripetal(double[] ctrl, double stepM)
    {
        int n = ctrl.Length / 2;
        if (ctrl.Length % 2 != 0 || n < 1)
        {
            throw new ArgumentException("ctrl 은 (n ≥ 1, 2) 배열이어야 합니다");
        }
        if (!(stepM > 0))
        {
            throw new ArgumentException($"step_m 은 0 보다 커야 합니다: {stepM}");
        }
        if (n == 1)
        {
            return ((double[])ctrl.Clone(), [0.0]);
        }
        double[] ext = new double[(n + 2) * 2];
        ext[0] = (2.0 * ctrl[0]) - ctrl[2];
        ext[1] = (2.0 * ctrl[1]) - ctrl[3];
        Array.Copy(ctrl, 0, ext, 2, n * 2);
        ext[(n + 1) * 2] = (2.0 * ctrl[(n - 1) * 2]) - ctrl[(n - 2) * 2];
        ext[((n + 1) * 2) + 1] = (2.0 * ctrl[((n - 1) * 2) + 1]) - ctrl[((n - 2) * 2) + 1];
        int ns = n - 1;
        const double eps = 1e-9;
        double Norm(int a, int b)
        {
            double dx = ext[b * 2] - ext[a * 2];
            double dy = ext[(b * 2) + 1] - ext[(a * 2) + 1];
            return Math.Sqrt((dx * dx) + (dy * dy));
        }
        double Knot(int a, int b) => Math.Max(NpMath.Power(Norm(a, b), 0.5), eps);
        var pts = new List<double>();
        var span = new List<double>();
        for (int sIdx = 0; sIdx < ns; sIdx++)
        {
            // p0 = ext[s], p1 = ext[s+1], p2 = ext[s+2], p3 = ext[s+3]
            double segLen = Norm(sIdx + 1, sIdx + 2);
            long count = Math.Max((long)Math.Ceiling(segLen / stepM), 1);
            double t0 = 0.0;
            double t1 = t0 + Knot(sIdx, sIdx + 1);
            double t2 = t1 + Knot(sIdx + 1, sIdx + 2);
            double t3 = t2 + Knot(sIdx + 2, sIdx + 3);
            for (long kk = 0; kk < count; kk++)
            {
                double local = (double)kk / count;
                double tt = t1 + (local * (t2 - t1));
                for (int ax = 0; ax < 2; ax++)
                {
                    double p0 = ext[(sIdx * 2) + ax];
                    double p1 = ext[((sIdx + 1) * 2) + ax];
                    double p2 = ext[((sIdx + 2) * 2) + ax];
                    double p3 = ext[((sIdx + 3) * 2) + ax];
                    double a1 = ((t1 - tt) / (t1 - t0) * p0) + ((tt - t0) / (t1 - t0) * p1);
                    double a2 = ((t2 - tt) / (t2 - t1) * p1) + ((tt - t1) / (t2 - t1) * p2);
                    double a3 = ((t3 - tt) / (t3 - t2) * p2) + ((tt - t2) / (t3 - t2) * p3);
                    double b1 = ((t2 - tt) / (t2 - t0) * a1) + ((tt - t0) / (t2 - t0) * a2);
                    double b2 = ((t3 - tt) / (t3 - t1) * a2) + ((tt - t1) / (t3 - t1) * a3);
                    double cc = ((t2 - tt) / (t2 - t1) * b1) + ((tt - t1) / (t2 - t1) * b2);
                    pts.Add(cc);
                }
                span.Add(sIdx + local);
            }
        }
        pts.Add(ctrl[(n - 1) * 2]);
        pts.Add(ctrl[((n - 1) * 2) + 1]);
        span.Add(n - 1.0);
        return (pts.ToArray(), span.ToArray());
    }

    private static double[] InterpCtrl(double[] values, double[] span)
    {
        int n = values.Length;
        double[] o = new double[span.Length];
        for (int k = 0; k < span.Length; k++)
        {
            long i = Math.Min((long)Math.Floor(span[k]), n - 1);
            long j = Math.Min(i + 1, n - 1);
            double t = span[k] - i;
            o[k] = values[i] + (t * (values[j] - values[i]));
        }
        return o;
    }

    // 강 선의 조절점을 이웃 조절점과 섞는 횟수. 한 번에 (앞 + 2·자기 + 뒤)/4 로 바꿉니다.
    // 0 이면 격자점을 그대로 잇습니다. 2 번이면 한 칸씩 꺾이는 계단과 흔들기의 잔떨림이 약 절반으로 줄어듭니다.
    public const int RiverSmoothPasses = 2;

    /// <summary>
    /// 꺾은선 조절점 (M, 2) 을 제자리에서 부드럽게 합니다. 양 끝 점은 그대로 둡니다 (합류점에서 강 구간끼리 만나야 함).
    /// passes 번 되풀이하며, 한 번에 안쪽 점을 (앞 + 2·자기 + 뒤)/4 로 바꿉니다.
    /// 예: 동쪽으로 25 m, 남쪽으로 25 m 꺾이는 모서리 점은 한 번에 모서리 안쪽으로 약 8.8 m 들어옵니다.
    /// </summary>
    public static void SmoothLine(double[] xy, int passes)
    {
        int m = xy.Length / 2;
        if (m < 3 || passes < 1)
        {
            return;
        }
        double[] prev = new double[xy.Length];
        for (int pass = 0; pass < passes; pass++)
        {
            Array.Copy(xy, prev, xy.Length);
            for (int k = 1; k < m - 1; k++)
            {
                xy[k * 2] = (prev[(k - 1) * 2] + (2.0 * prev[k * 2]) + prev[(k + 1) * 2]) * 0.25;
                xy[(k * 2) + 1] = (prev[((k - 1) * 2) + 1] + (2.0 * prev[(k * 2) + 1]) + prev[((k + 1) * 2) + 1]) * 0.25;
            }
        }
    }

    // nodePos: (N, 3) 그래프의 대표점(흔들어 둔 격자점). 강 선은 솔버가 높이를 푼 바로 그 점들을 지나게 합니다.
    // 칸 정중앙을 이으면 D8 물길이 가로·세로·대각선의 곧은 토막으로만 이어져, 자로 그은 수로처럼 보입니다.
    private void BuildRivers(List<long[]> rivers, FieldSet fields, Func<string, double[]> img, Func<string, bool[]> imgB,
        double[] nodePos, Config cfg)
    {
        int n = Ny * Nx;
        if (nodePos.Length != n * 3)
        {
            throw new ArgumentException($"그래프 대표점은 (N, 3) 이어야 합니다. 받은 길이 {nodePos.Length}, 칸 수 {n}");
        }
        double[] z = img("z_m");
        double[] w = Array.ConvertAll(img("river_width_m"), NpMath.NanToNum);
        double[] d = Array.ConvertAll(img("river_depth_m"), NpMath.NanToNum);
        double[] lev = img("water_level_m");
        // 강 칸 배열을 아래에서 고치므로 복사해 둡니다 (같은 형이면 CastTo 가 히어로 필드 배열을 그대로 돌려줌).
        bool[] isRiver = (bool[])imgB("is_river").Clone();
        long[] rcv = (long[])FieldSet.CastTo(fields["receiver"], typeof(long));
        if (rcv.Length != n || rcv.Any(r => r < 0 || r >= n))
        {
            throw new ArgumentException("fields['receiver'] 는 0..N-1 범위의 (N,) 배열이어야 합니다");
        }
        // 호수 속 물길: 강만 한 물이 지나는 호수 칸도 강줄기 선에 넣습니다. 가파른 골짜기에서는 호수가 한 칸 폭으로 좁아지는데,
        // 칸 사이를 잇는 지표에서는 그런 곳의 물이 칸 중심마다 점으로만 보입니다. 선을 따라 바닥을 파 두면 물이 이어집니다.
        // 넓은 호수에서는 이 물길이 물에 잠겨 보이지 않습니다. 호수 칸의 폭과 깊이는 강과 같은 식(8.1)으로 유량에서 구합니다.
        if (fields.Contains("discharge_m3_per_yr"))
        {
            bool[] isLake = imgB("is_lake");
            double[] q = img("discharge_m3_per_yr");
            double qMin = cfg.F("rivers.min_discharge_m3_per_s");
            double kW = cfg.F("rivers.width_coefficient");
            double kD = cfg.F("rivers.depth_coefficient");
            bool any = false;
            for (int c = 0; c < n; c++)
            {
                double qS = q[c] / Constants.SecondsPerYear;
                if (isLake[c] && qS >= qMin)
                {
                    isRiver[c] = true;
                    w[c] = kW * NpMath.Power(qS, Water.WidthExponent);
                    d[c] = kD * NpMath.Power(qS, Water.DepthExponent);
                    any = true;
                }
            }
            if (any)
            {
                rivers = Hydro.Network.RiverSegments(rcv, Hydro.Routing.TopoOrder(rcv), isRiver);
            }
        }
        const double fS = Water.RiverSurfaceDepthFraction;
        var ptsL = new List<double>();
        var hwL = new List<double>();
        var dL = new List<double>();
        var zqL = new List<double>();
        var levL = new List<double>();
        var connL = new List<bool>();
        foreach (long[] seg in rivers ?? [])
        {
            if (seg.Length == 0)
            {
                continue;
            }
            if (seg.Any(c => c < 0 || c >= n))
            {
                throw new ArgumentException("hero_state.rivers 에 범위를 벗어난 칸 번호가 있습니다");
            }
            long last = seg[^1];
            var ctrl = new List<long>(seg);
            var cHw = new List<double>();
            var cD = new List<double>();
            var cZq = new List<double>();
            var cLev = new List<double>();
            foreach (long c in seg)
            {
                double h = double.IsFinite(lev[c]) ? lev[c] : z[c] - (fS * d[c]);
                cHw.Add(0.5 * w[c]);
                cD.Add(d[c]);
                cZq.Add(z[c]);
                cLev.Add(h);
            }
            long r = rcv[last];
            if (r != last)
            {
                ctrl.Add(r);
                double hLast = cLev[^1];
                if (isRiver[r])
                {
                    double rLev = double.IsFinite(lev[r]) ? lev[r] : z[r] - (fS * d[r]);
                    cHw.Add(0.5 * w[r]);
                    cD.Add(d[r]);
                    cZq.Add(z[r]);
                    cLev.Add(rLev);
                }
                else
                {
                    double rLev = double.IsFinite(lev[r]) ? lev[r] : hLast;
                    rLev = NpMath.PyMin(rLev, hLast);
                    double hwLast = cHw[^1];
                    double dLast = cD[^1];
                    cHw.Add(hwLast);
                    cD.Add(dLast);
                    cZq.Add(NpMath.PyMin(z[last], rLev + (fS * dLast)));
                    cLev.Add(rLev);
                }
            }
            double[] ctrlXy = new double[ctrl.Count * 2];
            for (int k = 0; k < ctrl.Count; k++)
            {
                ctrlXy[k * 2] = nodePos[ctrl[k] * 3];
                ctrlXy[(k * 2) + 1] = nodePos[(ctrl[k] * 3) + 1];
            }
            SmoothLine(ctrlXy, RiverSmoothPasses);
            (double[] pts, double[] span) = CatmullRomCentripetal(ctrlXy, RiverDensifyM);
            ptsL.AddRange(pts);
            hwL.AddRange(InterpCtrl(cHw.ToArray(), span));
            dL.AddRange(InterpCtrl(cD.ToArray(), span));
            zqL.AddRange(InterpCtrl(cZq.ToArray(), span));
            levL.AddRange(InterpCtrl(cLev.ToArray(), span));
            for (int k = 0; k < span.Length; k++)
            {
                connL.Add(k < span.Length - 1);
            }
        }
        double hwMax = 0.0;
        if (ptsL.Count > 0)
        {
            RiverPts = ptsL.ToArray();
            RiverHw = hwL.ToArray();
            RiverDepthArr = dL.ToArray();
            RiverZq = zqL.ToArray();
            RiverLevelArr = levL.ToArray();
            RiverConn = connL.ToArray();
            _tree = new KdTree(RiverPts, 2);
            hwMax = RiverHw.Max();
        }
        _riverReach = hwMax + NpMath.PyMax(NpMath.PyMax(ConformCells * Dx, 2.0 * WaterCalmM), RiverSmoothKM) + 1.0;
    }

    /// <summary>
    /// 점 (x, y) 에서 가장 가까운 강 선(강바닥을 판 선) 위의 점과 그 거리 [m]. reachM 안에 강 선이 없으면 (NaN, NaN, +∞).
    /// 강 선은 1 m 간격 점을 이은 꺾은선이라, 가장 가까운 점의 앞뒤 토막까지 봅니다 (RiverQuery 와 같은 방식).
    /// </summary>
    private (double X, double Y, double Dist) NearestOnRiverLine(double x, double y, double reachM)
    {
        if (_tree is null)
        {
            return (NpMath.NaN, NpMath.NaN, double.PositiveInfinity);
        }
        int nPts = RiverPts.Length / 2;
        (_, int[] idxArr) = _tree.Query([x, y], 1, reachM);
        int i = idxArr[0];
        if (i >= nPts)
        {
            return (NpMath.NaN, NpMath.NaN, double.PositiveInfinity);
        }
        double[] pts = RiverPts;
        double bx = pts[i * 2];
        double by = pts[(i * 2) + 1];
        double best = double.Hypot(x - bx, y - by);
        for (int s = 0; s < 2; s++)
        {
            int j = s == 0 ? i - 1 : i;
            if (j < 0 || j + 1 >= nPts || !RiverConn[j])
            {
                continue;
            }
            double ax = pts[j * 2];
            double ay = pts[(j * 2) + 1];
            double ex = pts[(j + 1) * 2] - ax;
            double ey = pts[((j + 1) * 2) + 1] - ay;
            double l2 = (ex * ex) + (ey * ey);
            double t = l2 <= 0.0 ? 0.0 : NpMath.PyMin(NpMath.PyMax((((x - ax) * ex) + ((y - ay) * ey)) / l2, 0.0), 1.0);
            double d = double.Hypot(x - ax - (t * ex), y - ay - (t * ey));
            if (d < best)
            {
                best = d;
                bx = ax + (t * ex);
                by = ay + (t * ey);
            }
        }
        return (bx, by, best);
    }

    /// <summary>
    /// 강가 샘 구멍의 바깥 끝 (x, y) [m]. 굴은 샘 칸 가운데에서 이 점까지 같은 높이로 이어집니다.
    /// 물 칸이 강 칸이면, 그 칸의 대표점에서 가장 가까운 강 선 위의 점입니다. 강바닥은 대표점을 잇는 선을 따라 파므로, 강 칸의
    /// 정중앙은 강바닥 밖의 마른 땅일 수 있기 때문입니다 (대표점은 칸 중심에서 반 칸까지 떨어지고, 작은 개울의 폭은 몇 m).
    /// 대표점에서 칸 한 변(Dx) 안에 강 선이 없거나 호수·바다 칸이면 칸 정중앙입니다. 호수 수면은 칸 중심 사이를 보간하므로
    /// 호수 칸의 정중앙은 늘 물 안입니다.
    /// </summary>
    private (double X, double Y) BankSpringEnd(int waterCell, bool riverCell, double[] nodePos, double centerX, double centerY)
    {
        if (!riverCell)
        {
            return (centerX, centerY);
        }
        (double x, double y, double dist) = NearestOnRiverLine(nodePos[waterCell * 3], nodePos[(waterCell * 3) + 1], Dx);
        return dist <= Dx ? (x, y) : (centerX, centerY);
    }

    /// <summary>(ny, nx) 지도를 국소 (x, y) [m] 에서 쌍선형 보간 (밖은 가장자리 값) (_bilinear).</summary>
    public double[] Bilinear(double[] image, double[] x, double[] y)
    {
        double[] o = new double[x.Length];
        for (int k = 0; k < x.Length; k++)
        {
            double fi = NpMath.Clip(((x[k] - X0) / Dx) - 0.5, 0.0, Nx - 1.0);
            double fj = NpMath.Clip(((Y0 - y[k]) / Dx) - 0.5, 0.0, Ny - 1.0);
            long i0 = Math.Min((long)Math.Floor(fi), Nx - 2);
            long j0 = Math.Min((long)Math.Floor(fj), Ny - 2);
            double tx = fi - i0;
            double ty = fj - j0;
            o[k] = (image[(j0 * Nx) + i0] * (1 - tx) * (1 - ty))
                + (image[(j0 * Nx) + i0 + 1] * tx * (1 - ty))
                + (image[((j0 + 1) * Nx) + i0] * (1 - tx) * ty)
                + (image[((j0 + 1) * Nx) + i0 + 1] * tx * ty);
        }
        return o;
    }

    // numpy arange(start, stop, step) (float): start + i·delta, delta = (start + step) − start
    private static double[] Arange(double start, double stop, double step)
    {
        long len = Math.Max((long)Math.Ceiling((stop - start) / step), 0);
        double delta = (start + step) - start;
        double[] o = new double[len];
        for (long i = 0; i < len; i++)
        {
            o[i] = i == 0 ? start : (i == 1 ? start + delta : start + (i * delta));
        }
        return o;
    }

    /// <summary>
    /// (x, y, z) 자리마다 높이 z 아래로 이어지는 녹는 암석의 바닥 높이 [m] (Caves.SolubleFloor). 지층 값은 이 3D 샘플 함수가 동굴을
    /// 녹는 암석 안에만 그릴 때 쓰는 값(Columns, 칸 중심으로 옮겨 보간한 층 바닥)과 같습니다. 통로 그물은 이 값으로 아래층 통로가
    /// 내려갈 수 있는 바닥을 정하므로, 통로의 가운데 선이 녹지 않는 암석에 들어가 잘리지 않습니다.
    /// </summary>
    private double[] SolubleFloorAt(double[] x, double[] y, double[] z)
    {
        double[] floor = new double[z.Length];
        if (z.Length == 0)
        {
            return floor;
        }
        ColumnValues cols = Columns(x, y);
        for (int q = 0; q < z.Length; q++)
        {
            floor[q] = Caves.SolubleFloor(cols.StrataBottom, cols.StrataRock, NLayers, q, z[q]);
        }
        return floor;
    }

    /// <summary>
    /// 동굴 조각을 만듭니다. 입구 칸마다 산 밖으로 열리는지 확인해 샘으로 삼고, 싱크홀에서 샘까지의 통로 그물
    /// (<see cref="CaveNetwork"/>)을 만든 뒤, 층 통로·수직굴·입구 굴을 캡슐(양 끝과 반지름) 목록으로 모읍니다.
    /// </summary>
    private void BuildCaveNetwork(FieldSet fields, CellGraph graph, double[] nodeStrataBottom, OrderedDictionary<string, object?> diag, Config cfg)
    {
        long[] ent = (long[])FieldSet.CastTo(fields["cave_entrance"], typeof(long));
        (double[] xc, double[] yc) = CellCenters();
        long[] rcv = (long[])FieldSet.CastTo(fields["receiver"], typeof(long));
        double[] z = Z;
        int ny = Ny;
        int nx = Nx;
        int n = ny * nx;
        double dx = Dx;
        double r = RPass;
        NUnopened = 0;
        NNoPassage = 0;
        NEntranceCandidates = 0;

        // --- 1. 입구 칸마다 산 밖으로 나가는 방향과, 그 방향으로 지표가 층 높이보다 낮아지는 거리
        bool[] outlet = new bool[NLevels * n];
        bool[] candidate = new bool[NLevels * n];
        double[] outDirX = new double[NLevels * n];
        double[] outDirY = new double[NLevels * n];
        double[] outDist = new double[NLevels * n];
        for (int k = 0; k < NLevels; k++)
        {
            var cells = new List<int>();
            var dirxL = new List<double>();
            var diryL = new List<double>();
            for (int c = 0; c < n; c++)
            {
                if (((ent[c] >> k) & 1) == 0 || !double.IsFinite(CaveLevels[(k * n) + c]))
                {
                    continue;
                }
                NEntranceCandidates++;
                candidate[(k * n) + c] = true;
                int jj = c / nx;
                int ii = c % nx;
                double best = 0.0;
                double dirx = 0.0;
                double diry = 0.0;
                for (int dj = -1; dj <= 1; dj++)
                {
                    for (int di = -1; di <= 1; di++)
                    {
                        if (dj == 0 && di == 0)
                        {
                            continue;
                        }
                        int j2 = jj + dj;
                        int i2 = ii + di;
                        bool ok = j2 >= 0 && j2 < ny && i2 >= 0 && i2 < nx;
                        int nb = ok ? (j2 * nx) + i2 : c;
                        double dist = dx * Math.Sqrt((dj * dj) + (di * di));
                        double drop = ok ? (z[c] - z[nb]) / dist : double.NegativeInfinity;
                        if (drop > best)
                        {
                            best = drop;
                            double norm = Math.Sqrt((di * di) + (dj * dj));
                            dirx = di / norm;
                            diry = -dj / norm;
                        }
                    }
                }
                if (best <= 0)
                {
                    long rr = rcv[c];
                    double vx = xc[rr] - xc[c];
                    double vy = yc[rr] - yc[c];
                    double nv = double.Hypot(vx, vy);
                    dirx = nv > 0 ? vx / nv : 0.0;
                    diry = nv > 0 ? vy / nv : 0.0;
                }
                if (double.Hypot(dirx, diry) > 0)
                {
                    cells.Add(c);
                    dirxL.Add(dirx);
                    diryL.Add(diry);
                }
            }
            if (cells.Count == 0)
            {
                continue;
            }
            int m = cells.Count;
            double step = 0.5 * r;
            double tOutMax = EntranceOutCells * dx;
            double[] tsOut = Arange(0.0, tOutMax + 1e-9, step);
            double[] sxo = new double[m * tsOut.Length];
            double[] syo = new double[m * tsOut.Length];
            for (int q = 0; q < m; q++)
            {
                int c = cells[q];
                for (int t = 0; t < tsOut.Length; t++)
                {
                    sxo[(q * tsOut.Length) + t] = xc[c] + (dirxL[q] * tsOut[t]);
                    syo[(q * tsOut.Length) + t] = yc[c] + (diryL[q] * tsOut[t]);
                }
            }
            double[] zsOut = Bilinear(z, sxo, syo);
            for (int q = 0; q < m; q++)
            {
                int c = cells[q];
                double zk = CaveLevels[(k * n) + c];
                for (int t = 0; t < tsOut.Length; t++)
                {
                    if (zsOut[(q * tsOut.Length) + t] < zk)
                    {
                        outlet[(k * n) + c] = true;
                        outDirX[(k * n) + c] = dirxL[q];
                        outDirY[(k * n) + c] = diryL[q];
                        outDist[(k * n) + c] = tsOut[t] + r;
                        break;
                    }
                }
            }
        }

        // 입구 굴은 산 밖으로 열리는 입구 칸에만 팝니다. 아래에서 강가 샘을 더하기 전의 값을 따로 둡니다.
        bool[] opensOut = (bool[])outlet.Clone();

        // --- 2. 싱크홀에서 샘까지의 통로 그물
        // 싱크홀은 지표 암석이 물에 녹는 암석이고 물에 잠기지 않은 육지 칸에만 둡니다.
        byte[] surfaceRock = (byte[])FieldSet.CastTo(fields["surface_rock"], typeof(byte));
        double[] area = fields.GetFloat64("drainage_area_m2");
        bool[] isRiver = (bool[])FieldSet.CastTo(fields["is_river"], typeof(bool));
        bool[] isLake = (bool[])FieldSet.CastTo(fields["is_lake"], typeof(bool));
        bool[] isOcean = fields.Contains("is_ocean") ? (bool[])FieldSet.CastTo(fields["is_ocean"], typeof(bool)) : new bool[n];
        bool[] sinkAllowed = new bool[n];
        for (int c = 0; c < n; c++)
        {
            sinkAllowed[c] = Rocks.Soluble[surfaceRock[c]] && !isRiver[c] && !isLake[c] && !isOcean[c];
        }
        // 강가 샘(CaveNetwork.BankSprings): 아래층(지금 물이 흐르는 층)의 물은 그 물 높이를 정한 큰 물(강·호수·바다)로 빠집니다.
        // 히어로 단계도 같은 함수로 '사라지는 개울이 샘까지 닿는지'를 봅니다(KarstStreams.DrainsToSpring). 굴은 따로 파지 않고
        // 물가로 짧게 잇습니다.
        double[] wlev = fields.GetFloat64("water_level_m");
        bool[] isWater = new bool[n];
        for (int c = 0; c < n; c++)
        {
            isWater[c] = (isRiver[c] || isLake[c] || isOcean[c]) && double.IsFinite(wlev[c]);
        }
        (bool[] bankSpring, int[] bankTo) = CaveNetwork.BankSprings(
            graph, CaveLevels[..n], isWater, wlev, outlet[..n]);
        for (int c = 0; c < n; c++)
        {
            outlet[c] |= bankSpring[c];
        }

        // 아래층이 놓인 지층의 층리면 높이와 기운 정도. 통로가 층리면을 따라 물 높이 아래로 오르내리는 폭을 정합니다.
        // 통로 그물은 칸의 대표점 위에 놓이므로, 대표점에서 정한 지층 기둥(히어로 묶음의 값 그대로)과 대표점 위치로 잽니다.
        (double[] bedZ, double[] dipSin, double[] bedGx, double[] bedGy) =
            Bedding.PlaneAtLevel(graph, nodeStrataBottom, NLayers, CaveLevels[..n]);
        // 판이 누르는 방향으로 난 바위 금. 방향 필드가 없는 옛 묶음은 금의 방향을 따지지 않습니다.
        JointParams? jointParams = fields.Contains("stress_azimuth_deg") ? JointParams.FromConfig(cfg) : null;
        JointSystem? joints = jointParams is null
            ? null
            : JointSystem.Build(graph, fields.GetFloat64("stress_azimuth_deg"), bedGx, bedGy, jointParams, Seed);

        // 지표의 개울이 땅속으로 사라지는 칸 (히어로 단계가 적은 값, 음수가 사라지는 물). 없는 묶음은 그런 칸이 없습니다.
        double[]? streamLoss = null;
        if (fields.Contains("karst_exchange_m3_per_yr"))
        {
            double[] exchange = fields.GetFloat64("karst_exchange_m3_per_yr");
            streamLoss = new double[n];
            for (int c = 0; c < n; c++)
            {
                streamLoss[c] = exchange[c] < 0.0 ? -exchange[c] : 0.0;
            }
        }
        // 개울이 사라지는 싱크홀의 길: 그린 아래층에, 지표에서 300 m(groundwater.max_depth_m)보다 깊어 굽지 않는 석회암의 아래
        // 지하수면 높이를 더합니다. 히어로 단계가 같은 함수(Caves.RouteLevel0)와 같은 묶음 값으로 '샘까지 닿는지'를 보았습니다.
        // 아래 지하수면 필드가 없는 옛 묶음은 그린 아래층만 씁니다.
        double[]? route0 = null;
        if (streamLoss is not null && fields.Contains("water_table_lower_m"))
        {
            route0 = Caves.RouteLevel0(
                CaveLevels[..n], fields.GetFloat64("water_table_lower_m"), fields.GetFloat64("z_m"),
                LayerColumns.FromColumns(StrataBottom, StrataRock, NLayers), cfg.F("groundwater.max_depth_m"));
        }
        // 아래 설정 키가 없는 묶음(이 키가 생기기 전의 히어로 묶음)은 통로 굵기를 시간으로 막지 않고, 꺼진 땅을 만들지 않습니다.
        Section cavesCfg = cfg.Sec("caves");
        double sinkSpacing = cfg.F("caves.sink_spacing_m");
        Network = CaveNetwork.Build(
            graph, z, CaveLevels, outlet, sinkAllowed, area,
            new CaveNetworkParams(
                RadiusMaxM: r, SinkSpacingM: sinkSpacing, SinkMinAreaM2: cfg.F("caves.sink_min_area_m2"),
                PathWavelengthM: Wavelength, Seed: Seed,
                WallRetreatMPerYr: cavesCfg.Contains("wall_retreat_m_per_yr") ? cfg.F("caves.wall_retreat_m_per_yr") : 0.0,
                ActiveZoneM: cavesCfg.Contains("active_zone_m") ? cfg.F("caves.active_zone_m") : 0.0,
                HydraulicGradient: cfg.F("groundwater.karst_gradient"),
                GravityMS2: Constants.Gravity(cfg.F("planet.radius_m"), cfg.F("planet.mean_density_kg_m3"))),
            new CaveNetworkFields(
                DischargeM3PerYr: fields.Contains("discharge_m3_per_yr") ? fields.GetFloat64("discharge_m3_per_yr") : null,
                Receiver: rcv,
                UpliftMPerYr: fields.Contains("uplift_m_per_yr") ? fields.GetFloat64("uplift_m_per_yr") : null,
                BedZ: bedZ, DipSin: dipSin, StreamLossM3PerYr: streamLoss,
                GroundAtNodes: cells => SurfaceHeight(
                    Array.ConvertAll(cells, c => graph.Pos[c * 3]), Array.ConvertAll(cells, c => graph.Pos[(c * 3) + 1])),
                StreamRouteLevel0: route0,
                SolubleFloorAt: SolubleFloorAt, Joints: joints));
        BuildDolines(
            graph, area, sinkSpacing,
            cavesCfg.Contains("doline_radius_m") ? cfg.F("caves.doline_radius_m") : 0.0,
            cavesCfg.Contains("doline_depth_ratio") ? cfg.F("caves.doline_depth_ratio") : 0.0,
            cavesCfg.Contains("doline_max_slope") ? cfg.F("caves.doline_max_slope") : double.PositiveInfinity,
            fields.Contains("slope") ? fields.GetFloat64("slope") : null);
        BuildDolineField(cfg, fields, sinkAllowed);

        // --- 3. 캡슐 목록: 층 통로와 수직굴(그물), 그 뒤에 입구 굴
        CaveShapeParams? shape = CaveShapeParams.FromConfig(cfg);
        FissureParams? fissureParams = joints is null ? null : FissureParams.FromConfig(cfg);
        bool[] crossed = new bool[n];
        int CellAt(double x, double y) =>
            (Math.Clamp((int)Math.Floor((Y0 - y) / dx), 0, ny - 1) * nx) + Math.Clamp((int)Math.Floor((x - X0) / dx), 0, nx - 1);
        if (fissureParams is not null)
        {
            FissureCaves = Fissures.Build(
                ny, nx, dx, X0, Y0, z, surfaceRock, fields.Contains("stress_regime") ? Array.ConvertAll((long[])FieldSet.CastTo(fields["stress_regime"], typeof(long)), v => (double)v) : null,
                joints!, fissureParams, Seed, SurfaceHeight);
            foreach ((double fx, double fy, double _) in FissureCaves.Passages)
            {
                crossed[CellAt(fx, fy)] = true;
            }
        }
        var forms = new List<CaveForm>();
        if (shape is null)
        {
            for (int e = 0; e < Network.NSegments; e++)
            {
                forms.Add(CaveForm.Tube(
                    (Network.SegA[e * 3], Network.SegA[(e * 3) + 1], Network.SegA[(e * 3) + 2]),
                    (Network.SegB[e * 3], Network.SegB[(e * 3) + 1], Network.SegB[(e * 3) + 2]),
                    Network.SegRadius[e], Network.SegIsShaft[e] ? CaveOpening.Open : CaveOpening.Covered));
            }
        }
        else
        {
            (forms, Rooms) = CaveForms.Build(graph, Network, joints, CaveLevels, crossed, shape, Seed, SurfaceHeight);
        }
        double mouthRough = shape is null ? 0.0 : shape.Roughness;
        var entranceIdx = new List<int>();
        for (int k = 0; k < NLevels; k++)
        {
            for (int c = 0; c < n; c++)
            {
                int i = (k * n) + c;
                if (!candidate[i])
                {
                    continue;
                }
                if (!opensOut[i])
                {
                    NUnopened++;
                    continue;
                }
                // 싱크홀에서 온 물이 이 샘으로 나오지 않으면 통로가 없으므로 입구 굴도 파지 않습니다.
                if (!(Network.Flow[i] > 0.0))
                {
                    NNoPassage++;
                    continue;
                }
                double rr = Network.CellRadius[i];
                double zk = Network.AxisZ[i];
                rr = shape is null ? rr : Math.Max(rr, MouthRadiusMinM);
                entranceIdx.Add(forms.Count);
                forms.Add(CaveForm.Tube(
                    (xc[c], yc[c], zk), (xc[c] + (outDirX[i] * outDist[i]), yc[c] + (outDirY[i] * outDist[i]), zk),
                    rr, CaveOpening.Open, CaveForms.RoughFor(mouthRough, rr)));
            }
        }
        // 강가 샘: 통로가 닿은 샘 칸에서 물가의 물 칸까지 같은 높이로 잇습니다. 강둑에 샘 구멍이 열립니다.
        // 강 칸이면 굴 끝을 그 칸의 정중앙이 아니라 강바닥을 판 선 위에 둡니다 (BankSpringEnd).
        NBankSprings = 0;
        for (int c = 0; c < n; c++)
        {
            int nb = bankTo[c];
            if (nb < 0 || !(Network.Flow[c] > 0.0))
            {
                continue;
            }
            NBankSprings++;
            double zk = Network.AxisZ[c];
            double rb = shape is null ? Network.CellRadius[c] : Math.Max(Network.CellRadius[c], MouthRadiusMinM);
            entranceIdx.Add(forms.Count);
            (double endX, double endY) = BankSpringEnd(nb, isRiver[nb], graph.Pos, xc[nb], yc[nb]);
            forms.Add(CaveForm.Tube((xc[c], yc[c], zk), (endX, endY, zk), rb, CaveOpening.Open, CaveForms.RoughFor(mouthRough, rb)));
        }
        int firstLava = forms.Count;
        double[] lavaPassageM = AddLavaTubes(VolcanicCones.TubesFrom(diag), forms, shape is null ? 0.0 : shape.Roughness);
        int lavaEnd = forms.Count;
        if (FissureCaves is not null)
        {
            forms.AddRange(FissureCaves.Forms);
            foreach ((double fx, double fy, double m) in FissureCaves.Passages)
            {
                lavaPassageM[CellAt(fx, fy)] += m;
            }
        }
        Forms = forms.ToArray();
        CapA = Forms.SelectMany(f => new[] { f.Ax, f.Ay, f.Az }).ToArray();
        CapB = Forms.SelectMany(f => new[] { f.Bx, f.By, f.Bz }).ToArray();
        CapR = Array.ConvertAll(Forms, f => Math.Max(f.WidthA, f.WidthB));
        CapLava = new bool[Forms.Length];
        Array.Fill(CapLava, true, firstLava, lavaEnd - firstLava);
        EntranceCapsules = entranceIdx.ToArray();
        PassageM = new double[n];
        for (int c = 0; c < n; c++)
        {
            PassageM[c] = Network.PassageM[c] + lavaPassageM[c];
        }
        BuildBuckets();
        FindWalkInEntrances();
    }

    /// <summary>입구 굴과 강둑의 샘 구멍의 가장 작은 반지름 [m]. 회랑 높이맵의 칸(2 m)보다 가늘면 땅에 구멍이 나지 않습니다.</summary>
    public const double MouthRadiusMinM = 2.0;

    /// <summary>용암 동굴의 천장이 이보다 얇게 남은 자리는 무너져 열린 것으로 봅니다 [m].</summary>
    public const double LavaRoofMinM = 0.5;

    /// <summary>천장이 무너져 하늘이 보이는 구멍(천창) 사이의 평균 거리 [m] (가정).</summary>
    public const double SkylightSpacingM = 300.0;

    /// <summary>골짜기로 잘린 뒤 이보다 짧게 남은 굴은 두지 않습니다 [m].</summary>
    private const double LavaMinPieceM = 100.0;

    private const long StreamSkylight = 9121;

    /// <summary>
    /// 용암 동굴을 캡슐로 더합니다. 굴은 화산이 깎이기 전에 생겼으므로, 그 뒤에 골짜기가 천장보다 깊이 파인 자리에서는 끊기고 골짜기
    /// 벽에 어귀가 열립니다. 남은 굴에는 천장이 무너진 구멍(천창)을 띄엄띄엄 뚫습니다. 반환: 칸마다 지나는 굴의 길이 [m].
    /// </summary>
    private double[] AddLavaTubes(List<LavaTube> tubes, List<CaveForm> forms, double roughness)
    {
        double[] passage = new double[Ny * Nx];
        var openings = new List<int>();
        var cells = new SortedSet<int>();
        int CellAt(double x, double y) =>
            (Math.Clamp((int)Math.Floor((Y0 - y) / Dx), 0, Ny - 1) * Nx) + Math.Clamp((int)Math.Floor((x - X0) / Dx), 0, Nx - 1);
        // 용암 동굴의 바닥은 마지막에 굳은 용암이라 평평합니다. 벽은 물이 녹인 동굴보다 매끈해 울퉁불퉁한 정도를 절반만 줍니다.
        void Capsule(double ax, double ay, double az, double bx, double by, double bz, double r)
        {
            CaveForm tube = CaveForm.Tube((ax, ay, az), (bx, by, bz), r, CaveOpening.AnyRockOpen, 0.5 * roughness * r);
            bool flat = roughness > 0.0 && !tube.Steep;
            forms.Add(flat ? tube with { Shape = CaveShapeKind.Passage, FloorA = 0.5 * r, FloorB = 0.5 * r } : tube);
        }
        for (int k = 0; k < tubes.Count; k++)
        {
            double[] p = tubes[k].Points;
            int m = tubes[k].NPoints;
            double[] ground = SurfaceHeight(
                Enumerable.Range(0, m).Select(i => p[i * 4]).ToArray(), Enumerable.Range(0, m).Select(i => p[(i * 4) + 1]).ToArray());
            bool Roofed(int i) => ground[i] - (p[(i * 4) + 2] + p[(i * 4) + 3]) >= LavaRoofMinM;
            for (int i = 0; i < m;)
            {
                if (!Roofed(i))
                {
                    i++;
                    continue;
                }
                int j = i;
                double len = 0.0;
                while (j + 1 < m && Roofed(j + 1))
                {
                    len += double.Hypot(p[(j + 1) * 4] - p[j * 4], p[((j + 1) * 4) + 1] - p[(j * 4) + 1]);
                    j++;
                }
                if (len >= LavaMinPieceM)
                {
                    // 양 끝이 골짜기로 잘렸으면 천장이 없는 다음 점까지 이어, 골짜기 벽에 어귀를 냅니다.
                    int lo = i > 0 ? i - 1 : i;
                    int hi = j + 1 < m ? j + 1 : j;
                    for (int q = lo; q < hi; q++)
                    {
                        int a = q * 4;
                        int b = (q + 1) * 4;
                        if (q < i || q >= j)
                        {
                            openings.Add(forms.Count);
                            cells.Add(CellAt(p[a], p[a + 1]));
                        }
                        Capsule(p[a], p[a + 1], p[a + 2], p[b], p[b + 1], p[b + 2], Math.Min(p[a + 3], p[b + 3]));
                        double step = double.Hypot(p[b] - p[a], p[b + 1] - p[a + 1]);
                        passage[CellAt(p[a], p[a + 1])] += step;
                        LavaTubeM += step;
                    }
                    // 천창: 점마다 (점 간격 ÷ 평균 거리) 의 확률로 뚫고, 어귀도 천창도 없는 굴은 가운데에 하나를 뚫어 들어갈 수 있게 합니다.
                    int made = 0;
                    void Skylight(int q)
                    {
                        int a = q * 4;
                        Capsule(p[a], p[a + 1], p[a + 2], p[a], p[a + 1], ground[q] + 2.0, Math.Max(p[a + 3], 2.5));
                        cells.Add(CellAt(p[a], p[a + 1]));
                        NSkylights++;
                        made++;
                    }
                    for (int q = i + 1; q < j; q++)
                    {
                        double step = double.Hypot(p[(q + 1) * 4] - p[q * 4], p[((q + 1) * 4) + 1] - p[(q * 4) + 1]);
                        if (Hashing.HashUnit(Seed, StreamSkylight, (k * 100_000L) + q) < step / SkylightSpacingM)
                        {
                            Skylight(q);
                        }
                    }
                    if (made == 0 && lo == i && hi == j)
                    {
                        Skylight((i + j) / 2);
                    }
                }
                i = j + 1;
            }
        }
        LavaMouthCapsules = openings.ToArray();
        LavaOpeningCells = cells.ToArray();
        return passage;
    }

    /// <summary>입구 구멍에서 굴 안쪽으로 이만큼 [m] 은 막히지 않아야 걸어 들어갈 수 있는 입구로 봅니다.</summary>
    private const double WalkInDepthM = 4.0;

    /// <summary>
    /// 입구 구멍은 굴의 안쪽 끝보다 이만큼 [m] 은 앞에 있어야 합니다. 지표가 굴의 맨 안쪽 끝에서야 축 높이에 닿으면 굴 전체가 땅 위에
    /// 떠 있어, 들어갈 깊이가 없습니다. 예: 길이 3 m 인 굴에서 지표가 끝점에서 축보다 4 cm 높으면 입구가 아닙니다.
    /// </summary>
    private const double WalkInInsideM = 1.0;

    private const double WalkInStepM = 0.5;

    /// <summary>지표에서 이만큼 [m] 아래가 빈 곳이면 굴이 지표까지 뚫린 것으로 봅니다.</summary>
    private const double WalkInSkinM = 0.1;

    /// <summary>
    /// 걸어 들어갈 수 있는 입구를 골라 <see cref="WalkInCapsules"/> 와 <see cref="WalkInCells"/> 를 채웁니다.
    /// 조각마다 서로 독립이라 병렬로 봅니다.
    /// </summary>
    private void FindWalkInEntrances()
    {
        int[] mouths = EntranceCapsules.Concat(LavaMouthCapsules).Order().ToArray();
        bool[] open = new bool[mouths.Length];
        Parallelism.ForTasks(mouths.Length, i => open[i] = OpensToWalker(mouths[i]));
        WalkInCapsules = mouths.Where((_, i) => open[i]).ToArray();
        WalkInCells = new bool[Ny * Nx];
        foreach (int e in WalkInCapsules)
        {
            double x = 0.5 * (CapA[e * 3] + CapB[e * 3]);
            double y = 0.5 * (CapA[(e * 3) + 1] + CapB[(e * 3) + 1]);
            int row = Math.Clamp((int)Math.Floor((Y0 - y) / Dx), 0, Ny - 1);
            WalkInCells[(row * Nx) + Math.Clamp((int)Math.Floor((x - X0) / Dx), 0, Nx - 1)] = true;
        }
    }

    /// <summary>
    /// 굴 e 로 걸어 들어갈 수 있는지 봅니다. 굴의 축을 밖(B 끝)에서 안(A 끝)으로 따라가며 지표가 축 높이에 처음 닿는 점을 찾고,
    /// 그 점의 지표 바로 아래와 안쪽 WalkInDepthM 까지의 축 위가 빈 곳인지 3D 샘플 함수로 확인합니다. 엔진이 플레이어를 입구 앞에 세우는 방법과 같습니다.
    /// </summary>
    /// <remarks>
    /// 입구 굴을 팠어도 세 경우에는 들어갈 수 없습니다. 굴의 바깥 끝까지 땅속이면 구멍이 나지 않습니다. 지표가 끝까지 축보다 낮으면 굴이 땅 위에 떠 있어 벽이 생기지 않습니다.
    /// 강이 쌓은 자갈과 모래(alluvium_m)가 굴 끝을 덮으면 3D 샘플 함수가 그 아래까지만 굴을 둡니다.
    /// </remarks>
    internal bool OpensToWalker(int e)
    {
        double ax = CapA[e * 3];
        double ay = CapA[(e * 3) + 1];
        double az = CapA[(e * 3) + 2];
        double bx = CapB[e * 3];
        double by = CapB[(e * 3) + 1];
        double bz = CapB[(e * 3) + 2];
        double length = double.Hypot(ax - bx, ay - by);
        int n = Math.Max((int)Math.Ceiling(length / WalkInStepM), 1);
        double[] x = new double[n + 1];
        double[] y = new double[n + 1];
        double[] axis = new double[n + 1];
        for (int i = 0; i <= n; i++)
        {
            double t = (double)i / n;
            x[i] = bx + ((ax - bx) * t);
            y[i] = by + ((ay - by) * t);
            axis[i] = bz + ((az - bz) * t);
        }
        double[] ground = SurfaceHeight(x, y);
        int mouth = 0;
        while (mouth <= n && ground[mouth] < axis[mouth])
        {
            mouth++;
        }
        if ((n - mouth) * length / n < WalkInInsideM)
        {
            return false;
        }
        int last = Math.Min(mouth + (int)Math.Ceiling(WalkInDepthM * n / Math.Max(length, WalkInStepM)), n);
        // 첫 점은 입구 자리의 지표 바로 아래입니다. 굴의 바깥 끝까지 땅속이면 축 위는 비어 있어도 지표에 구멍이 없습니다.
        double[] points =
        [
            x[mouth], y[mouth], ground[mouth] - WalkInSkinM,
            .. Enumerable.Range(mouth, last - mouth + 1).SelectMany(i => new[] { x[i], y[i], axis[i] }),
        ];
        return EvaluateFields(points, VolumeField.DCave).DCave.All(d => d < 0.0);
    }

    private void BuildBuckets()
    {
        (double xMin, double xMax, double yMin, double yMax) = Extent;
        double size = 2.0 * Dx;
        int nbx = Math.Max((int)Math.Ceiling((xMax - xMin) / size), 1);
        int nby = Math.Max((int)Math.Ceiling((yMax - yMin) / size), 1);
        _bucket = (xMin, yMin, size, nbx, nby);
        var lists = new List<long>[nbx * nby];
        for (int i = 0; i < lists.Length; i++)
        {
            lists[i] = [];
        }
        for (int e = 0; e < NCapsules; e++)
        {
            // 굵은 격자에 칠할 때는 조각을 제 굵기보다 굵게 보므로(EvaluateGridCoarse), 그 굵기까지 덮도록 넉넉히 등록합니다.
            (double loX, double hiX, double loY, double hiY, double _, double _) = Forms[e].Bounds();
            double more = Math.Max(BucketPadM - CapR[e], WallBandM);
            loX -= more;
            hiX += more;
            loY -= more;
            hiY += more;
            int i0 = Math.Clamp((int)Math.Floor((loX - xMin) / size), 0, nbx - 1);
            int i1 = Math.Clamp((int)Math.Floor((hiX - xMin) / size), 0, nbx - 1);
            int j0 = Math.Clamp((int)Math.Floor((loY - yMin) / size), 0, nby - 1);
            int j1 = Math.Clamp((int)Math.Floor((hiY - yMin) / size), 0, nby - 1);
            for (int jb = j0; jb <= j1; jb++)
            {
                for (int ib = i0; ib <= i1; ib++)
                {
                    lists[(jb * nbx) + ib].Add(e);
                }
            }
        }
        _bStart = new long[lists.Length + 1];
        for (int i = 0; i < lists.Length; i++)
        {
            _bStart[i + 1] = _bStart[i] + lists[i].Count;
        }
        _bItems = lists.SelectMany(l => l).ToArray();
    }

    private (double[] L, double[] Hw, double[] D, double[] Zq, double[] Lev) RiverQuery(double[] x, double[] y)
    {
        int c = x.Length;
        double[] oL = new double[c];
        double[] oHw = new double[c];
        double[] oD = new double[c];
        double[] oZq = new double[c];
        double[] oLev = new double[c];
        if (_tree is null || c == 0)
        {
            Array.Fill(oL, FarM);
            return (oL, oHw, oD, oZq, oLev);
        }
        int nPts = RiverPts.Length / 2;
        double[] pts = RiverPts;
        Parallelism.For(0, c, k =>
        {
            (_, int[] idxArr) = _tree.Query([x[k], y[k]], 1, _riverReach);
            int i = idxArr[0] >= nPts ? -1 : idxArr[0];
            if (i < 0)
            {
                oL[k] = FarM;
                return;
            }
            double qx = x[k];
            double qy = y[k];
            double best = double.Hypot(qx - pts[i * 2], qy - pts[(i * 2) + 1]);
            int a = i;
            double tBest = 0.0;
            for (int s = 0; s < 2; s++)
            {
                int j = s == 0 ? i - 1 : i;
                if (j < 0 || j + 1 >= nPts || !RiverConn[j])
                {
                    continue;
                }
                double ax = pts[j * 2];
                double ay = pts[(j * 2) + 1];
                double bx = pts[(j + 1) * 2] - ax;
                double by = pts[((j + 1) * 2) + 1] - ay;
                double l2 = (bx * bx) + (by * by);
                double t = l2 <= 0.0 ? 0.0 : (((qx - ax) * bx) + ((qy - ay) * by)) / l2;
                t = NpMath.PyMin(NpMath.PyMax(t, 0.0), 1.0);
                double d = double.Hypot(qx - ax - (t * bx), qy - ay - (t * by));
                if (d < best)
                {
                    best = d;
                    a = j;
                    tBest = t;
                }
            }
            int b = Math.Min(a + 1, nPts - 1);
            oL[k] = best;
            oHw[k] = RiverHw[a] + (tBest * (RiverHw[b] - RiverHw[a]));
            oD[k] = RiverDepthArr[a] + (tBest * (RiverDepthArr[b] - RiverDepthArr[a]));
            oZq[k] = RiverZq[a] + (tBest * (RiverZq[b] - RiverZq[a]));
            oLev[k] = RiverLevelArr[a] + (tBest * (RiverLevelArr[b] - RiverLevelArr[a]));
        });
        return (oL, oHw, oD, oZq, oLev);
    }

    /// <summary>수평 위치 (x, y) 마다 높이와 상관없는 값들 (columns).</summary>
    public ColumnValues Columns(double[] x, double[] y)
    {
        if (x.Length != y.Length)
        {
            throw new ArgumentException($"x, y 는 같은 (C,) 모양이어야 합니다: ({x.Length},) ({y.Length},)");
        }
        for (int i = 0; i < x.Length; i++)
        {
            if (!double.IsFinite(x[i]) || !double.IsFinite(y[i]))
            {
                throw new ArgumentException("x, y 에 NaN 이나 inf 가 있습니다");
            }
        }
        int cN = x.Length;
        int lN = NLayers;
        int ny = Ny;
        int nx = Nx;
        int n = ny * nx;
        double[] zMap = new double[cN];
        double[] soil = new double[cN];
        double[] alluv = new double[cN];
        double[] zgw = new double[cN];
        double[] zgwLower = new double[cN];
        double[] lake = new double[cN];
        double[] lakeDist = new double[cN];
        double[] sb = new double[cN * lN];
        byte[] sr = new byte[cN * (lN + 1)];
        Parallelism.For(0, cN, c =>
        {
            double fi = ((x[c] - X0) / Dx) - 0.5;
            double fj = ((Y0 - y[c]) / Dx) - 0.5;
            fi = NpMath.PyMin(NpMath.PyMax(fi, 0.0), nx - 1.0);
            fj = NpMath.PyMin(NpMath.PyMax(fj, 0.0), ny - 1.0);
            int i0 = Math.Min((int)Math.Floor(fi), nx - 2);
            int j0 = Math.Min((int)Math.Floor(fj), ny - 2);
            double tx = fi - i0;
            double ty = fj - j0;
            double w00 = (1.0 - tx) * (1.0 - ty);
            double w10 = tx * (1.0 - ty);
            double w01 = (1.0 - tx) * ty;
            double w11 = tx * ty;
            int i1 = i0 + 1;
            int j1 = j0 + 1;
            int c00 = (j0 * nx) + i0;
            int c10 = (j0 * nx) + i1;
            int c01 = (j1 * nx) + i0;
            int c11 = (j1 * nx) + i1;
            double Bl(double[] a) => (w00 * a[c00]) + (w10 * a[c10]) + (w01 * a[c01]) + (w11 * a[c11]);
            zMap[c] = Bl(Z);
            soil[c] = Bl(Soil);
            alluv[c] = Bl(Alluvium);
            zgw[c] = Bl(ZGwMap);
            zgwLower[c] = Bl(ZGwLowerMap);
            lakeDist[c] = Bl(LakeDist);
            Span<int> corner = [c00, c10, c01, c11];
            Span<double> wq = [w00, w10, w01, w11];
            double ws = 0.0;
            double acc = 0.0;
            for (int q = 0; q < 4; q++)
            {
                double v = LakeLevel[corner[q]];
                if (wq[q] > 0.0 && !double.IsNaN(v))
                {
                    ws += wq[q];
                    acc += wq[q] * v;
                }
            }
            lake[c] = ws >= LakeWeightMin ? acc / ws : NpMath.NaN;
            bool same = true;
            for (int q = 1; q < 4 && same; q++)
            {
                for (int li = 0; li <= lN; li++)
                {
                    if (StrataRock[(corner[q] * (lN + 1)) + li] != StrataRock[(c00 * (lN + 1)) + li])
                    {
                        same = false;
                        break;
                    }
                }
            }
            // 층 바닥은 칸 중심으로 옮긴 값(StrataBottomCenter)을 보간합니다. 대표점의 값을 칸 정중앙의 값처럼 보간하면 기운
            // 지층의 경계가 칸 크기만큼 톱니처럼 꺾입니다.
            double[] bottom = StrataBottomCenter;
            if (same)
            {
                for (int li = 0; li < lN; li++)
                {
                    sb[(c * lN) + li] = (w00 * bottom[(c00 * lN) + li]) + (w10 * bottom[(c10 * lN) + li])
                        + (w01 * bottom[(c01 * lN) + li]) + (w11 * bottom[(c11 * lN) + li]);
                }
                Array.Copy(StrataRock, c00 * (lN + 1), sr, c * (lN + 1), lN + 1);
            }
            else
            {
                int jn = j0 + (ty >= 0.5 ? 1 : 0);
                int iN = i0 + (tx >= 0.5 ? 1 : 0);
                int cn = (jn * nx) + iN;
                Array.Copy(bottom, cn * lN, sb, c * lN, lN);
                Array.Copy(StrataRock, cn * (lN + 1), sr, c * (lN + 1), lN + 1);
            }
        });
        (double[] l, double[] hw, double[] dep, double[] zq, double[] lev) = RiverQuery(x, y);
        double wc = ConformCells * Dx;
        double[] zSurface = new double[cN];
        double[] waterDist = new double[cN];
        double[] m = new double[cN];
        for (int c = 0; c < cN; c++)
        {
            bool has = hw[c] > 0 && l[c] < FarM;
            double t = Smoothstep01(Math.Max(l[c] - hw[c], 0.0) / wc);
            double excess = Math.Max(zMap[c] - zq[c], 0.0);
            zSurface[c] = has ? zMap[c] - (excess * (1.0 - t)) : zMap[c];
            double riverGap = has ? Math.Max(l[c] - hw[c], 0.0) : FarM;
            waterDist[c] = Math.Min(lakeDist[c], riverGap);
            m[c] = Smoothstep01((waterDist[c] - WaterCalmM) / WaterCalmM);
        }
        if (_dolineOf.Length > 0 || Dolines is { Count: > 0 })
        {
            // 싱크홀 둘레와 석회암 평지의 꺼진 땅. 물가(WaterCalmM 안)에서는 꺼뜨리지 않아 강바닥과 호숫가가 그대로입니다.
            Parallelism.For(0, cN, c =>
            {
                if (m[c] > 0.0)
                {
                    zSurface[c] -= m[c] * Math.Max(DolineDepthAt(x[c], y[c]), Dolines?.DepthAt(x[c], y[c]) ?? 0.0);
                }
            });
        }
        return new ColumnValues
        {
            ZSurface = zSurface,
            ZMap = zMap,
            M = m,
            Soil = soil,
            Alluvium = alluv,
            ZGw = zgw,
            ZGwLower = zgwLower,
            LakeLevel = lake,
            LakeDist = lakeDist,
            RiverDist = l,
            RiverHalfWidth = hw,
            RiverDepth = dep,
            RiverBank = zq,
            RiverLevel = lev,
            WaterDist = waterDist,
            StrataBottom = sb,
            StrataRock = sr,
        };
    }

    private double[] DetailNoise(double[] px, double[] py, double[] pz)
    {
        double[] pts = new double[px.Length * 3];
        for (int i = 0; i < px.Length; i++)
        {
            pts[i * 3] = px[i];
            pts[(i * 3) + 1] = py[i];
            pts[(i * 3) + 2] = pz[i];
        }
        return Noise.Fbm3(pts, _detailSeed, frequency: 1.0 / DetailWavelengthM);
    }

    // 벽이 들고 나는 정도 (대략 −1~1): 큰 무늬와 작은 무늬. 양수면 벽이 안으로 나오고 음수면 밖으로 파입니다.
    private static (double Wave, double Ripple) WallNoise(double x, double y, double z, long seed)
    {
        double a = Noise.GradientNoise3(x / WallWaveM, y / WallWaveM, 2.0 * z / WallWaveM, seed);
        double b = Noise.GradientNoise3(x / WallRippleM, y / WallRippleM, 2.0 * z / WallRippleM, seed + 1);
        return (Math.Clamp(0.8 * a / CaveForms.NoiseStd, -1.5, 0.8), Math.Clamp(0.6 * b / CaveForms.NoiseStd, -1.0, 0.8));
    }

    private VolumeEval EvaluateCore(ColumnValues cols, long[] col, double[] px, double[] py, double[] up, double noiseBandM,
        VolumeField need = VolumeField.All, double caveMinRadiusFlat = 0.0, double caveMinRadiusSteep = 0.0)
    {
        int mN = col.Length;
        double[] xi = new double[mN];
        if (_amp > 0)
        {
            // 잡음을 더할 점을 번호 순서대로 모읍니다. 덩어리마다 수를 세고 앞 덩어리 수만큼 띄워 적으므로 한 줄로 모은 것과 같습니다.
            bool finiteBand = double.IsFinite(noiseBandM);
            bool InBand(int p) => cols.M[col[p]] > 0
                && (!finiteBand || Math.Abs(up[p] - cols.ZSurface[col[p]]) <= noiseBandM);
            int nChunks = (mN + SelectChunkPoints - 1) / SelectChunkPoints;
            int[] selStart = new int[nChunks + 1];
            Parallelism.ForChunks(0, mN, SelectChunkPoints, (lo, hi) =>
            {
                int k = 0;
                for (int p = lo; p < hi; p++)
                {
                    k += InBand(p) ? 1 : 0;
                }
                selStart[(lo / SelectChunkPoints) + 1] = k;
            });
            for (int j = 0; j < nChunks; j++)
            {
                selStart[j + 1] += selStart[j];
            }
            int nSel = selStart[nChunks];
            if (nSel > 0)
            {
                int[] sel = new int[nSel];
                Parallelism.ForChunks(0, mN, SelectChunkPoints, (lo, hi) =>
                {
                    int q = selStart[lo / SelectChunkPoints];
                    for (int p = lo; p < hi; p++)
                    {
                        if (InBand(p))
                        {
                            sel[q++] = p;
                        }
                    }
                });
                double[] sx = new double[nSel];
                double[] sy = new double[nSel];
                double[] sz = new double[nSel];
                Parallelism.For(0, nSel, q =>
                {
                    sx[q] = px[sel[q]];
                    sy[q] = py[sel[q]];
                    sz[q] = up[sel[q]];
                });
                double[] nz = DetailNoise(sx, sy, sz);
                Parallelism.For(0, nSel, q => xi[sel[q]] = nz[q]);
            }
        }
        bool wD0 = (need & VolumeField.D0) != 0;
        bool wD1 = (need & VolumeField.D1) != 0;
        bool wDCave = (need & VolumeField.DCave) != 0;
        bool wD = (need & VolumeField.D) != 0;
        bool wHw = (need & VolumeField.WaterLevel) != 0;
        bool wMat = (need & VolumeField.Material) != 0;
        bool wSolid = (need & VolumeField.SolidMaterial) != 0;
        bool wRock = (need & VolumeField.Rock) != 0;
        bool wWater = (need & VolumeField.Water) != 0;
        // 동굴 거리(동굴 조각·녹는 층)는 d_cave 와, d_cave 로 정하는 d·material·water 에만 필요합니다.
        bool needCave = wDCave || wD || wMat || wWater;
        double[] oD0 = wD0 ? new double[mN] : [];
        double[] oD1 = wD1 ? new double[mN] : [];
        double[] oDCave = wDCave ? new double[mN] : [];
        double[] oD = wD ? new double[mN] : [];
        double[] oHw = wHw ? new double[mN] : [];
        byte[] oMat = wMat ? new byte[mN] : [];
        byte[] oSolid = wSolid ? new byte[mN] : [];
        byte[] oRock = wRock ? new byte[mN] : [];
        bool[] oWater = wWater ? new bool[mN] : [];
        int nL = NLayers;
        double amp = _amp;
        double rPass = RPass;
        double dx = Dx;
        (double bx0, double by0, double bsize, int nbx, int nby) = _bucket;
        CaveForm[] forms = Forms;
        long wallSeed = (long)(Hashing.Hash3(Seed, StreamWall, 0) >> 1);
        Parallelism.For(0, mN, p =>
        {
            long c = col[p];
            double z = up[p];
            double surf = cols.ZSurface[c] + (cols.M[c] * amp * xi[p]);
            double d0 = z - surf;
            double hw = cols.RiverHalfWidth[c];
            double dd = cols.RiverDepth[c];
            double d1 = d0;
            if (hw > 0.0 && dd > 0.0 && cols.RiverDist[c] < FarM)
            {
                double a = cols.RiverDist[c] / hw;
                double v = (z - cols.RiverBank[c]) / dd;
                double dRiv = NpMath.PyMin(hw, dd) * (Math.Sqrt((a * a) + (v * v)) - 1.0);
                d1 = Smax(d0, -dRiv, RiverSmoothKM);
            }
            int li = nL;
            for (int i = 0; i < nL; i++)
            {
                if (cols.StrataBottom[(c * nL) + i] < z)
                {
                    li = i;
                    break;
                }
            }
            byte rock = cols.StrataRock[(c * (nL + 1)) + li];
            double depth = NpMath.PyMax(surf - z, 0.0);
            byte solid = depth < cols.Soil[c] ? Rocks.Soil : (depth < cols.Soil[c] + cols.Alluvium[c] ? Rocks.Alluvium : rock);
            double dcave = double.PositiveInfinity;
            if (needCave)
            {
                // dLevel 은 녹는 암석 안의 층 통로와 방까지, dCapsule 은 지표로 열릴 수 있는 조각(수직굴·입구 굴)까지의 거리입니다.
                // dAny 와 dCrack 은 암석을 가리지 않는 조각(용암 동굴과 틈의 어귀, 틈의 몸통)까지의 거리입니다.
                double dLevel = double.PositiveInfinity;
                double dCapsule = double.PositiveInfinity;
                double dAny = double.PositiveInfinity;
                double dCrack = double.PositiveInfinity;
                if (_bItems.Length > 0)
                {
                    int ib = Math.Clamp((int)Math.Floor((px[p] - bx0) / bsize), 0, nbx - 1);
                    int jb = Math.Clamp((int)Math.Floor((py[p] - by0) / bsize), 0, nby - 1);
                    int bb = (jb * nbx) + ib;
                    (double Wave, double Ripple)? wall = null;
                    for (long q = _bStart[bb]; q < _bStart[bb + 1]; q++)
                    {
                        ref readonly CaveForm f = ref forms[_bItems[q]];
                        double min = f.Steep ? caveMinRadiusSteep : caveMinRadiusFlat;
                        double de = f.Distance(px[p], py[p], z, min);
                        if (f.Rough > 0.0 && de < WallBandM + (2.5 * f.Rough))
                        {
                            wall ??= WallNoise(px[p], py[p], z, wallSeed);
                            double rough = f.RoughAt(z);
                            de += (rough * wall.Value.Wave) + (Math.Min(rough, WallRippleMaxM) * wall.Value.Ripple);
                        }
                        switch (f.Opening)
                        {
                            case CaveOpening.Covered:
                                dLevel = NpMath.PyMin(dLevel, de);
                                break;
                            case CaveOpening.Open:
                                dCapsule = NpMath.PyMin(dCapsule, de);
                                break;
                            case CaveOpening.AnyRockOpen:
                                dAny = NpMath.PyMin(dAny, de);
                                break;
                            default:
                                dCrack = NpMath.PyMin(dCrack, de);
                                break;
                        }
                    }
                }
                if (NpMath.PyMin(dLevel, dCapsule) < double.PositiveInfinity)
                {
                    double dSol = double.PositiveInfinity;
                    for (int i = 0; i <= nL; i++)
                    {
                        if (Rocks.Soluble[cols.StrataRock[(c * (nL + 1)) + i]])
                        {
                            double top = i == 0 ? double.PositiveInfinity : cols.StrataBottom[(c * nL) + i - 1];
                            double bot = i == nL ? double.NegativeInfinity : cols.StrataBottom[(c * nL) + i];
                            dSol = NpMath.PyMin(dSol, NpMath.PyMax(z - top, bot - z));
                        }
                    }
                    // 수직굴과 입구 굴만 흙을 지나 지표로 열립니다. 층 통로는 흙·충적층 아래로 통로 반지름만큼 덮인
                    // 곳에만 두어, 입구가 아닌 곳에서 동굴이 지표를 뚫지 않습니다.
                    double blend = NpMath.PyMin(cols.Alluvium[c] / AlluviumClipBlendM, 1.0);
                    double plane = surf - cols.Alluvium[c] - cols.Soil[c] + ((cols.Soil[c] + (2.0 * rPass)) * (1.0 - blend));
                    double planeLevel = surf - cols.Alluvium[c] - cols.Soil[c] - rPass;
                    double dOpen = NpMath.PyMin(NpMath.PyMax(dLevel, z - planeLevel), NpMath.PyMax(dCapsule, z - plane));
                    dcave = NpMath.PyMax(dOpen, dSol);
                }
                // 용암 동굴과 틈은 녹아서 생긴 것이 아니라서 암석을 가리지 않습니다. 틈의 몸통은 흙 아래에 덮여 있습니다.
                if (dCrack < double.PositiveInfinity)
                {
                    dcave = NpMath.PyMin(dcave, NpMath.PyMax(dCrack, z - (surf - cols.Alluvium[c] - cols.Soil[c] - rPass)));
                }
                dcave = NpMath.PyMin(dcave, dAny);
            }
            double dFinal = NpMath.PyMax(d1, -dcave);
            double hW = cols.LakeLevel[c];
            if (double.IsNaN(hW))
            {
                hW = double.NegativeInfinity;
            }
            if (hw > 0.0 && cols.RiverDist[c] <= hw)
            {
                hW = NpMath.PyMax(hW, cols.RiverLevel[c]);
            }
            // 땅 아래 빈 곳(동굴)은 녹는 암석 안의 물 높이(아래 지하수면) 아래가 물입니다. 땅 위는 수면 아래가 물입니다.
            double lvl = d1 < 0.0 ? cols.ZGwLower[c] : hW;
            if (wD0)
            {
                oD0[p] = d0;
            }
            if (wD1)
            {
                oD1[p] = d1;
            }
            if (wDCave)
            {
                oDCave[p] = dcave;
            }
            if (wD)
            {
                oD[p] = dFinal;
            }
            if (wSolid)
            {
                oSolid[p] = solid;
            }
            if (wRock)
            {
                oRock[p] = rock;
            }
            if (wMat)
            {
                oMat[p] = dFinal <= 0.0 ? solid : MaterialEmpty;
            }
            if (wWater)
            {
                oWater[p] = dFinal > 0.0 && z < lvl;
            }
            if (wHw)
            {
                oHw[p] = hW;
            }
        });
        bool wSurface = (need & VolumeField.Surface) != 0;
        bool wUnder = (need & VolumeField.Under) != 0;
        bool wZgw = (need & VolumeField.ZGw) != 0;
        double[] surface = wSurface ? new double[mN] : [];
        bool[] under = wUnder ? new bool[mN] : [];
        double[] zgw = wZgw ? new double[mN] : [];
        if (wSurface || wUnder || wZgw)
        {
            // under 는 d1 로 정하므로, d1 을 요청하지 않았으면 같은 식으로 다시 구합니다.
            double[] d1Under = wUnder && !wD1 ? EvaluateCore(cols, col, px, py, up, noiseBandM, VolumeField.D1).D1 : oD1;
            for (int p = 0; p < mN; p++)
            {
                long c = col[p];
                if (wSurface)
                {
                    surface[p] = cols.ZSurface[c] + (cols.M[c] * _amp * xi[p]);
                }
                if (wUnder)
                {
                    under[p] = d1Under[p] < 0;
                }
                if (wZgw)
                {
                    zgw[p] = cols.ZGw[c];
                }
            }
        }
        return new VolumeEval
        {
            D0 = oD0,
            D1 = oD1,
            DCave = oDCave,
            D = oD,
            WaterLevel = oHw,
            Material = oMat,
            SolidMaterial = oSolid,
            Rock = oRock,
            Water = oWater,
            Surface = surface,
            Under = under,
            ZGw = zgw,
        };
    }

    private static double[] CheckPoints(double[] points)
    {
        if (points.Length % 3 != 0)
        {
            throw new ArgumentException($"points 는 (M, 3) 배열이어야 합니다: 받은 길이 {points.Length}");
        }
        foreach (double v in points)
        {
            if (!double.IsFinite(v))
            {
                throw new ArgumentException("points 에 NaN 이나 inf 가 있습니다");
            }
        }
        return points;
    }

    /// <summary>점마다 계산의 모든 중간값 (evaluate). points: (M, 3) 국소 (동, 북, 위) [m].</summary>
    public VolumeEval Evaluate(double[] points, double noiseBandM = double.PositiveInfinity)
        => EvaluateFields(points, VolumeField.All, noiseBandM);

    /// <summary>
    /// <see cref="Evaluate"/> 에서 need 로 고른 값만 배열로 돌려줍니다 (나머지는 빈 배열). 점마다 값은 Evaluate 와 같습니다.
    /// 덩어리(ChunkPoints 점)마다 결과를 바로 제자리에 옮겨, 모든 값을 덩어리째 들고 있다가 이어 붙이지 않습니다.
    /// </summary>
    public VolumeEval EvaluateFields(double[] points, VolumeField need, double noiseBandM = double.PositiveInfinity)
    {
        double[] pts = CheckPoints(points);
        int mN = pts.Length / 3;
        if (mN == 0)
        {
            return EvaluateCore(Columns([], []), [], [], [], [], 0.0, need);
        }
        VolumeEval? whole = null;
        for (int s = 0; s < mN; s += ChunkPoints)
        {
            int e = Math.Min(s + ChunkPoints, mN);
            int len = e - s;
            double[] px = new double[len];
            double[] py = new double[len];
            double[] pz = new double[len];
            for (int i = 0; i < len; i++)
            {
                px[i] = pts[(s + i) * 3];
                py[i] = pts[((s + i) * 3) + 1];
                pz[i] = pts[((s + i) * 3) + 2];
            }
            ColumnValues cols = Columns(px, py);
            long[] col = new long[len];
            for (int i = 0; i < len; i++)
            {
                col[i] = i;
            }
            VolumeEval part = EvaluateCore(cols, col, px, py, pz, noiseBandM, need);
            if (len == mN)
            {
                return part;
            }
            whole ??= Allocate(need, mN);
            CopyInto(part, whole, s);
        }
        return whole!;
    }

    private static VolumeEval Allocate(VolumeField need, int n)
    {
        T[] A<T>(VolumeField f) => (need & f) != 0 ? new T[n] : [];
        return new VolumeEval
        {
            D0 = A<double>(VolumeField.D0),
            D1 = A<double>(VolumeField.D1),
            DCave = A<double>(VolumeField.DCave),
            D = A<double>(VolumeField.D),
            WaterLevel = A<double>(VolumeField.WaterLevel),
            Material = A<byte>(VolumeField.Material),
            SolidMaterial = A<byte>(VolumeField.SolidMaterial),
            Rock = A<byte>(VolumeField.Rock),
            Water = A<bool>(VolumeField.Water),
            Surface = A<double>(VolumeField.Surface),
            Under = A<bool>(VolumeField.Under),
            ZGw = A<double>(VolumeField.ZGw),
        };
    }

    // 요청하지 않은 값은 빈 배열이라 길이 0 을 옮깁니다.
    private static void CopyInto(VolumeEval part, VolumeEval whole, int at)
    {
        Array.Copy(part.D0, 0, whole.D0, part.D0.Length == 0 ? 0 : at, part.D0.Length);
        Array.Copy(part.D1, 0, whole.D1, part.D1.Length == 0 ? 0 : at, part.D1.Length);
        Array.Copy(part.DCave, 0, whole.DCave, part.DCave.Length == 0 ? 0 : at, part.DCave.Length);
        Array.Copy(part.D, 0, whole.D, part.D.Length == 0 ? 0 : at, part.D.Length);
        Array.Copy(part.WaterLevel, 0, whole.WaterLevel, part.WaterLevel.Length == 0 ? 0 : at, part.WaterLevel.Length);
        Array.Copy(part.Material, 0, whole.Material, part.Material.Length == 0 ? 0 : at, part.Material.Length);
        Array.Copy(part.SolidMaterial, 0, whole.SolidMaterial, part.SolidMaterial.Length == 0 ? 0 : at, part.SolidMaterial.Length);
        Array.Copy(part.Rock, 0, whole.Rock, part.Rock.Length == 0 ? 0 : at, part.Rock.Length);
        Array.Copy(part.Water, 0, whole.Water, part.Water.Length == 0 ? 0 : at, part.Water.Length);
        Array.Copy(part.Surface, 0, whole.Surface, part.Surface.Length == 0 ? 0 : at, part.Surface.Length);
        Array.Copy(part.Under, 0, whole.Under, part.Under.Length == 0 ? 0 : at, part.Under.Length);
        Array.Copy(part.ZGw, 0, whole.ZGw, part.ZGw.Length == 0 ? 0 : at, part.ZGw.Length);
    }

    /// <summary>3D 샘플 함수 (sample): (d float32, material uint8 (빈 곳 255), water bool).</summary>
    public (float[] D, byte[] Material, bool[] Water) Sample(double[] points)
    {
        VolumeEval ev = EvaluateFields(points, VolumeField.D | VolumeField.Material | VolumeField.Water);
        return (Array.ConvertAll(ev.D, v => (float)v), ev.Material, ev.Water);
    }

    /// <summary>
    /// 수평 기둥 (x, y) (C,) 와 기둥마다 높이 up (C, Z) 의 격자를 한꺼번에 계산합니다 (evaluate_grid). 반환: keys 의 (C, Z) 배열.
    /// </summary>
    public Dictionary<string, Array> EvaluateGrid(double[] x, double[] y, double[] up, int zCount, double noiseBandM = double.PositiveInfinity, params string[] keys)
        => EvaluateGridCore(x, y, up, zCount, noiseBandM, 0.0, 0.0, keys);

    /// <summary>
    /// 칸이 동굴 통로보다 큰 격자(재질 부피)에 칠할 때 쓰는 evaluate_grid. spacingH, spacingV 는 격자의 가로·세로 간격 [m] 입니다.
    /// </summary>
    /// <remarks>
    /// 왜 필요한가: 격자점에서만 '빈 곳인가'를 물으면, 칸보다 가는 통로는 격자점 사이로 빠져 토막 납니다.
    /// 그래서 통로를 '어느 방향으로 놓여도 격자점 하나는 안에 드는 굵기'로 보고 칠합니다. 누운 통로는 가로·세로 간격으로 만든
    /// 직사각형의 대각선 절반, 서 있는 통로(수직굴)는 가로 간격 정사각형의 대각선 절반이 그 굵기입니다.
    /// 예: 가로 4 m, 세로 2 m 격자에서 반지름 2 m 인 누운 통로는 반지름 √(2² + 1²) ≈ 2.24 m 로 칠합니다.
    /// 이보다 굵은 통로는 제 굵기 그대로입니다. 동굴 메시와 입구 구멍은 이 함수를 쓰지 않습니다.
    /// </remarks>
    public Dictionary<string, Array> EvaluateGridCoarse(
        double[] x, double[] y, double[] up, int zCount, double spacingH, double spacingV, params string[] keys)
    {
        if (!(spacingH > 0.0 && spacingV > 0.0))
        {
            throw new ArgumentException($"격자 간격은 0 보다 커야 합니다. 받은 값: 가로 {spacingH}, 세로 {spacingV}");
        }
        double flat = 0.5 * Math.Sqrt((spacingH * spacingH) + (spacingV * spacingV));
        double steep = 0.5 * Math.Sqrt(2.0) * spacingH;
        return EvaluateGridCore(x, y, up, zCount, double.PositiveInfinity, flat, steep, keys);
    }

    private Dictionary<string, Array> EvaluateGridCore(
        double[] x, double[] y, double[] up, int zCount, double noiseBandM, double caveMinRadiusFlat, double caveMinRadiusSteep, string[] keys)
    {
        if (keys.Length == 0)
        {
            keys = ["d", "material", "water"];
        }
        int cN = x.Length;
        if (up.Length != cN * zCount)
        {
            throw new ArgumentException($"up 은 (C, Z) 모양이어야 합니다: 길이 {up.Length}, C = {cN}");
        }
        int notFinite = 0;
        Parallelism.ForChunks(0, up.Length, SelectChunkPoints, (lo, hi) =>
        {
            for (int p = lo; p < hi; p++)
            {
                if (!double.IsFinite(up[p]))
                {
                    System.Threading.Volatile.Write(ref notFinite, 1);
                    return;
                }
            }
        });
        if (notFinite != 0)
        {
            throw new ArgumentException("up 에 NaN 이나 inf 가 있습니다");
        }
        VolumeField need = VolumeField.None;
        foreach (string key in keys)
        {
            need |= VolumeEval.FieldOf(key);
        }
        var output = new Dictionary<string, Array>();
        int step = Math.Max(ChunkPoints / Math.Max(zCount, 1), 1);
        for (int s = 0; s < cN; s += step)
        {
            int e = Math.Min(s + step, cN);
            int len = e - s;
            ColumnValues cols = Columns(x[s..e], y[s..e]);
            long[] col = new long[len * zCount];
            double[] px = new double[len * zCount];
            double[] py = new double[len * zCount];
            double[] uz = new double[len * zCount];
            int s0 = s;
            Parallelism.For(0, len, c =>
            {
                for (int k = 0; k < zCount; k++)
                {
                    int p = (c * zCount) + k;
                    col[p] = c;
                    px[p] = x[s0 + c];
                    py[p] = y[s0 + c];
                    uz[p] = up[((s0 + c) * zCount) + k];
                }
            });
            VolumeEval ev = EvaluateCore(cols, col, px, py, uz, noiseBandM, need, caveMinRadiusFlat, caveMinRadiusSteep);
            foreach (string key in keys)
            {
                Array src = ev.Get(key);
                if (!output.TryGetValue(key, out Array? dst))
                {
                    dst = Array.CreateInstance(src.GetType().GetElementType()!, cN * zCount);
                    output[key] = dst;
                }
                Array.Copy(src, 0, dst, (long)s * zCount, src.Length);
            }
        }
        return output;
    }

    private double[] ByChunks(Func<double[], double[], double[]> fn, double[] x, double[] y)
    {
        if (x.Length != y.Length)
        {
            throw new ArgumentException($"x, y 는 같은 (C,) 모양이어야 합니다: ({x.Length},) ({y.Length},)");
        }
        if (x.Length <= ChunkPoints)
        {
            return fn(x, y);
        }
        var parts = new List<double>();
        for (int s = 0; s < x.Length; s += ChunkPoints)
        {
            int e = Math.Min(s + ChunkPoints, x.Length);
            parts.AddRange(fn(x[s..e], y[s..e]));
        }
        return parts.ToArray();
    }

    /// <summary>동굴을 빼고 강바닥을 깎은 지표 높이 (surface_height, d₁ = 0 의 근).</summary>
    public double[] SurfaceHeight(double[] x, double[] y) => ByChunks(SurfaceHeightCore, x, y);

    private double[] SurfaceHeightCore(double[] x, double[] y)
    {
        ColumnValues cols = Columns(x, y);
        double[] h = (double[])cols.ZSurface.Clone();
        int[] noisy = Enumerable.Range(0, x.Length).Where(c => cols.M[c] > 0).ToArray();
        if (_amp > 0 && noisy.Length > 0)
        {
            double[] xs = noisy.Select(c => x[c]).ToArray();
            double[] ys = noisy.Select(c => y[c]).ToArray();
            double[] b = noisy.Select(c => cols.ZSurface[c]).ToArray();
            double[] amp = noisy.Select(c => cols.M[c] * _amp).ToArray();
            double[] hh = (double[])b.Clone();
            for (int it = 0; it < SurfaceFixedPointIters; it++)
            {
                double[] nz = DetailNoise(xs, ys, hh);
                for (int q = 0; q < hh.Length; q++)
                {
                    hh[q] = b[q] + (amp[q] * nz[q]);
                }
            }
            for (int q = 0; q < noisy.Length; q++)
            {
                h[noisy[q]] = hh[q];
            }
        }
        var todo = new List<int>();
        for (int c = 0; c < x.Length; c++)
        {
            double hw = cols.RiverHalfWidth[c];
            double dd = cols.RiverDepth[c];
            double ell = cols.RiverDist[c];
            double dRiv = double.PositiveInfinity;
            if (hw > 0 && dd > 0 && ell < FarM)
            {
                double a = ell / hw;
                double v = (cols.ZSurface[c] - cols.RiverBank[c]) / dd;
                dRiv = Math.Min(hw, dd) * (Math.Sqrt((a * a) + (v * v)) - 1.0);
            }
            if (dRiv < RiverSmoothKM && cols.M[c] <= 0)
            {
                todo.Add(c);
            }
        }
        Parallelism.ForEach(todo, c =>
        {
            double hw = cols.RiverHalfWidth[c];
            double dd = cols.RiverDepth[c];
            double a = cols.RiverDist[c] / hw;
            double zs = cols.ZSurface[c];
            double zq = cols.RiverBank[c];
            double lo = NpMath.PyMin(zs, zq - dd) - (4.0 * (RiverSmoothKM + dd + 1.0));
            double hi = zs + RiverSmoothKM + 1.0;
            for (int it = 0; it < SurfaceBisectIters; it++)
            {
                double mid = 0.5 * (lo + hi);
                double v = (mid - zq) / dd;
                double dRiv = NpMath.PyMin(hw, dd) * (Math.Sqrt((a * a) + (v * v)) - 1.0);
                double f = Smax(mid - zs, -dRiv, RiverSmoothKM);
                if (f > 0.0)
                {
                    hi = mid;
                }
                else
                {
                    lo = mid;
                }
            }
            h[c] = 0.5 * (lo + hi);
        });
        return h;
    }

    /// <summary>물 규칙에 쓰는 지상 수면 h_w (water_surface). 없으면 NaN.</summary>
    public double[] WaterSurface(double[] x, double[] y) => ByChunks((xx, yy) =>
    {
        ColumnValues cols = Columns(xx, yy);
        double[] o = new double[xx.Length];
        for (int c = 0; c < o.Length; c++)
        {
            bool inside = cols.RiverHalfWidth[c] > 0 && cols.RiverDist[c] <= cols.RiverHalfWidth[c];
            o[c] = inside ? Fmax(cols.LakeLevel[c], cols.RiverLevel[c]) : cols.LakeLevel[c];
        }
        return o;
    }, x, y);

    /// <summary>
    /// 회랑 둘레를 그리는 히어로 칸마다의 지표와 수면 [m] (칸 중심 순서). 수면이 없는 칸은 NaN.
    /// </summary>
    /// <remarks>
    /// 히어로 칸의 높이(Z)는 강둑의 높이라, 깊은 강의 바닥을 담지 않습니다. 회랑만 강바닥을 파면 가장자리에서 강이 끊기고 벽이 섭니다.
    /// 그래서 강의 반폭이 칸 한 변 이상인 넓은 강 안의 칸은 강바닥 높이로 낮추고, 그 위에 수면을 둡니다.
    /// 더 좁은 강은 칸 중심이 강을 비켜 가는 일이 잦아 토막 난 웅덩이가 되므로 그대로 둡니다. 깊이도 3 m 를 넘지 않습니다.
    /// 예: 폭 687 m, 깊이 21.5 m 인 강(laptop 시드 3)은 강둑에서 21.5 m 낮은 바닥과 그 위의 수면을 얻습니다.
    /// </remarks>
    public (double[] Ground, double[] Water) Surroundings()
    {
        (double[] x, double[] y) = CellCenters();
        double[] bed = SurfaceHeight(x, y);
        double[] level = ByChunks((xx, yy) =>
        {
            ColumnValues cols = Columns(xx, yy);
            double[] o = new double[xx.Length];
            for (int c = 0; c < o.Length; c++)
            {
                bool wide = cols.RiverHalfWidth[c] >= Dx && cols.RiverDist[c] <= cols.RiverHalfWidth[c];
                o[c] = wide ? Fmax(cols.LakeLevel[c], cols.RiverLevel[c]) : cols.LakeLevel[c];
            }
            return o;
        }, x, y);
        double[] ground = (double[])Z.Clone();
        for (int c = 0; c < ground.Length; c++)
        {
            double low = Math.Min(ground[c], bed[c]);
            if (double.IsFinite(level[c]) && level[c] > low)
            {
                ground[c] = low;
            }
            else
            {
                level[c] = double.NaN;
            }
        }
        return (ground, level);
    }

    /// <summary>지하수면 z_gw (water_table, 쌍선형 보간).</summary>
    public double[] WaterTable(double[] x, double[] y) => MapBilinear(ZGwMap, x, y);

    /// <summary>아래 지하수면 (water_table_lower, 쌍선형 보간). 동굴 안 물 높이입니다.</summary>
    public double[] WaterTableLower(double[] x, double[] y) => MapBilinear(ZGwLowerMap, x, y);

    // 칸 지도 map 을 (x, y) 에서 쌍선형으로 읽습니다 (Columns 의 zgw 와 같은 식).
    private double[] MapBilinear(double[] map, double[] x, double[] y)
    {
        if (x.Length != y.Length)
        {
            throw new ArgumentException($"x, y 는 같은 (C,) 모양이어야 합니다: ({x.Length},) ({y.Length},)");
        }
        for (int i = 0; i < x.Length; i++)
        {
            if (!double.IsFinite(x[i]) || !double.IsFinite(y[i]))
            {
                throw new ArgumentException("x, y 에 NaN 이나 inf 가 있습니다");
            }
        }
        // 강·동굴·층 값은 필요 없어 계산하지 않습니다.
        int nx = Nx;
        int ny = Ny;
        double[] o = new double[x.Length];
        Parallelism.For(0, x.Length, c =>
        {
            double fi = ((x[c] - X0) / Dx) - 0.5;
            double fj = ((Y0 - y[c]) / Dx) - 0.5;
            fi = NpMath.PyMin(NpMath.PyMax(fi, 0.0), nx - 1.0);
            fj = NpMath.PyMin(NpMath.PyMax(fj, 0.0), ny - 1.0);
            int i0 = Math.Min((int)Math.Floor(fi), nx - 2);
            int j0 = Math.Min((int)Math.Floor(fj), ny - 2);
            double tx = fi - i0;
            double ty = fj - j0;
            double w00 = (1.0 - tx) * (1.0 - ty);
            double w10 = tx * (1.0 - ty);
            double w01 = (1.0 - tx) * ty;
            double w11 = tx * ty;
            int c00 = (j0 * nx) + i0;
            int c10 = (j0 * nx) + i0 + 1;
            int c01 = ((j0 + 1) * nx) + i0;
            int c11 = ((j0 + 1) * nx) + i0 + 1;
            o[c] = (w00 * map[c00]) + (w10 * map[c10]) + (w01 * map[c01]) + (w11 * map[c11]);
        });
        return o;
    }

}
