using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.Hydro;
using Gaia.Numerics;
using Gaia.Planet;

namespace Gaia.Landscape;

/// <summary>빙하가 깎은 골짜기 설정 ([glacial_valleys]).</summary>
public sealed record GlacialSettings(
    double CoolingC, double SummerAmplitudeC, double WidthScale, double DepthScale, double CirqueLengthM, double HollowDepthM, double AgeYr);

/// <summary>빙하가 깎은 결과. 배열은 모두 (N,).</summary>
public sealed class GlacialResult
{
    /// <summary>깎은 뒤의 높이 [m].</summary>
    public required double[] Z { get; init; }

    /// <summary>높이가 바뀐 칸.</summary>
    public required bool[] Carved { get; init; }

    /// <summary>얼음이 덮였던 땅: 0 없음, 1 빙하기에만, 2 지금도 눈이 남는 땅. 골짜기를 따라 내려온 얼음도 1 입니다.</summary>
    public required byte[] Ice { get; init; }

    /// <summary>빙하가 쌓은 둑의 두께 [m] (<see cref="Moraines"/>). 둑이 없으면 빈 배열.</summary>
    public double[] Till { get; init; } = [];

    public required OrderedDictionary<string, object?> Diag { get; init; }
}

/// <summary>
/// 빙하가 깎은 골짜기와 그 머리의 둥근 우묵한 자리(권곡) (docs/pipeline.md 7.10). 히어로 유역에만 둡니다.
/// </summary>
/// <remarks>
/// 왜 필요한가: 산의 호수는 거의 모두 빙하가 판 자리에 있습니다. 강만으로 깎은 산에는 물이 고일 자리가 없습니다.
/// 하는 일은 다섯 가지입니다.
/// 1. 빙하기의 기온에서 칸마다 눈이 남는 높이(설선)를 구하고, 설선 위에 쌓인 얼음을 솔버의 물길을 따라 아래로 모읍니다.
///    설선 아래에서는 녹는 만큼 줄어, 얼음이 없어지는 자리가 빙하의 끝입니다 (Hergarten 2021 의 방법).
/// 2. 얼음이 지난 물길의 바닥을 깎고 골짜기를 U 자로 넓힙니다. 폭과 깊이는 아이다호에서 빙하 골짜기와 강 골짜기를 잰 식의
///    차이로 정합니다 (Amerson 외 2008).
/// 3. 뒤에 높은 비탈이 있는 빙하의 머리에 둥근 우묵한 자리를 팝니다. 크기는 10,362곳의 평균 길이 744 m 를 따릅니다
///    (Barr &amp; Spagnolo 2015). 골짜기까지 통째로 얼음판에 묻힌 유역에는 파지 않습니다.
/// 4. 얼음이 물러난 뒤 강이 실어 온 흙으로 웅덩이를 메웁니다. 다 메우지 못한 웅덩이가 호수가 됩니다.
/// 5. 빙하가 내려놓은 부스러기로 끝과 옆에 둑을 쌓습니다 (<see cref="Moraines"/>). 앞의 네 가지는 땅을 낮추기만 합니다.
/// 얼음이 강을 막아 생기는 호수는 만들지 않습니다.
/// </remarks>
public static class GlacialValleys
{
    // 얼음이 모이는 넓이가 이보다 넓은 자리부터 골짜기 빙하로 봅니다 [m²]. 권곡 하나의 넓이(744 × 749 m)와 비슷합니다.
    private const double TrunkAreaM2 = 5.0e5;

    // 설선에서 이 높이만큼 위로 가면 내린 눈이 모두 얼음으로 남습니다 [m] (Hergarten 2021). 설선 아래에서는 같은 기울기로 녹습니다.
    private const double FullIceM = 500.0;

    // 한 해에 녹는 얼음은 내린 강수의 이 배를 넘지 않습니다 (가정).
    private const double MaxMelt = 4.0;

    // Amerson 외 2008, 넓이 A 는 km²: 빙하 골짜기의 폭 1480·A^0.14 m, 기복은 빙하 305·A^0.20 m, 강 230·A^0.15 m.
    private const double WidthM = 1480.0;
    private const double WidthPower = 0.14;
    private const double IceReliefM = 305.0;
    private const double IceReliefPower = 0.20;
    private const double RiverReliefM = 230.0;
    private const double RiverReliefPower = 0.15;

    // U 자 단면: 물길에서 폭의 절반까지 이 지수로 높아집니다. 2 이면 포물선, 크면 바닥이 더 평평합니다.
    private const double WallPower = 2.4;

    // U 자가 높아지는 정도: 경사가 MaxWallSlope 를 넘지 않는다면 폭의 절반 떨어진 곳에서 거리의 이 배만큼 높습니다.
    private const double WallSlope = 0.9;

    // 얼음이 물러난 뒤의 강이 평평한 바닥에 낸 물길의 깊이 [m]. 물길이 바닥보다 낮아야 강이 칸의 줄을 따라 곧게 흐르지 않습니다.
    private const double ChannelM = 3.0;

    // 흙이 다 메운 바닥이 물길보다 높은 값 [m]. 호수로 세는 깊이(lakes.min_depth_m 2 m)보다 낮아야 바닥의 둘레에 물이 고이지 않습니다.
    private const double BankM = 1.5;

    // 골짜기 벽의 가장 가파른 경사 (약 50°). 이보다 멀리서는 같은 경사로 올라가 원래 비탈과 만납니다.
    private const double MaxWallSlope = 1.2;

    // 우묵한 자리의 모양 (가정): 바닥의 반지름은 길이의 0.26배, 뒷벽의 경사는 1.4 (약 54°)입니다. 가파른 우리 산비탈에서 길이와 높이의 비가
    // 잰 값(2.58)에 가깝도록 골랐습니다.
    private const double CirqueFloor = 0.26;
    private const double HeadwallSlope = 1.4;
    private const double CirqueWaveM = 400.0;

    // 우묵한 자리가 생기는 높이: 설선에서 이만큼 아래부터 이만큼 위까지 [m] (가정). 얼음이 해마다 쌓이고 녹는 높이 가까이에서 파입니다.
    private const double CirqueBelowM = 100.0;
    private const double CirqueAboveM = 500.0;

    // 골짜기 머리의 뒤로 권곡 하나의 길이 안에서 땅이 이만큼은 높아야 팝니다 [m]. 지구 권곡의 높이는 흔히 150 ~ 600 m 입니다 (Barr & Spagnolo 2015).
    private const double CirqueMinRiseM = 150.0;

    // 길이의 흩어짐 (로그 표준편차). 잰 평균 744 m 와 가운데값 625 m 의 비에서 나옵니다: sqrt(2 ln(744 ÷ 625)) ≈ 0.59.
    private const double CirqueSpread = 0.59;

    // 바닥을 울퉁불퉁하게 하는 노이즈의 간격 [m] (가정). 호숫가가 매끈한 원이 되지 않습니다.
    private const double CirqueBedWaveM = 260.0;

    // 파인 넓이가 바닥 넓이의 이 배는 되어야 권곡으로 칩니다 (가정).
    private const double MinCutFloors = 2.5;

    private const double HollowWaveM = 2_500.0;
    private const double OutletTaperM = 2_000.0;

    // 벽을 계산하는 거리: 골짜기 폭의 절반, 우묵한 자리 바닥 반지름의 배수. 그 밖에서는 벽이 늘 원래의 산보다 높습니다.
    private const double TroughReach = 1.6;
    private const double CirqueReach = 6.0;

    // 웅덩이를 빼고 본 골짜기 바닥의 가장 완만한 경사.
    private const double MinBedSlope = 1.0e-3;

    private const long StreamHollow = 9401;
    private const long StreamCirque = 9402;

    /// <summary>설정 [glacial_valleys] 를 읽어 검사합니다. 절이 없거나 enabled 가 false 이면 null.</summary>
    public static GlacialSettings? Settings(Config cfg)
    {
        if (!cfg.Contains("glacial_valleys") || !cfg.B("glacial_valleys.enabled"))
        {
            return null;
        }
        var st = new GlacialSettings(
            cfg.F("lakes.lgm_cooling_c"), cfg.F("lakes.summer_amplitude_c"), cfg.F("glacial_valleys.width_scale"),
            cfg.F("glacial_valleys.depth_scale"), cfg.F("glacial_valleys.cirque_length_m"), cfg.F("glacial_valleys.hollow_depth_m"),
            cfg.F("lakes.hollow_age_yr"));
        if (!(st.WidthScale > 0.0 && st.DepthScale >= 0.0 && st.CirqueLengthM >= 0.0 && st.HollowDepthM >= 0.0 && st.AgeYr >= 0.0))
        {
            throw new ArgumentException(
                "glacial_valleys 는 width_scale > 0, depth_scale ≥ 0, cirque_length_m ≥ 0, hollow_depth_m ≥ 0 이어야 합니다. 받은 값: "
                + $"width_scale {st.WidthScale}, depth_scale {st.DepthScale}, cirque_length_m {st.CirqueLengthM}, hollow_depth_m {st.HollowDepthM}");
        }
        return st;
    }

    /// <summary>
    /// 빙하기에 눈이 남는 가장 낮은 높이(설선) [m]. seaLevelC: 지금 바다 높이의 연평균 기온 [°C]. precip: 강수 [m/yr].
    /// 여름 기온 T 에서 얼음이 남는 데 필요한 강수의 식(<see cref="Glaciation.RequiredPrecip"/>)을 거꾸로 풉니다.
    /// 예: 바다 높이의 기온 26 °C, 적도, 강수 1.0 m/yr, 빙하기에 6 °C 추웠고 1 km 에 6.5 °C 씩 식으면 약 2,900 m 입니다.
    /// </summary>
    public static double SnowlineM(double seaLevelC, double precip, double latRad, double coolingC, double summerAmplitudeC, double lapse)
    {
        double lo = Glaciation.AlwaysIceSummerC;
        double hi = 40.0;
        for (int k = 0; k < 50; k++)
        {
            double mid = 0.5 * (lo + hi);
            if (Glaciation.RequiredPrecip(mid) <= precip)
            {
                lo = mid;
            }
            else
            {
                hi = mid;
            }
        }
        return (Glaciation.SummerTemperature(seaLevelC - coolingC, latRad, summerAmplitudeC) - lo) / lapse;
    }

    /// <summary>얼음이 모이는 넓이 areaM2 [m²] 인 골짜기 빙하의 폭 [m]. 예: 10 km² 이면 약 2,040 m 입니다 (width_scale 1).</summary>
    public static double TroughWidth(double areaM2, GlacialSettings st) =>
        st.WidthScale * WidthM * NpMath.Power(areaM2 / 1.0e6, WidthPower);

    /// <summary>강만 있을 때보다 골짜기가 더 깊어진 양 [m]. 예: 10 km² 이면 약 160 m 입니다 (depth_scale 1).</summary>
    public static double ExtraDepth(double areaM2, GlacialSettings st)
    {
        double a = areaM2 / 1.0e6;
        double d = (IceReliefM * NpMath.Power(a, IceReliefPower)) - (RiverReliefM * NpMath.Power(a, RiverReliefPower));
        // 식은 5 km² 가 넘어야 둘이 갈라집니다. 작은 골짜기에서는 넓이에 비례해 줄입니다.
        return st.DepthScale * Math.Max(d, 0.0) * Math.Min(a / 5.0, 1.0);
    }

    /// <summary>
    /// 빙하가 깎은 골짜기를 넣습니다. z: 지금까지의 높이 [m]. result: 솔버 결과(물길 순서와 흙의 양). seaLevelC: (N,) 바다 높이의 기온 [°C].
    /// 설정이 없거나, 구면 그래프이거나, 얼음이 있던 땅이 없으면 받은 높이를 그대로 돌려줍니다.
    /// </summary>
    public static GlacialResult Apply(
        CellGraph graph, double[] z, SolverResult result, bool[] isOutlet, double[] precip, double[] seaLevelC, double latRad, Config cfg)
    {
        int n = graph.NCells;
        byte[] ice = new byte[n];
        bool[] carved = new bool[n];
        var diag = new OrderedDictionary<string, object?>
        {
            ["applied"] = false,
            ["n_ice_cells"] = 0L,
            ["n_cirques"] = 0L,
            ["n_carved_cells"] = 0L,
            ["removed_m3"] = 0.0,
            ["snowline_m"] = null,
            ["n_glacier_ends"] = 0L,
            ["moraine_m3"] = 0.0,
        };
        GlacialSettings? st = Settings(cfg);
        if (st is null || graph.Kind != "flat")
        {
            return new GlacialResult { Z = z, Carved = carved, Ice = ice, Diag = diag };
        }
        diag["applied"] = true;
        double lapse = cfg.F("climate.lapse_rate_c_per_m");
        long[] rcv = result.Receiver;
        long[] order = result.Order;
        double[] snowline = new double[n];
        double[] flux = new double[n];
        double[] share = new double[n];
        Parallelism.For(0, n, c =>
        {
            snowline[c] = SnowlineM(seaLevelC[c], precip[c], latRad, st.CoolingC, st.SummerAmplitudeC, lapse);
            share[c] = NpMath.Clip((z[c] - snowline[c]) / FullIceM, -MaxMelt, 1.0);
            ice[c] = share[c] > 0.0
                ? (Glaciation.HoldsIce(seaLevelC[c] - (lapse * z[c]), precip[c], latRad, st.SummerAmplitudeC) ? Glaciation.Now : Glaciation.IceAge)
                : Glaciation.None;
        });
        diag["snowline_m"] = NpReduce.Sum(snowline) / n;
        // 얼음의 양을 '눈이 모두 남는 땅의 넓이' [m²] 로 셉니다. 상류부터 더하고, 녹아서 0 아래로 내려가면 빙하가 끝난 것입니다.
        for (int k = n - 1; k >= 0; k--)
        {
            int c = (int)order[k];
            flux[c] = Math.Max(flux[c] + (share[c] * graph.Area[c]), 0.0);
            if (rcv[c] != c)
            {
                flux[rcv[c]] += flux[c];
            }
        }
        bool[] trunk = new bool[n];
        long nIce = 0;
        for (int c = 0; c < n; c++)
        {
            trunk[c] = flux[c] >= TrunkAreaM2 && !isOutlet[c];
            if (ice[c] == Glaciation.None && flux[c] > 0.0)
            {
                ice[c] = Glaciation.IceAge;
            }
            nIce += ice[c] != Glaciation.None ? 1 : 0;
        }
        if (!trunk.Any(b => b))
        {
            diag["n_ice_cells"] = nIce;
            return new GlacialResult { Z = z, Carved = carved, Ice = ice, Diag = diag };
        }
        double[] zNew = (double[])z.Clone();
        double[] bed = Bed(graph, z, rcv, order, flux, trunk, isOutlet, st, cfg);
        int[] foot = CarveTroughs(graph, z, zNew, bed, rcv, order, flux, trunk, isOutlet, st);
        long nCirques = CarveCirques(graph, z, zNew, rcv, order, trunk, foot, isOutlet, snowline, latRad, st, cfg);
        FillWithSediment(graph, z, zNew, trunk, isOutlet, result, st);
        double removed = 0.0;
        for (int c = 0; c < n; c++)
        {
            if (zNew[c] >= z[c])
            {
                zNew[c] = z[c];
                continue;
            }
            carved[c] = true;
            // 골짜기를 채운 얼음이 깎은 비탈도 얼음이 있던 땅입니다.
            if (ice[c] == Glaciation.None)
            {
                ice[c] = Glaciation.IceAge;
                nIce++;
            }
            removed += (z[c] - zNew[c]) * graph.Area[c];
        }
        double[] till = [];
        if (MoraineSettings.FromConfig(cfg) is MoraineSettings ms)
        {
            till = Moraines.Build(
                graph, zNew, rcv, order, flux, trunk, snowline, result.DrainageArea, isOutlet, st, ms, cfg.I("planet.seed"), out int nEnds);
            double built = 0.0;
            for (int c = 0; c < n; c++)
            {
                if (till[c] > 0.0)
                {
                    zNew[c] += till[c];
                    carved[c] = true;
                    built += till[c] * graph.Area[c];
                }
            }
            diag["n_glacier_ends"] = (long)nEnds;
            diag["moraine_m3"] = built;
        }
        diag["n_ice_cells"] = nIce;
        diag["n_cirques"] = nCirques;
        diag["n_carved_cells"] = carved.LongCount(b => b);
        diag["removed_m3"] = removed;
        return new GlacialResult { Z = zNew, Carved = carved, Ice = ice, Till = till, Diag = diag };
    }

    // 빙하 아래 물길 바닥의 높이 [m]. 얼음의 양에 맞춰 깎고, 노이즈가 큰 자리는 HollowDepthM 까지 더 깎아 웅덩이를 만듭니다.
    private static double[] Bed(
        CellGraph graph, double[] z, long[] rcv, long[] order, double[] flux, bool[] trunk, bool[] isOutlet, GlacialSettings st, Config cfg)
    {
        int n = graph.NCells;
        double[] bed = new double[n];
        double[] floor = new double[n];
        double[] toOutlet = new double[n];
        long seed = (long)(Hashing.Hash3(cfg.I("planet.seed"), StreamHollow, 0) >> 1);
        double[] p = new double[3];
        foreach (long k in order)
        {
            int c = (int)k;
            bed[c] = z[c];
            floor[c] = z[c];
            int r = (int)rcv[c];
            double step = r == c ? 0.0 : Distance(graph, c, r);
            toOutlet[c] = r == c ? 0.0 : toOutlet[r] + step;
            if (!trunk[c])
            {
                continue;
            }
            p[0] = graph.Pos[c * 3];
            p[1] = graph.Pos[(c * 3) + 1];
            double noise = NpMath.Clip(2.0 * Noise.Fbm3(p, seed, 1, frequency: 1.0 / HollowWaveM)[0], 0.0, 1.0);
            // 더 깎은 바닥도 아래쪽 바닥보다는 높게 둡니다. 그러지 않으면 유역의 출구가 고정되어 있어 골짜기 전체가 호수 하나가 됩니다.
            floor[c] = Math.Min(z[c], Math.Max(z[c] - ExtraDepth(flux[c], st), floor[r] + (MinBedSlope * step)));
            double taper = Math.Min(toOutlet[c] / OutletTaperM, 1.0);
            bed[c] = floor[c] - Math.Min(taper * st.HollowDepthM * noise, 0.5 * Math.Max(floor[c], 0.0));
        }
        return bed;
    }

    // 골짜기를 U 자로 깎습니다. 빙하 물길 칸마다 그 칸에서 옆으로 올라가는 U 자 면을 놓고, 땅은 그 면들 가운데 가장 낮은 면을 따릅니다.
    // 면을 칸의 배수 구역으로 자르지 않으므로 능선이나 구역의 경계에서 땅이 끊기지 않습니다.
    // 반환: 칸마다 처음 닿는 빙하 물길 칸 (없으면 −1).
    private static int[] CarveTroughs(
        CellGraph graph, double[] z, double[] zNew, double[] bed, long[] rcv, long[] order, double[] flux, bool[] trunk, bool[] isOutlet,
        GlacialSettings st)
    {
        int n = graph.NCells;
        int nx = (int)graph.Shape[1];
        int ny = (int)graph.Shape[0];
        int[] foot = new int[n];
        foreach (long k in order)
        {
            int c = (int)k;
            int r = (int)rcv[c];
            foot[c] = trunk[c] ? c : (r == c ? -1 : foot[r]);
        }
        var rows = new List<int>[ny];
        double[] half = new double[n];
        double widest = 0.0;
        for (int j = 0; j < ny; j++)
        {
            rows[j] = [];
            for (int c = j * nx; c < (j + 1) * nx; c++)
            {
                if (trunk[c])
                {
                    rows[j].Add(c);
                    half[c] = 0.5 * TroughWidth(flux[c], st);
                    widest = Math.Max(widest, half[c]);
                }
            }
        }
        int span = (int)Math.Ceiling(TroughReach * widest / graph.Spacing) + 1;
        Parallelism.For(0, ny, j =>
        {
            for (int c = j * nx; c < (j + 1) * nx; c++)
            {
                zNew[c] = trunk[c] ? Math.Min(z[c], bed[c]) : z[c];
            }
            for (int oj = Math.Max(j - span, 0); oj <= Math.Min(j + span, ny - 1); oj++)
            {
                foreach (int o in rows[oj])
                {
                    double limit = TroughReach * half[o];
                    int reach = (int)Math.Ceiling(limit / graph.Spacing) + 1;
                    int oi = o % nx;
                    double low = Math.Max(bed[o], 0.0) + ChannelM;
                    double lowest = low - ChannelM;
                    for (int i = Math.Max(oi - reach, 0); i <= Math.Min(oi + reach, nx - 1); i++)
                    {
                        int c = (j * nx) + i;
                        if (c == o || isOutlet[c] || lowest >= zNew[c])
                        {
                            continue;
                        }
                        double d = Distance(graph, c, o);
                        if (d < limit)
                        {
                            // 물길 칸은 둘레의 면보다 물길의 깊이만큼 낮게 둡니다. 그러지 않으면 옆 물길의 면이 강바닥까지 깎아 물길이 지워집니다.
                            zNew[c] = Math.Min(zNew[c], low + TroughWall(d, half[o]) - (trunk[c] ? ChannelM : 0.0));
                        }
                    }
                }
            }
        });
        return foot;
    }

    /// <summary>
    /// 물길에서 d [m] 떨어진 골짜기 벽이 바닥보다 높은 값 [m]. half: 골짜기 폭의 절반 [m]. 바닥은 평평하고 옆으로 갈수록 가팔라지다가,
    /// 경사가 <see cref="MaxWallSlope"/> 에 이르면 그 경사로 곧게 올라갑니다. 예: half 1,000 m 에서 d 100 m 이면 3.6 m, 1,000 m 이면 약 730 m 입니다.
    /// </summary>
    public static double TroughWall(double d, double half)
    {
        double turn = half * NpMath.Power(MaxWallSlope / (WallSlope * WallPower), 1.0 / (WallPower - 1.0));
        double u = Math.Min(d, turn);
        return (WallSlope * half * NpMath.Power(u / half, WallPower)) + (MaxWallSlope * Math.Max(d - turn, 0.0));
    }

    /// <summary>벽이 바닥보다 rise [m] 높아지는 자리까지의 거리 [m]. <see cref="TroughWall"/> 을 거꾸로 푼 값입니다.</summary>
    public static double TroughReachAt(double rise, double half)
    {
        double turn = half * NpMath.Power(MaxWallSlope / (WallSlope * WallPower), 1.0 / (WallPower - 1.0));
        double atTurn = WallSlope * half * NpMath.Power(turn / half, WallPower);
        return rise <= atTurn
            ? half * NpMath.Power(Math.Max(rise, 0.0) / (WallSlope * half), 1.0 / WallPower)
            : turn + ((rise - atTurn) / MaxWallSlope);
    }

    /// <summary>
    /// 우묵한 자리의 가운데에서 r [m] 떨어진 곳의 높이 [m]. 물이 넘치는 턱의 높이를 0 으로 봅니다. 바닥(반지름 floor)은 가운데로 갈수록 hollow [m] 까지
    /// 낮아지고, 바깥의 벽은 천천히 서서 <see cref="HeadwallSlope"/> 의 경사로 산과 만납니다.
    /// </summary>
    public static double CirqueSurface(double r, double floor, double hollow)
    {
        if (r < floor)
        {
            double u = r / floor;
            return -hollow * (1.0 - (u * u));
        }
        double t = r - floor;
        double bend = 0.5 * floor;
        return t < bend ? HeadwallSlope * t * t / (2.0 * bend) : HeadwallSlope * (t - (0.5 * bend));
    }

    /// <summary>
    /// 우묵한 자리의 길이 [m]. 평균이 meanM 인 로그정규분포입니다: 짧은 것이 많고 아주 긴 것이 드물게 있습니다.
    /// u1, u2 는 0 ~ 1 의 해시 값이고, 길이는 평균의 0.55 ~ 2배(약 410 ~ 1,490 m)로 자릅니다. 예: u1 = 1 이면 가운데값 744 × exp(−0.174) ≈ 625 m 입니다.
    /// </summary>
    public static double CirqueLength(double meanM, double u1, double u2)
    {
        double normal = Math.Sqrt(-2.0 * Math.Log(Math.Max(u1, 1.0e-12))) * Math.Cos(2.0 * Math.PI * u2);
        return meanM * NpMath.Clip(Math.Exp((CirqueSpread * normal) - (0.5 * CirqueSpread * CirqueSpread)), 0.55, 2.0);
    }

    /// <summary>
    /// 골짜기 머리를 권곡으로 팔 확률. poleward: 비탈이 보는 방향과 극 방향 사이 각의 코사인. 극 쪽이면 1, 반대쪽이면 0 입니다.
    /// 이러면 권곡의 약 82%가 극 쪽 절반을 봅니다. 지구의 산지에서 잰 쏠림(벡터 세기 45 ~ 65%)으로 셈하면 79 ~ 87% 입니다.
    /// </summary>
    public static double PolewardChance(double poleward) => 0.5 + (0.5 * poleward);

    // 빙하의 머리(위로 이어지는 골짜기 빙하가 없는 자리)마다 둥근 우묵한 자리를 팝니다. 반환: 판 수.
    // 머리 칸은 물이 넘쳐 나가는 턱이 되고, 우묵한 자리의 가운데는 거기서 비탈 위쪽에 놓입니다.
    private static long CarveCirques(
        CellGraph graph, double[] z, double[] zNew, long[] rcv, long[] order, bool[] trunk, int[] foot, bool[] isOutlet,
        double[] snowline, double latRad, GlacialSettings st, Config cfg)
    {
        if (!(st.CirqueLengthM > 0.0))
        {
            return 0;
        }
        int n = graph.NCells;
        int nx = (int)graph.Shape[1];
        int ny = (int)graph.Shape[0];
        bool[] fed = new bool[n];
        // 물길을 따라 내려가 유역을 나가는 자리도 설선 위인지. 그런 유역은 골짜기까지 통째로 얼음판에 묻혀, 산꼭대기 밑의 작은 빙하가 없습니다.
        bool[] buried = new bool[n];
        foreach (long k in order)
        {
            int c = (int)k;
            buried[c] = rcv[c] == c ? z[c] > snowline[c] : buried[rcv[c]];
            if (trunk[c] && rcv[c] != c)
            {
                fed[rcv[c]] = true;
            }
        }
        long seed = cfg.I("planet.seed");
        long shape = (long)(Hashing.Hash3(seed, StreamCirque, 1) >> 1);
        double[] p = new double[3];
        long count = 0;
        var cut = new List<(int Cell, double Z)>();
        foreach (long k in order)
        {
            int o = (int)k;
            // 머리가 설선보다 많이 낮으면 위에서 내려온 얼음이 지나간 자리일 뿐이라 우묵한 자리를 만들지 않습니다.
            // 설선보다 많이 높은 땅은 골짜기 빙하가 아니라 얼음판 밑에 통째로 덮여, 머리마다 파이지 않습니다.
            if (!trunk[o] || fed[o] || buried[o] || z[o] < snowline[o] - CirqueBelowM || z[o] > snowline[o] + CirqueAboveM)
            {
                continue;
            }
            double length = CirqueLength(st.CirqueLengthM, Hashing.HashUnit(seed, StreamCirque, o), Hashing.HashUnit(seed, StreamCirque + 3, o));
            double v = Hashing.HashUnit(seed, StreamCirque + 1, o);
            double stretch = 0.8 + (0.5 * Hashing.HashUnit(seed, StreamCirque + 2, o));
            double floor = CirqueFloor * length;
            // 바닥의 가운데는 물이 넘치는 턱보다 0 ~ HollowDepthM 낮습니다. 절반은 웅덩이 없이 비탈진 바닥입니다 (가정).
            double hollow = st.HollowDepthM * Math.Max((2.0 * v) - 1.0, 0.0);
            double lip = zNew[o];
            int oj = o / nx;
            int oi = o % nx;
            // 비탈 위쪽의 방향: 이 머리로 물을 보내는 가까운 칸들의 평균 자리를 봅니다.
            double ux = 0.0;
            double uy = 0.0;
            double crest = z[o];
            int near = (int)Math.Ceiling(length / graph.Spacing);
            for (int j = Math.Max(oj - near, 0); j <= Math.Min(oj + near, ny - 1); j++)
            {
                for (int i = Math.Max(oi - near, 0); i <= Math.Min(oi + near, nx - 1); i++)
                {
                    int c = (j * nx) + i;
                    if (foot[c] == o && c != o)
                    {
                        crest = Math.Max(crest, z[c]);
                        ux += graph.Pos[c * 3] - graph.Pos[o * 3];
                        uy += graph.Pos[(c * 3) + 1] - graph.Pos[(o * 3) + 1];
                    }
                }
            }
            double norm = Math.Sqrt((ux * ux) + (uy * uy));
            if (!(norm > 0.0) || crest - z[o] < CirqueMinRiseM)
            {
                continue;
            }
            ux /= norm;
            uy /= norm;
            // 비탈이 극 쪽을 볼수록 그늘져 눈이 오래 남습니다. 비탈이 보는 쪽은 위쪽 방향의 반대입니다. 북반구의 극은 +y 입니다.
            if (Hashing.HashUnit(seed, StreamCirque + 4, o) >= PolewardChance(latRad >= 0.0 ? -uy : uy))
            {
                continue;
            }
            double cx = graph.Pos[o * 3] + (floor * stretch * ux);
            double cy = graph.Pos[(o * 3) + 1] + (floor * stretch * uy);
            double limit = CirqueReach * floor;
            int reach = (int)Math.Ceiling(((CirqueReach * stretch) + stretch + 1.0) * floor / graph.Spacing);
            cut.Clear();
            for (int j = Math.Max(oj - reach, 0); j <= Math.Min(oj + reach, ny - 1); j++)
            {
                for (int i = Math.Max(oi - reach, 0); i <= Math.Min(oi + reach, nx - 1); i++)
                {
                    int c = (j * nx) + i;
                    if (isOutlet[c] || lip - (2.0 * hollow) >= zNew[c])
                    {
                        continue;
                    }
                    p[0] = graph.Pos[c * 3];
                    p[1] = graph.Pos[(c * 3) + 1];
                    double along = (((p[0] - cx) * ux) + ((p[1] - cy) * uy)) / stretch;
                    double across = ((p[1] - cy) * ux) - ((p[0] - cx) * uy);
                    double r = Math.Sqrt((along * along) + (across * across));
                    if (r >= limit)
                    {
                        continue;
                    }
                    // 둘레가 매끈한 원이 되지 않게 거리를 노이즈로 늘이고 줄입니다. 멀리서도 같은 양만 바꿔 뒷벽이 울퉁불퉁해지지 않습니다.
                    r = Math.Max(r + (0.35 * Math.Min(r, floor) * NpMath.Clip(Noise.Fbm3(p, shape, 1, frequency: 1.0 / CirqueWaveM)[0], -0.6, 0.6)), 0.0);
                    double rise = CirqueSurface(r, floor, hollow);
                    if (r < floor)
                    {
                        // 바닥의 깊이를 자리마다 −0.4 ~ 2.0 배로 바꿉니다 (가정). 0 아래인 자리는 물 위로 나와 곶이나 작은 섬이 됩니다.
                        rise *= 0.8 - (1.2 * NpMath.Clip(2.0 * Noise.Fbm3(p, shape + 1, 1, frequency: 1.0 / CirqueBedWaveM)[0], -1.0, 1.0));
                    }
                    double h = Math.Max(lip + rise, 0.0);
                    if (h < zNew[c])
                    {
                        cut.Add((c, h));
                    }
                }
            }
            // 이미 가파른 골짜기 벽에서는 바닥만 조금 파여 벽에 난 구멍처럼 보입니다. 바닥 넓이의 MinCutFloors 배보다 좁게 파이면 만들지 않습니다.
            if (cut.Count * graph.Spacing * graph.Spacing < MinCutFloors * Math.PI * floor * floor * stretch)
            {
                continue;
            }
            foreach ((int c, double h) in cut)
            {
                zNew[c] = h;
            }
            count++;
        }
        return count;
    }

    // 얼음이 물러난 뒤 강이 실어 온 흙으로 웅덩이를 아래부터 채웁니다. 채운 뒤에도 깎기 전의 땅보다 높아지지 않습니다.
    private static void FillWithSediment(
        CellGraph graph, double[] z, double[] zNew, bool[] trunk, bool[] isOutlet, SolverResult result, GlacialSettings st)
    {
        int n = graph.NCells;
        double[] level = Depressions.FillDepressions(zNew, graph.Nbr, isOutlet);
        bool[] seen = new bool[n];
        var stack = new Stack<int>();
        var pond = new List<int>();
        for (int s = 0; s < n; s++)
        {
            if (seen[s] || !(level[s] > zNew[s]))
            {
                continue;
            }
            pond.Clear();
            seen[s] = true;
            stack.Push(s);
            double sediment = 0.0;
            while (stack.Count > 0)
            {
                int c = stack.Pop();
                pond.Add(c);
                sediment = Math.Max(sediment, result.SedimentFlux[c]);
                for (int k = c * CellGraph.NSlots; k < (c + 1) * CellGraph.NSlots; k++)
                {
                    int m = graph.Nbr[k];
                    if (m >= 0 && !seen[m] && level[m] > zNew[m])
                    {
                        seen[m] = true;
                        stack.Push(m);
                    }
                }
            }
            // 낮은 칸부터 차례로 채워 흙의 부피가 다하는 높이를 찾습니다.
            pond.Sort((a, b) => zNew[a] != zNew[b] ? zNew[a].CompareTo(zNew[b]) : a.CompareTo(b));
            double left = sediment * st.AgeYr;
            double areaSum = 0.0;
            double top = zNew[pond[0]];
            for (int k = 0; k < pond.Count; k++)
            {
                double need = areaSum * (zNew[pond[k]] - top);
                if (need >= left && areaSum > 0.0)
                {
                    break;
                }
                left -= need;
                top = zNew[pond[k]];
                areaSum += graph.Area[pond[k]];
            }
            top += left / areaSum;
            // 다 메워진 웅덩이에서는 물길만 넘칠 높이에 두고 둘레의 바닥은 조금 높입니다. 얕던 가장자리는 얕은 만큼만 높여
            // 둘레에 고리 모양의 물이 남지 않게 합니다.
            bool full = top >= level[pond[^1]];
            foreach (int c in pond)
            {
                double raise = full && !trunk[c] ? Math.Min(BankM, level[c] - zNew[c]) : 0.0;
                zNew[c] = Math.Max(zNew[c], Math.Min(Math.Min(top, level[c]) + raise, z[c]));
            }
        }
    }

    private static double Distance(CellGraph graph, int a, int b)
    {
        double dx = graph.Pos[a * 3] - graph.Pos[b * 3];
        double dy = graph.Pos[(a * 3) + 1] - graph.Pos[(b * 3) + 1];
        return Math.Sqrt((dx * dx) + (dy * dy));
    }
}
