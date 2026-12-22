using System;
using System.Collections.Generic;
using Gaia.Core;
using Gaia.Numerics;

namespace Gaia.Planet;

/// <summary>화산 하나.</summary>
/// <param name="Unit">행성 중심에서 화산 가운데를 향하는 단위 벡터 (3).</param>
/// <param name="Kind">종류 (<see cref="Volcanoes.KindArc"/> 등).</param>
/// <param name="AgeYr">다 자란 뒤 지난 햇수 [yr].</param>
/// <param name="HeightM">깎이기 전의 높이 [m] (밑면에서 꼭대기까지).</param>
/// <param name="BaseRadiusM">밑면 반지름 [m].</param>
/// <param name="SummitRadiusM">꼭대기의 평평한 자리의 반지름 [m] (방패 모양 화산은 0).</param>
/// <param name="CraterRadiusM">분화구 반지름 [m].</param>
/// <param name="Id">해시에 쓰는 번호 (L0 칸 번호 × 256 + 칸 안의 순서).</param>
public sealed record Volcano(
    double[] Unit, byte Kind, double AgeYr, double HeightM, double BaseRadiusM, double SummitRadiusM, double CraterRadiusM, long Id)
{
    /// <summary>묽은 현무암 용암이 넓게 퍼져 방패처럼 완만한 화산인지. 용암 동굴은 이런 화산에만 생깁니다.</summary>
    public bool IsShield => Kind != Volcanoes.KindArc;

    /// <summary>
    /// 가운데에서 r [m] 떨어진 곳의 화산 겉면의 높이 [m] (밑면이 0). 밑면 반지름 밖에서는 같은 곡선을 이어 음수가 됩니다.
    /// 용암이 밑면보다 낮은 골짜기로 얼마나 내려가는지를 이 값으로 정합니다.
    /// </summary>
    public double SurfaceAt(double r)
    {
        double z = IsShield
            ? Volcanoes.ShieldProfile(r, HeightM, BaseRadiusM)
            : Volcanoes.ConeProfile(r, HeightM, BaseRadiusM, SummitRadiusM);
        if (r < CraterRadiusM)
        {
            double q = r / CraterRadiusM;
            z -= Volcanoes.CraterDepthRatio * 2.0 * CraterRadiusM * (1.0 - (q * q));
        }
        return z;
    }

    /// <summary>평평한 땅에 놓았을 때 화산이 땅을 높이는 양 [m] (깎이기 전).</summary>
    public double RiseAt(double r) => r >= BaseRadiusM ? 0.0 : Math.Max(SurfaceAt(r), 0.0);
}

/// <summary>설정 [volcanoes] 의 값. 뜻과 단위는 configs/planets/earth.toml 의 주석에 있습니다.</summary>
public sealed record VolcanoSettings(
    double ArcSpacingM, double RiftSpacingM, double BeltHalfWidthM, double ActiveYr, double KeepYr,
    double ConeVolumeM3, double ConeVolumeSpread, double ConeHeightRatio, double ShieldHeightRatio,
    int Hotspots, double HotspotSpacingM, double HotspotMaxAgeYr, double IslandVolumeM3, double IslandVolumeSpread,
    double SwellHeightM, double SwellRadiusM, double YoungErodibility, double TubeDensityPerM2, double TubeSurvivalYr, double TubeLengthM,
    double ArcIslandVolumeM3);

/// <summary>
/// 판이 만드는 화산의 자리와 크기 (docs/pipeline.md 4.10).
/// </summary>
/// <remarks>
/// 왜 필요한가: 화산호 띠의 암석은 화산암이지만 솔버가 만든 산은 강이 깎은 산이라, 원뿔 모양 화산이 하나도 없었습니다.
/// 화산은 세 곳에 생깁니다.
/// 1. 화산호: 바다 판이 다른 판 밑으로 파고드는 곳의 위쪽 판. 해구에서 약 200 km 떨어진 선(<see cref="Uplift.ArcDistanceM"/>)을 따라
///    띄엄띄엄 섭니다. 100 km 에 활화산 2.5개꼴입니다 (Adam 외, arXiv 2310.19326: 화산 561개, 구간 평균 1.1~4.4개). 간격은 고르지
///    않고 무작위에 가깝습니다 (de Bremond d'Ars 외 1995). 그래서 칸마다 기대 수를 정하고 해시로 개수를 뽑습니다.
/// 2. 열곡: 대륙이 갈라지는 선.
/// 3. 열점: 맨틀의 뜨거운 자리. 열점은 제자리에 있고 판이 그 위를 지나가므로, 나이가 t 인 화산은 판이 t 년 동안 실어 간 자리에
///    있습니다. 그래서 화산이 판이 움직이는 방향으로 줄지어 섭니다 (하와이 열도).
/// 화산의 밑면 지름은 가운데값이 약 9 km 라 20 km 칸에는 담기지 않습니다. 행성 지도에는 칸마다 개수·종류·가장 젊은 나이만 두고,
/// 크기와 자리는 칸 번호의 해시로 다시 만들어(<see cref="InCell"/>) 히어로 유역에서 25 m 칸으로 그립니다. 바다의 열점 화산은 밑면이
/// 수십 km 라 행성 지도의 바다 밑을 바로 높입니다. 해수면을 넘으면 섬이 됩니다.
/// </remarks>
public static class Volcanoes
{
    public const byte KindArc = 1;
    public const byte KindHotspot = 2;
    public const byte KindRift = 3;

    /// <summary>원뿔 화산의 꼭대기 반지름 ÷ 밑면 반지름 (화산 약 750개의 가운데값, Grosse 외 2013).</summary>
    public const double SummitRatio = 0.19;

    /// <summary>방패 화산의 단면 z = H·(1 − (r/R)^p) 의 p (가정. 볼록하다는 것만 관측됨).</summary>
    public const double ShieldPower = 1.5;

    /// <summary>분화구 깊이 ÷ 지름 (가정).</summary>
    public const double CraterDepthRatio = 0.2;

    /// <summary>꼭대기 전체가 꺼진 큰 분화구를 가진 화산의 비율: 원뿔 10%, 방패 33% (Grosse 외 2013).</summary>
    public const double LargeCraterShareCone = 0.10;
    public const double LargeCraterShareShield = 0.33;

    /// <summary>보통 분화구의 반지름 [m] (가정).</summary>
    public const double CraterRadiusM = 200.0;

    /// <summary>화산 부피의 범위 ÷ 가운데값. 지구에서 잰 0.2~250 km³ (가운데값 18 km³)입니다.</summary>
    public const double VolumeMinRatio = 0.2 / 18.0;
    public const double VolumeMaxRatio = 250.0 / 18.0;

    private const long StreamCount = 9101;
    private const long StreamShape = 9102;
    private const long StreamHotspot = 9103;
    private const int MaxPerCell = 200;

    /// <summary>설정을 읽습니다. [volcanoes] 가 없거나(옛 묶음) enabled = false 면 null.</summary>
    public static VolcanoSettings? Settings(Config cfg)
    {
        if (!cfg.Contains("volcanoes") || !cfg.B("volcanoes.enabled"))
        {
            return null;
        }
        double F(string key)
        {
            double v = cfg.F("volcanoes." + key);
            return v >= 0.0 && double.IsFinite(v)
                ? v
                : throw new ArgumentException($"volcanoes.{key} 는 0 이상의 유한한 값이어야 합니다. 받은 값: {v}");
        }
        double Positive(string key)
        {
            double v = F(key);
            return v > 0.0 ? v : throw new ArgumentException($"volcanoes.{key} 는 0 보다 커야 합니다. 받은 값: {v}. 화산을 끄려면 volcanoes.enabled = false 로 두세요.");
        }
        return new VolcanoSettings(
            Positive("arc_spacing_m"), Positive("rift_spacing_m"), Positive("belt_half_width_m"), Positive("active_yr"), Positive("keep_yr"),
            Positive("cone_volume_m3"), F("cone_volume_spread"), Positive("cone_height_ratio"), Positive("shield_height_ratio"),
            (int)F("hotspots"), Positive("hotspot_spacing_m"), Positive("hotspot_max_age_yr"), Positive("island_volume_m3"),
            F("island_volume_spread"), F("swell_height_m"), Positive("swell_radius_m"), Positive("young_erodibility"),
            F("tube_density_per_m2"), Positive("tube_survival_yr"), Positive("tube_length_m"),
            // 이 키가 없던 묶음은 바다의 화산도 육지 화산의 부피로 둡니다.
            cfg.FOr("volcanoes.arc_island_volume_m3", 0.0) > 0.0 ? Positive("arc_island_volume_m3") : Positive("cone_volume_m3"));
    }

    /// <summary>
    /// 원뿔 화산의 단면 [m] (밑면 밖은 음수): 꼭대기 반지름 rs 까지 평평, 그 아래 절반 높이까지는 곧은 비탈, 나머지 절반은 로그 곡선으로 완만해집니다
    /// (Karátson 외 2010 이 고른 화산 20개의 모양). 두 비탈이 만나는 반지름은 높이와 경사가 함께 이어지도록 정합니다.
    /// </summary>
    public static double ConeProfile(double r, double height, double baseRadius, double rs)
    {
        if (r <= rs)
        {
            return height;
        }
        double rm = JoinRatio(rs / baseRadius) * baseRadius;
        return r < rm
            ? height - (0.5 * height * (r - rs) / (rm - rs))
            : 0.5 * height * Math.Log(baseRadius / r) / Math.Log(baseRadius / rm);
    }

    /// <summary>방패 화산의 단면 [m] (밑면 밖은 음수): 꼭대기가 완만하고 가장자리로 갈수록 조금 가팔라집니다.</summary>
    public static double ShieldProfile(double r, double height, double baseRadius) =>
        height * (1.0 - Math.Pow(r / baseRadius, ShieldPower));

    // 두 비탈이 만나는 반지름 ÷ 밑면 반지름 m: ln(1/m) = 1 − s/m 의 큰 근 (s = 꼭대기 반지름 ÷ 밑면 반지름).
    private static double JoinRatio(double s)
    {
        double lo = s;
        double hi = 1.0;
        // f(m) = ln m + 1 − s/m 은 m 과 함께 커지고 f(s) = ln s < 0, f(1) = 1 − s > 0 입니다.
        for (int i = 0; i < 60; i++)
        {
            double m = 0.5 * (lo + hi);
            if (Math.Log(m) + 1.0 - (s / m) < 0.0)
            {
                lo = m;
            }
            else
            {
                hi = m;
            }
        }
        return 0.5 * (lo + hi);
    }

    /// <summary>원뿔 화산의 부피 ÷ (높이 × 밑면 반지름²). 꼭대기 비율 0.19 에서 약 1.10 입니다.</summary>
    public static double ConeVolumeFactor(double s)
    {
        double m = JoinRatio(s);
        // 위쪽 곧은 비탈: ∫ r·(1 − (r − s)/(2(m − s))) dr, 아래쪽: ∫ r·ln(1/r) dr ÷ (2·ln(1/m)).
        double w = m - s;
        double upper = (0.5 * ((m * m) - (s * s))) - ((((m * m * m) - (s * s * s)) / 3.0 - (0.5 * s * ((m * m) - (s * s)))) / (2.0 * w));
        double lower = (0.25 - (0.5 * m * m * Math.Log(1.0 / m)) - (0.25 * m * m)) / (2.0 * Math.Log(1.0 / m));
        return 2.0 * Math.PI * ((0.5 * s * s) + upper + lower);
    }

    /// <summary>부피에서 (높이, 밑면 반지름) [m]. heightRatio 는 높이 ÷ 밑면 지름입니다.</summary>
    public static (double Height, double BaseRadius) SizeFromVolume(double volume, double heightRatio, bool shield)
    {
        double c = shield ? Math.PI * ShieldPower / (ShieldPower + 2.0) : ConeVolumeFactor(SummitRatio);
        double r = Math.Cbrt(volume / (2.0 * c * heightRatio));
        return (2.0 * heightRatio * r, r);
    }

    /// <summary>해시로 뽑은 표준 정규 분포 값 (Box–Muller).</summary>
    private static double Normal(long seed, long stream, long id) =>
        Math.Sqrt(-2.0 * Math.Log(1.0 - Hashing.HashUnit(seed, stream, id * 2))) * Math.Cos(2.0 * Math.PI * Hashing.HashUnit(seed, stream, (id * 2) + 1));

    private static double Volume(double median, double spread, double z) =>
        median * Math.Min(Math.Max(Math.Exp(spread * z), VolumeMinRatio), VolumeMaxRatio);

    // 기대 수 mean 인 푸아송 분포에서 u (0~1) 번째 값.
    private static int Poisson(double mean, double u)
    {
        double p = Math.Exp(-mean);
        double acc = p;
        int k = 0;
        while (u >= acc && k < MaxPerCell)
        {
            k++;
            p *= mean / k;
            acc += p;
        }
        return k;
    }

    /// <summary>
    /// 행성 지도의 화산. 반환 fields: volcano_count (칸 안의 화산 수), volcano_kind, volcano_age_yr (가장 젊은 화산의 나이, 없으면 NaN).
    /// SeafloorRiseM: 바다의 열점이 바다 밑을 높이는 양 [m] (N,).
    /// fields 에는 plate_id, crust_type, subduction_side, convergence_kind, dist_convergent_m, dist_divergent_m, ocean_age_myr 가 있어야 합니다.
    /// omega: (M, 3) 판의 회전 벡터 [rad/yr] (없으면 열점을 두지 않음).
    /// </summary>
    public static (FieldSet Fields, double[] SeafloorRiseM) Place(CellGraph graph, FieldSet fields, double[]? omega, Config cfg)
    {
        int n = graph.NCells;
        byte[] count = new byte[n];
        byte[] kind = new byte[n];
        double[] age = new double[n];
        Array.Fill(age, NpMath.NaN);
        double[] rise = new double[n];
        var output = new FieldSet { ["volcano_count"] = count, ["volcano_kind"] = kind, ["volcano_age_yr"] = age };
        VolcanoSettings? st = Settings(cfg);
        if (st is null)
        {
            return (output, rise);
        }
        long seed = cfg.I("planet.seed");
        byte[] crust = fields.Get<byte>("crust_type");
        sbyte[] side = fields.Get<sbyte>("subduction_side");
        byte[] conv = fields.Get<byte>("convergence_kind");
        double[] dConv = fields.GetFloat64("dist_convergent_m");
        double[] dDiv = fields.GetFloat64("dist_divergent_m");
        double dArc = Uplift.ArcDistanceM(cfg);
        // 띠는 적어도 칸 하나보다 넓어야 선을 따라 끊기지 않습니다. 기대 수를 띠의 넓이로 나누므로 띠의 폭은 수에 영향을 주지 않습니다.
        double half = Math.Max(st.BeltHalfWidthM, 0.6 * graph.Spacing);
        // 활화산의 수에, 식은 뒤에도 모양이 남은 화산을 더합니다: 남는 햇수 ÷ 활동하는 햇수 배.
        double all = st.KeepYr / st.ActiveYr;
        for (int c = 0; c < n; c++)
        {
            bool arc = side[c] == 1 && (conv[c] == Plates.KindOceanContinent || conv[c] == Plates.KindOceanOcean)
                && Math.Abs(dConv[c] - dArc) <= half;
            // 열곡의 띠는 선의 양쪽에 있어 거리 0 ~ half 의 폭이 2·half 입니다.
            bool rift = crust[c] == 1 && dDiv[c] <= half;
            if (!arc && !rift)
            {
                continue;
            }
            double mean = graph.Area[c] / (2.0 * half) / (arc ? st.ArcSpacingM : st.RiftSpacingM) * all;
            int k = Poisson(mean, Hashing.HashUnit(seed, StreamCount, c));
            if (k == 0)
            {
                continue;
            }
            count[c] = (byte)k;
            kind[c] = arc ? KindArc : KindRift;
            double youngest = double.PositiveInfinity;
            for (int j = 0; j < k; j++)
            {
                youngest = Math.Min(youngest, AgeInCell(seed, c, j, st));
            }
            age[c] = youngest;
        }
        if (omega is not null)
        {
            PlaceHotspots(graph, fields, omega, st, seed, cfg.F("planet.radius_m"), count, kind, age, rise);
        }
        return (output, rise);
    }

    private static double AgeInCell(long seed, long cell, int j, VolcanoSettings st) =>
        st.KeepYr * Hashing.HashUnit(seed, StreamShape, (((cell * 256) + j) * 8) + 7);

    // 열점마다, 판이 실어 간 자리를 따라 화산을 하나씩 놓습니다.
    private static void PlaceHotspots(
        CellGraph graph, FieldSet fields, double[] omega, VolcanoSettings st, long seed, double radius, byte[] count, byte[] kind,
        double[] age, double[] rise)
    {
        double[] unit = graph.Unit();
        int[] plate = fields.Get<int>("plate_id");
        byte[] crust = fields.Get<byte>("crust_type");
        double[] seaAge = fields.GetFloat64("ocean_age_myr");
        int nFace = (int)graph.Shape[1];
        int n = graph.NCells;
        var swells = new List<double[]>();
        for (int h = 0; h < st.Hotspots; h++)
        {
            double pz = (2.0 * Hashing.HashUnit(seed, StreamHotspot, h * 1000L)) - 1.0;
            double lon = 2.0 * Math.PI * Hashing.HashUnit(seed, StreamHotspot, (h * 1000L) + 1);
            double rxy = Math.Sqrt(Math.Max(1.0 - (pz * pz), 0.0));
            double[] p0 = [rxy * Math.Cos(lon), rxy * Math.Sin(lon), pz];
            int home = Cubesphere.CellOf(p0[0], p0[1], p0[2], nFace);
            int k = plate[home];
            double[] w = [omega[k * 3], omega[(k * 3) + 1], omega[(k * 3) + 2]];
            double wn = LinAlg.Norm3(w);
            double[] v = new double[3];
            LinAlg.Cross3(w, p0, v);
            double speed = LinAlg.Norm3(v) * radius;
            double gap = speed > 0.0 ? st.HotspotSpacingM / speed : double.PositiveInfinity;
            double phase = Hashing.HashUnit(seed, StreamHotspot, (h * 1000L) + 2);
            for (int j = 0; j < 500; j++)
            {
                // 판이 거의 움직이지 않으면 화산 하나만 자랍니다.
                double t = double.IsFinite(gap) ? (phase + j) * gap : phase * st.ActiveYr;
                if (t > st.HotspotMaxAgeYr || (j > 0 && !double.IsFinite(gap)))
                {
                    break;
                }
                double[] q = wn > 0.0 ? Rotate(p0, w, wn, wn * t) : p0;
                int c = Cubesphere.CellOf(q[0], q[1], q[2], nFace);
                bool sea = crust[c] == 0;
                // 판을 벗어나거나, 그 자리의 바다 밑이 화산보다 젊으면 사슬이 끝납니다.
                if (plate[c] != k || (sea && seaAge[c] * 1.0e6 < t))
                {
                    break;
                }
                if (!sea && t > st.KeepYr)
                {
                    break;
                }
                // 한 칸에 종류가 다른 화산이 겹치면 열점을 남깁니다.
                bool fresh = kind[c] != KindHotspot;
                count[c] = 1;
                kind[c] = KindHotspot;
                age[c] = fresh ? t : Math.Min(age[c], t);
                if (sea)
                {
                    double z = Normal(seed, StreamHotspot, (h * 1000L) + 10 + j);
                    (double height, double r) = SizeFromVolume(
                        Volume(st.IslandVolumeM3, st.IslandVolumeSpread, z), st.ShieldHeightRatio, shield: true);
                    int cc = c * 3;
                    double[] top = [unit[cc], unit[cc + 1], unit[cc + 2]];
                    // 화산 밑면 밖의 칸은 곧은 거리만 보고 건너뜁니다.
                    double far2 = Sq(r / radius);
                    Parallelism.For(0, n, i =>
                    {
                        if (crust[i] == 0 && Sq(unit[i * 3] - top[0]) + Sq(unit[(i * 3) + 1] - top[1]) + Sq(unit[(i * 3) + 2] - top[2]) < far2)
                        {
                            double d = radius * AngleTo(unit, i, top);
                            rise[i] = Math.Max(rise[i], ShieldProfile(d, height, r));
                        }
                    });
                }
            }
            // 열점 위의 바다 밑은 뜨거운 맨틀에 떠받쳐 넓게 부풀어 있습니다. 섬은 이 부푼 자리를 벗어나면서 가라앉습니다.
            if (st.SwellHeightM > 0.0 && crust[home] == 0)
            {
                swells.Add(p0);
            }
        }
        Parallelism.For(0, n, i =>
        {
            if (crust[i] != 0)
            {
                return;
            }
            double s = 0.0;
            foreach (double[] p in swells)
            {
                double d = radius * AngleTo(unit, i, p) / st.SwellRadiusM;
                s = Math.Max(s, st.SwellHeightM * Math.Exp(-(d * d)));
            }
            rise[i] += s;
        });
    }

    private static double AngleTo(double[] unit, int i, double[] p) =>
        2.0 * Math.Asin(Math.Min(0.5 * Math.Sqrt(
            Sq(unit[i * 3] - p[0]) + Sq(unit[(i * 3) + 1] - p[1]) + Sq(unit[(i * 3) + 2] - p[2])), 1.0));

    private static double Sq(double x) => x * x;

    /// <summary>점 p 를 축 w (길이 wn) 둘레로 angle [rad] 만큼 돌립니다 (로드리게스 회전).</summary>
    public static double[] Rotate(double[] p, double[] w, double wn, double angle)
    {
        double[] a = [w[0] / wn, w[1] / wn, w[2] / wn];
        double[] x = new double[3];
        LinAlg.Cross3(a, p, x);
        double cos = Math.Cos(angle);
        double sin = Math.Sin(angle);
        double along = ((a[0] * p[0]) + (a[1] * p[1]) + (a[2] * p[2])) * (1.0 - cos);
        return
        [
            (p[0] * cos) + (x[0] * sin) + (a[0] * along),
            (p[1] * cos) + (x[1] * sin) + (a[1] * along),
            (p[2] * cos) + (x[2] * sin) + (a[2] * along),
        ];
    }

    /// <summary>
    /// L0 칸 하나에 든 육지 화산들의 자리와 크기. 행성 지도의 volcano_count, volcano_kind, volcano_age_yr 와 칸 번호의 해시만 쓰므로,
    /// 행성 묶음을 다시 읽어도 같은 화산이 나옵니다. 자리는 칸 가운데에서 칸 간격의 0.35배 안입니다.
    /// 대륙 지각의 칸과, 바다 지각이지만 화산 줄이 물 위로 솟은 칸이 육지입니다.
    /// </summary>
    public static List<Volcano> InCell(CellGraph graph, FieldSet fields, int cell, VolcanoSettings st, long seed)
    {
        if (!fields.Contains("volcano_count"))
        {
            return [];
        }
        bool land = fields.Get<byte>("crust_type")[cell] == 1
            || (fields.Get<byte>("volcano_kind")[cell] == KindArc && !fields.Get<bool>("is_ocean")[cell]);
        return land ? Build(graph, fields, cell, st, seed, st.ConeVolumeM3) : [];
    }

    /// <summary>
    /// L0 바다 칸 하나에 든 화산 줄의 화산들. 높이는 바다 밑에서 잽니다. 물 위로 나오는지는 <see cref="WaterlineRadius"/> 로 정합니다.
    /// 바다 밑에서 자란 화산은 육지 화산보다 커서 부피의 가운데값(arc_island_volume_m3)을 따로 씁니다.
    /// </summary>
    public static List<Volcano> UnderSea(CellGraph graph, FieldSet fields, int cell, VolcanoSettings st, long seed) =>
        fields.Contains("volcano_count") && fields.Get<byte>("crust_type")[cell] == 0
            && fields.Get<byte>("volcano_kind")[cell] == KindArc && fields.Get<bool>("is_ocean")[cell]
            ? Build(graph, fields, cell, st, seed, st.ArcIslandVolumeM3)
            : [];

    /// <summary>수심 depth [m] 의 바다 밑에 선 화산이 물 위로 나온 부분의 반지름 [m]. 꼭대기가 물 밑이면 0 입니다.</summary>
    public static double WaterlineRadius(Volcano v, double depth)
    {
        if (v.HeightM <= depth)
        {
            return 0.0;
        }
        // 단면은 가운데에서 멀수록 낮아지므로 반씩 좁혀 수면과 만나는 자리를 찾습니다.
        double lo = 0.0;
        double hi = v.BaseRadiusM;
        for (int i = 0; i < 50; i++)
        {
            double r = 0.5 * (lo + hi);
            double z = v.IsShield ? ShieldProfile(r, v.HeightM, v.BaseRadiusM) : ConeProfile(r, v.HeightM, v.BaseRadiusM, v.SummitRadiusM);
            if (z > depth)
            {
                lo = r;
            }
            else
            {
                hi = r;
            }
        }
        return 0.5 * (lo + hi);
    }

    /// <summary>
    /// 칸보다 작은 화산섬. 칸 하나가 약 320 km² 라 넓이 수십 km² 의 섬은 바다 칸으로 남으므로, 칸마다 수와 크기를 따로 적습니다.
    /// 반환 fields: islet_count (섬의 수), islet_area_m2 (물 위 넓이의 합), islet_peak_m (가장 높은 꼭대기의 해발고도).
    /// bathymetry: 해수면에서 잰 바다 밑의 높이 [m] (바다는 음수).
    /// </summary>
    public static FieldSet Islets(CellGraph graph, FieldSet fields, double[] bathymetry, Config cfg)
    {
        int n = graph.NCells;
        byte[] count = new byte[n];
        double[] area = new double[n];
        double[] peak = new double[n];
        VolcanoSettings? st = Settings(cfg);
        if (st is not null)
        {
            long seed = cfg.I("planet.seed");
            byte[] kind = fields.Get<byte>("volcano_kind");
            for (int c = 0; c < n; c++)
            {
                if (kind[c] != KindArc)
                {
                    continue;
                }
                double depth = Math.Max(-bathymetry[c], 0.0);
                foreach (Volcano v in UnderSea(graph, fields, c, st, seed))
                {
                    double r = WaterlineRadius(v, depth);
                    if (r > 0.0)
                    {
                        count[c]++;
                        area[c] += Math.PI * r * r;
                        peak[c] = Math.Max(peak[c], v.HeightM - depth);
                    }
                }
            }
        }
        return new FieldSet { ["islet_count"] = count, ["islet_area_m2"] = area, ["islet_peak_m"] = peak };
    }

    private static List<Volcano> Build(CellGraph graph, FieldSet fields, int cell, VolcanoSettings st, long seed, double coneVolume)
    {
        var o = new List<Volcano>();
        int k = fields.Get<byte>("volcano_count")[cell];
        byte kind = fields.Get<byte>("volcano_kind")[cell];
        double[] p = [graph.Pos[cell * 3], graph.Pos[(cell * 3) + 1], graph.Pos[(cell * 3) + 2]];
        double np = LinAlg.Norm3(p);
        double[] u = [p[0] / np, p[1] / np, p[2] / np];
        // 칸 자리의 접평면 축 둘 (u 와 가장 덜 나란한 좌표축에서 만듦).
        double[] ax = new double[3];
        ax[Hero.Domain.ArgMinAbs(u)] = 1.0;
        double[] e1 = new double[3];
        LinAlg.Cross3(ax, u, e1);
        double n1 = LinAlg.Norm3(e1);
        e1 = [e1[0] / n1, e1[1] / n1, e1[2] / n1];
        double[] e2 = new double[3];
        LinAlg.Cross3(u, e1, e2);
        double span = 0.7 * graph.Spacing / np;
        for (int j = 0; j < k; j++)
        {
            long id = ((long)cell * 256) + j;
            double U(int q) => Hashing.HashUnit(seed, StreamShape, (id * 8) + q);
            double a = span * (U(0) - 0.5);
            double b = span * (U(1) - 0.5);
            double[] x = [u[0] + (a * e1[0]) + (b * e2[0]), u[1] + (a * e1[1]) + (b * e2[1]), u[2] + (a * e1[2]) + (b * e2[2])];
            double nx = LinAlg.Norm3(x);
            bool shield = kind != KindArc;
            double g = Math.Sqrt(-2.0 * Math.Log(1.0 - U(2))) * Math.Cos(2.0 * Math.PI * U(3));
            (double height, double r) = SizeFromVolume(
                Volume(coneVolume, st.ConeVolumeSpread, g), shield ? st.ShieldHeightRatio : st.ConeHeightRatio, shield);
            double summit = SummitRatio * r;
            bool large = U(4) < (shield ? LargeCraterShareShield : LargeCraterShareCone);
            double age = kind == KindHotspot ? fields.GetReal("volcano_age_yr")[cell] : AgeInCell(seed, cell, j, st);
            o.Add(new Volcano(
                [x[0] / nx, x[1] / nx, x[2] / nx], kind, age, height, r, shield ? 0.0 : summit,
                large ? 0.5 * summit : Math.Min(CraterRadiusM, 0.5 * summit), id));
        }
        return o;
    }
}
