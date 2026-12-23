using System;
using Gaia.Core;
using Gaia.Numerics;

namespace Gaia.Planet;

/// <summary>바람이 나르는 물기의 설정 ([moisture]).</summary>
public sealed record MoistureSettings(
    double LandDecayM, double SeaRecoveryM, double MountainDecayM, double DryFloor, double MonsoonShare, double SubtropicPower,
    double SummerRainMPerYr, double SummerPower, double SummerMonsoonShare);

/// <summary>
/// 바람이 바다에서 실어 온 물기 (docs/pipeline.md 4.5). 강수에 곱하는 값과, 여름에 습한 바람이 드는 땅에 더하는 비입니다.
/// </summary>
/// <remarks>
/// 왜 필요한가: 비를 위도로만 정하면 위도 25° 둘레의 땅이 모두 사막이 됩니다. 지구에서는 같은 위도라도 상하이는 비가 많고 사하라는
/// 마릅니다. 바람이 바다 위를 지나며 물기를 채우고, 땅 위를 지나며 비로 잃기 때문입니다.
/// 규칙: 공기의 물기 m (0~1) 은 바다 위에서 길이 L_sea 마다 1 에 가까워지고, 땅 위에서 길이 L_land 마다 바닥값 m₀ 에 가까워집니다.
/// 산을 올라가면 높이 H 마다 더 잃습니다. 그래서 산맥 너머가 마릅니다.
/// 바람은 셋입니다: 적도 쪽 위도에서 부는 동풍, 중위도의 서풍, 여름에 적도 쪽 바다에서 땅으로 부는 계절풍. 위도마다 셋의 몫을 섞습니다.
/// 위도 27° 둘레에서는 하늘에서 내려오는 공기가 비구름을 눌러, 물기가 적은 곳이 특히 마릅니다. 물기에 지수를 주어 나타냅니다.
/// 그런데 누르기만 하면 같은 위도의 동쪽 땅도 마릅니다. 상하이나 플로리다는 여름에 바다에서 습한 바람이 들어 비가 많습니다. 그래서 동풍과
/// 계절풍이 실어 온 물기로 여름비를 따로 더합니다. 물기에 큰 지수를 주므로 바다 가까운 바람받이 땅에만 내립니다.
/// 길이와 강수의 크기는 지구 육지의 위도별 강수와 강수 분포(CHELSA)에 맞춘 값입니다. 그래서 강수 지표는 지구다움의 근거가 아닙니다.
/// 계산은 위도·경도 격자에서 합니다. 바람마다 줄을 따라 한 방향으로 훑으면 되므로 되풀이해 풀지 않습니다.
/// 예: 물기 1 인 바람이 땅 위를 5,000 km 지나면 (바닥값 0.05) 0.05 + 0.95 × e⁻¹ ≈ 0.40 이 남습니다.
/// </remarks>
public static class Moisture
{
    // 동풍에서 서풍으로 바뀌는 위도 [°]. 서풍 띠에서도 동풍의 몫이 이만큼 남습니다 (여름에 대륙 동쪽 바다에서 부는 바람).
    private const double TradeEndDeg = 23.0;
    private const double WesterlyStartDeg = 35.0;
    private const double EastShareMidlat = 0.25;

    // 계절풍이 약해지기 시작하는 위도와 사라지는 위도 [°].
    private const double MonsoonFullDeg = 22.0;
    private const double MonsoonEndDeg = 35.0;

    // 내려오는 공기가 비를 누르는 띠의 가운데와 폭 [°].
    private const double SubsidenceCenterDeg = 27.0;
    private const double SubsidenceWidthDeg = 10.0;

    // 여름비가 내리는 띠의 가운데와 폭 [°]. 지구 육지의 강수에 맞춘 값입니다.
    private const double SummerCenterDeg = 27.5;
    private const double SummerWidthDeg = 12.0;

    // 극 쪽은 공기가 차서 물기를 적게 품습니다: 이 위도부터 줄어듭니다 [°].
    private const double PolarStartDeg = 60.0;
    private const double PolarWidthDeg = 18.0;

    // 저기압과 소용돌이가 물기를 섞는 거리 [°].
    private const double MixingDeg = 3.0;

    private const int MaxRows = 360;
    private const int MinRows = 36;

    /// <summary>설정 [moisture] 를 읽어 검사합니다. 절이 없거나 enabled 가 false 이면 null (강수는 위도로만 정해짐).</summary>
    public static MoistureSettings? Settings(Config cfg)
    {
        if (!cfg.Contains("moisture") || !cfg.B("moisture.enabled"))
        {
            return null;
        }
        var st = new MoistureSettings(
            cfg.F("moisture.land_decay_m"), cfg.F("moisture.sea_recovery_m"), cfg.F("moisture.mountain_decay_m"),
            cfg.F("moisture.dry_floor"), cfg.F("moisture.monsoon_share"), cfg.F("moisture.subtropic_power"),
            cfg.F("moisture.summer_rain_m_per_yr"), cfg.F("moisture.summer_power"), cfg.F("moisture.summer_monsoon_share"));
        if (!(st.LandDecayM > 0.0 && st.SeaRecoveryM > 0.0 && st.MountainDecayM > 0.0 && st.DryFloor > 0.0 && st.DryFloor < 1.0
            && st.MonsoonShare >= 0.0 && st.MonsoonShare <= 1.0 && st.SubtropicPower >= 0.0
            && st.SummerRainMPerYr >= 0.0 && st.SummerPower > 0.0 && st.SummerMonsoonShare >= 0.0 && st.SummerMonsoonShare <= 1.0))
        {
            throw new ArgumentException(
                "moisture 는 land_decay_m > 0, sea_recovery_m > 0, mountain_decay_m > 0, 0 < dry_floor < 1, 0 ≤ monsoon_share ≤ 1, "
                + $"subtropic_power ≥ 0, summer_rain_m_per_yr ≥ 0, summer_power > 0, 0 ≤ summer_monsoon_share ≤ 1 이어야 합니다. 받은 값: land_decay_m {st.LandDecayM}, sea_recovery_m {st.SeaRecoveryM}, "
                + $"mountain_decay_m {st.MountainDecayM}, dry_floor {st.DryFloor}, monsoon_share {st.MonsoonShare}, "
                + $"subtropic_power {st.SubtropicPower}, summer_rain_m_per_yr {st.SummerRainMPerYr}, summer_power {st.SummerPower}, "
                + $"summer_monsoon_share {st.SummerMonsoonShare}");
        }
        return st;
    }

    /// <summary>
    /// Factor: 칸마다 위도가 정하는 강수에 곱하는 값 (0~1). SummerRain: 그 뒤에 더하는 여름비 [m/yr]. ocean: (N,) 바다. zM: (N,) 땅의 높이 [m] (산이 막는 물기를 셈할 때 씀) 또는 null.
    /// 설정이 없거나 평면 그래프이면 null.
    /// </summary>
    public static (double[] Factor, double[] SummerRain)? Compute(CellGraph graph, bool[] ocean, double[]? zM, Config cfg)
    {
        MoistureSettings? st = Settings(cfg);
        if (st is null || graph.Kind != "sphere")
        {
            return null;
        }
        int n = graph.NCells;
        double radius = graph.R!.Value;
        double[] unit = graph.Unit();
        double[] axis = cfg.FArray("planet.axis");
        double an = LinAlg.Norm3(axis);
        double[] up = [axis[0] / an, axis[1] / an, axis[2] / an];
        double[] seed = new double[3];
        seed[Hero.Domain.ArgMinAbs(up)] = 1.0;
        double[] e1 = new double[3];
        LinAlg.Cross3(seed, up, e1);
        double en = LinAlg.Norm3(e1);
        e1 = [e1[0] / en, e1[1] / en, e1[2] / en];
        double[] e2 = new double[3];
        LinAlg.Cross3(up, e1, e2);

        int ny = Math.Clamp((int)Math.Round(Math.PI * radius / graph.Spacing), MinRows, MaxRows);
        ny += ny % 2;
        int nx = 2 * ny;
        double step = 180.0 / ny;
        double[] row = new double[n];
        double[] col = new double[n];
        for (int c = 0; c < n; c++)
        {
            double x = Dot(unit, c, e1);
            double y = Dot(unit, c, e2);
            double z = NpMath.Clip(Dot(unit, c, up), -1.0, 1.0);
            row[c] = ((Degrees(Math.Asin(z)) + 90.0) / step) - 0.5;
            double lon = Degrees(Math.Atan2(y, x));
            col[c] = ((lon < 0.0 ? lon + 360.0 : lon) / step) - 0.5;
        }

        // 칸 값을 격자로: 격자 칸 안의 행성 칸을 넓이로 평균합니다. 비어 있는 격자 칸은 그 자리의 행성 칸 값을 씁니다.
        double[] land = new double[ny * nx];
        double[] height = new double[ny * nx];
        double[] weight = new double[ny * nx];
        for (int c = 0; c < n; c++)
        {
            int j = Math.Clamp((int)Math.Floor(row[c] + 0.5), 0, ny - 1);
            int i = Wrap((int)Math.Floor(col[c] + 0.5), nx);
            int g = (j * nx) + i;
            weight[g] += graph.Area[c];
            land[g] += ocean[c] ? 0.0 : graph.Area[c];
            height[g] += ocean[c] || zM is null ? 0.0 : Math.Max(zM[c], 0.0) * graph.Area[c];
        }
        int nFace = (int)graph.Shape[1];
        for (int j = 0; j < ny; j++)
        {
            double lat = NpMath.Radians(((j + 0.5) * step) - 90.0);
            for (int i = 0; i < nx; i++)
            {
                int g = (j * nx) + i;
                if (weight[g] > 0.0)
                {
                    land[g] /= weight[g];
                    height[g] /= weight[g];
                    continue;
                }
                double lon = NpMath.Radians((i + 0.5) * step);
                double cx = Math.Cos(lat) * Math.Cos(lon);
                double cy = Math.Cos(lat) * Math.Sin(lon);
                double cz = Math.Sin(lat);
                int c = Cubesphere.CellOf(
                    (cx * e1[0]) + (cy * e2[0]) + (cz * up[0]), (cx * e1[1]) + (cy * e2[1]) + (cz * up[1]),
                    (cx * e1[2]) + (cy * e2[2]) + (cz * up[2]), nFace);
                land[g] = ocean[c] ? 0.0 : 1.0;
                height[g] = ocean[c] || zM is null ? 0.0 : Math.Max(zM[c], 0.0);
            }
        }

        double[] east = new double[ny * nx];
        double[] west = new double[ny * nx];
        double[] monsoon = new double[ny * nx];
        double dy = NpMath.Radians(step) * radius;
        for (int j = 0; j < ny; j++)
        {
            double dx = dy * Math.Max(Math.Cos(NpMath.Radians(((j + 0.5) * step) - 90.0)), 0.02);
            March(land, height, east, j * nx, 1, nx, reverse: true, laps: 2, dx, st);
            March(land, height, west, j * nx, 1, nx, reverse: false, laps: 2, dx, st);
        }
        for (int i = 0; i < nx; i++)
        {
            // 계절풍은 적도에서 극 쪽으로 훑습니다.
            March(land, height, monsoon, ((ny / 2) * nx) + i, nx, ny / 2, reverse: false, laps: 1, dy, st);
            March(land, height, monsoon, i, nx, ny / 2, reverse: true, laps: 1, dy, st);
        }
        double[] mixed = new double[ny * nx];
        for (int j = 0; j < ny; j++)
        {
            double a = Math.Abs(((j + 0.5) * step) - 90.0);
            double eastShare = EastShareMidlat + ((1.0 - EastShareMidlat) * (1.0 - SmoothStep(TradeEndDeg, WesterlyStartDeg, a)));
            double q = st.MonsoonShare * (1.0 - SmoothStep(MonsoonFullDeg, MonsoonEndDeg, a));
            for (int i = 0; i < nx; i++)
            {
                int g = (j * nx) + i;
                mixed[g] = ((1.0 - q) * ((eastShare * east[g]) + ((1.0 - eastShare) * west[g]))) + (q * monsoon[g]);
            }
        }
        mixed = Smooth(mixed, ny, nx, MixingDeg / step);
        double[] summer = new double[ny * nx];
        for (int g = 0; g < summer.Length; g++)
        {
            summer[g] = ((1.0 - st.SummerMonsoonShare) * east[g]) + (st.SummerMonsoonShare * monsoon[g]);
        }
        summer = Smooth(summer, ny, nx, MixingDeg / step);

        double[] factor = new double[n];
        double[] summerRain = new double[n];
        Parallelism.For(0, n, c =>
        {
            double fy = NpMath.Clip(row[c], 0.0, ny - 1.0);
            int j = Math.Min((int)fy, ny - 2);
            double v = fy - j;
            int i = (int)Math.Floor(col[c]);
            double u = col[c] - i;
            int i0 = Wrap(i, nx);
            int i1 = Wrap(i + 1, nx);
            double At(double[] grid)
            {
                double lo = ((1.0 - u) * grid[(j * nx) + i0]) + (u * grid[(j * nx) + i1]);
                double hi = ((1.0 - u) * grid[((j + 1) * nx) + i0]) + (u * grid[((j + 1) * nx) + i1]);
                return ((1.0 - v) * lo) + (v * hi);
            }
            double a = Math.Abs(((row[c] + 0.5) * step) - 90.0);
            double s = (a - SubsidenceCenterDeg) / SubsidenceWidthDeg;
            double cold = Math.Max(a - PolarStartDeg, 0.0) / PolarWidthDeg;
            double polar = Math.Exp(-(cold * cold));
            factor[c] = NpMath.Power(At(mixed), 1.0 + (st.SubtropicPower * Math.Exp(-(s * s)))) * polar;
            double t = (a - SummerCenterDeg) / SummerWidthDeg;
            summerRain[c] = st.SummerRainMPerYr * Math.Exp(-(t * t)) * NpMath.Power(At(summer), st.SummerPower) * polar;
        });
        return (factor, summerRain);
    }

    private static double Dot(double[] unit, int c, double[] e) =>
        (unit[c * 3] * e[0]) + (unit[(c * 3) + 1] * e[1]) + (unit[(c * 3) + 2] * e[2]);

    private static double Degrees(double x) => x * (180.0 / Math.PI);

    private static int Wrap(int i, int n) => ((i % n) + n) % n;

    private static double SmoothStep(double a, double b, double x)
    {
        double t = NpMath.Clip((x - a) / (b - a), 0.0, 1.0);
        return t * t * (3.0 - (2.0 * t));
    }

    // 한 줄(start 에서 stride 씩 count 개)을 바람이 부는 쪽으로 훑으며 물기를 적습니다. laps = 2 이면 고리를 두 바퀴 돌아 시작 값의 영향을 지웁니다.
    private static void March(
        double[] land, double[] height, double[] moisture, int start, int stride, int count, bool reverse, int laps, double d, MoistureSettings st)
    {
        double keepLand = Math.Exp(-d / st.LandDecayM);
        double keepSea = Math.Exp(-d / st.SeaRecoveryM);
        double m = 1.0;
        double before = laps > 1 ? height[start + ((reverse ? 0 : count - 1) * stride)] : 0.0;
        for (int k = 0; k < laps * count; k++)
        {
            int p = k % count;
            int g = start + ((reverse ? count - 1 - p : p) * stride);
            double climb = Math.Max(height[g] - before, 0.0);
            double onLand = m > st.DryFloor
                ? st.DryFloor + ((m - st.DryFloor) * keepLand * Math.Exp(-climb / st.MountainDecayM))
                : m + ((st.DryFloor - m) * (1.0 - keepLand));
            double onSea = 1.0 - ((1.0 - m) * keepSea);
            m = (land[g] * onLand) + ((1.0 - land[g]) * onSea);
            moisture[g] = m;
            before = height[g];
        }
    }

    // 가우스 폭 sigma [격자 칸] 로 위도와 경도 방향을 차례로 고르게 폅니다.
    private static double[] Smooth(double[] x, int ny, int nx, double sigma)
    {
        int r = Math.Max((int)Math.Ceiling(3.0 * sigma), 1);
        double[] w = new double[(2 * r) + 1];
        double sum = 0.0;
        for (int k = -r; k <= r; k++)
        {
            w[k + r] = Math.Exp(-0.5 * k * k / (sigma * sigma));
            sum += w[k + r];
        }
        double[] y = new double[x.Length];
        Parallelism.For(0, ny, j =>
        {
            for (int i = 0; i < nx; i++)
            {
                double s = 0.0;
                for (int k = -r; k <= r; k++)
                {
                    s += w[k + r] * x[(Math.Clamp(j + k, 0, ny - 1) * nx) + i];
                }
                y[(j * nx) + i] = s / sum;
            }
        });
        double[] o = new double[x.Length];
        Parallelism.For(0, ny, j =>
        {
            for (int i = 0; i < nx; i++)
            {
                double s = 0.0;
                for (int k = -r; k <= r; k++)
                {
                    s += w[k + r] * y[(j * nx) + Wrap(i + k, nx)];
                }
                o[(j * nx) + i] = s / sum;
            }
        });
        return o;
    }
}
