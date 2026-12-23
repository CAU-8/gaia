using System;
using Gaia.Core;
using Gaia.Geology;
using Gaia.Numerics;

namespace Gaia.Planet;

/// <summary>
/// 해안의 모양 (docs/pipeline.md 4.8). 파도가 깎은 절벽, 물에 잠긴 골짜기, 빙하가 판 좁고 깊은 만(피오르), 강이 흙을 쌓은 삼각주를
/// 해안 칸마다 하나씩 정합니다. 행성 지도의 한 칸이 약 20 km 라 땅의 높이는 바꾸지 않고, 칸 안에 어떤 해안이 있는지를 적습니다.
/// </summary>
/// <remarks>
/// 위에서부터 먼저 맞는 것을 씁니다.
/// 1. 삼각주: 폭 50 m 넘는 강이 바다로 나가고, 삼각주가 생길 확률이 절반을 넘는 칸. 확률은 강 5,399개에서 얻은 식입니다 (Caldwell 외 2019).
///    ln(π ÷ (1 − π)) = 1.45 + 0.000589·Qw + 2.56·Qs − 0.974·Hw − 0.187·Ht. Qw 물의 양 [m³/s], Qs 흙의 양 [m³/s], Hw 파도 높이 [m],
///    Ht 밀물과 썰물의 높이 차 [m]. 예: 물 1,000 m³/s, 흙 0.1 m³/s, 파도 1 m, 조차 1.5 m 이면 ln 값이 1.04 라 확률이 74% 입니다.
/// 2. 피오르: 빙하기에 얼음이 바다까지 내려온 산지. 높이 1,000 m 에서도 눈이 남았던 곳만 셉니다.
/// 3. 잠긴 골짜기(리아스): 폭 50 m 넘는 강이 기복이 큰 산지에서 바다로 나가는 자리. 빙하기에 바다가 약 120 m 낮을 때 강이 판 골짜기에 바닷물이 들어온 곳입니다.
/// 4. 절벽: 6,000년 동안 파도가 물러나게 한 거리 × 해안 비탈의 경사가 5 m 를 넘는 곳.
/// 5. 나머지는 낮은 해안(모래 해변과 갯벌)입니다.
/// 한계: 밀물과 썰물은 계산하지 않고 설정의 값 하나를 씁니다. 바람은 위도로만 정합니다. 해안 비탈의 경사는 칸 안의 기복에서 어림합니다.
/// </remarks>
public static class CoastForms
{
    public const byte None = 0;
    public const byte Low = 1;
    public const byte Cliff = 2;
    public const byte DrownedValley = 3;
    public const byte Fjord = 4;
    public const byte Delta = 5;

    private const double G = 9.81;

    // 흙 알갱이의 밀도 [kg/m³] (Caldwell 외 2019 가 쓴 값).
    private const double RhoSediment = 2650.0;

    /// <summary>바다 높이가 지금과 같아진 뒤 파도가 깎은 시간 [yr].</summary>
    public const double StillStandYr = 6000.0;

    /// <summary>파도가 물러나게 한 거리의 위 한계 [m]. 절벽 앞이 얕아지면 파도가 힘을 잃습니다 (가정).</summary>
    public const double RetreatMaxM = 500.0;

    /// <summary>이보다 높아야 절벽으로 봅니다 [m] (가정).</summary>
    public const double CliffMinM = 5.0;

    // 물러나는 속도의 가운데값 [m/yr]: 단단한 암석, 중간, 무른 암석 (Prémaillon 외 2018).
    private const double RetreatHard = 0.029;
    private const double RetreatMedium = 0.10;
    private const double RetreatWeak = 0.23;

    // 표의 속도가 나온 파도 높이로 보는 값 [m] (가정). 파도가 낮은 만에서는 이 값에 견주어 줄입니다.
    private const double RetreatWaveM = 1.5;

    // 칸 안의 기복을 비탈의 길이로 나눠 경사를 어림합니다. 산비탈이 버티는 경사를 넘지 않습니다 (가정).
    private const double HillLengthM = 2500.0;
    private const double SlopeMax = 0.6;

    // 골짜기 빙하의 끝은 눈이 남는 높이보다 이만큼 아래까지 내려옵니다 [m]. 눈이 이보다 높은 데서만 남으면 얼음이 바다에 닿지 못합니다 (가정).
    private const double IceReachM = 1000.0;

    private const double FjordReliefM = 600.0;
    private const double DrownedReliefM = 250.0;

    /// <summary>삼각주를 따지는 강의 폭 [m] (Caldwell 외 2019 가 센 강).</summary>
    public const double DeltaRiverWidthM = 50.0;

    // 바람이 센 날 3분의 1의 평균 ÷ 전체 평균. 바람의 빠르기가 레일리 분포를 따른다고 볼 때의 값입니다. 삼각주 식의 파도 높이가 한 해의
    // 가장 큰 파도 3분의 1의 평균이라, 바람도 같은 몫의 평균을 씁니다.
    private const double StrongThird = 1.6;

    /// <summary>위도에 따른 바다 바람의 평균 빠르기 [m/s]. 위도 50° 둘레가 가장 세고 적도가 가장 약합니다 (가정).</summary>
    public static double WindSpeed(double latDeg)
    {
        double a = Math.Abs(latDeg);
        double west = (a - 50.0) / 12.0;
        double trade = (a - 15.0) / 8.0;
        return 6.0 + (4.5 * Math.Exp(-west * west)) + (1.5 * Math.Exp(-trade * trade));
    }

    /// <summary>
    /// 바람 wind [m/s] 가 거리 fetchM [m] 위를 불 때의 파도 높이 [m]: 0.0016·sqrt(g·F ÷ U²)·U² ÷ g, 0.243·U² ÷ g 를 넘지 않습니다.
    /// 예: 10 m/s 로 100 km 를 불면 약 1.6 m 입니다.
    /// </summary>
    public static double WaveHeight(double wind, double fetchM)
    {
        double u2 = wind * wind / G;
        return Math.Min(0.0016 * Math.Sqrt(G * Math.Max(fetchM, 0.0) / (wind * wind)), 0.243) * u2;
    }

    /// <summary>삼각주가 생길 확률 (0~1).</summary>
    public static double DeltaProbability(double waterM3PerS, double sedimentM3PerS, double waveM, double tideM)
    {
        double x = 1.45 + (0.000589 * waterM3PerS) + (2.56 * sedimentM3PerS) - (0.974 * waveM) - (0.187 * tideM);
        return 1.0 / (1.0 + Math.Exp(-x));
    }

    /// <summary>
    /// 삼각주에서 강이 갈라진 물길의 수. 강이 나르는 흙이 파도가 옮겨 갈 수 있는 흙의 몇 배인지(R)를 내린 값으로 봅니다 (Nienhuis 외 2020 의 R 에서 추론).
    /// 1 개보다 적지 않고 40 개를 넘지 않습니다.
    /// </summary>
    public static int DeltaChannels(double riverKgPerS, double waveM)
    {
        // 파도가 해안을 따라 양쪽으로 옮길 수 있는 가장 많은 흙 [kg/s]: 2·0.06·1590·H^2.4·T^0.2·0.49 (T 는 파도의 주기 [s]).
        // 예: H 1.5 m, T 6.1 s 이면 약 360 kg/s 입니다.
        double h = Math.Max(waveM, 0.0);
        double wave = 2.0 * 0.06 * 1590.0 * 0.49 * NpMath.Power(h, 2.4) * NpMath.Power(5.0 * Math.Sqrt(h), 0.2);
        return (int)Math.Min(Math.Max(Math.Floor(riverKgPerS / Math.Max(wave, 1.0e-6)), 1.0), 40.0);
    }

    private static double Retreat(byte rock) => rock switch
    {
        Rocks.Granite or Rocks.Volcanic => RetreatHard,
        Rocks.Limestone or Rocks.Sandstone => RetreatMedium,
        _ => RetreatWeak,
    };

    /// <summary>
    /// 해안 필드 다섯 개를 셈합니다: wave_height_m(바다 칸), coast_form·sea_cliff_m·inlet_depth_m·delta_channels(바다와 닿은 뭍 칸).
    /// 설정에 [coast] 절이 없거나 enabled 가 false 이면 null.
    /// </summary>
    public static FieldSet? Compute(CellGraph graph, FieldSet f, Config cfg)
    {
        if (!cfg.Contains("coast") || !cfg.B("coast.enabled"))
        {
            return null;
        }
        double tide = cfg.F("coast.tidal_range_m");
        double fetchCap = cfg.FOr("sea.fetch_cap_m", SeaFields.FetchCapM);
        double cooling = cfg.F("lakes.lgm_cooling_c");
        double lapse = cfg.F("climate.lapse_rate_c_per_m");
        double amplitude = cfg.F("lakes.summer_amplitude_c");
        if (!(tide >= 0.0))
        {
            throw new ArgumentException($"coast.tidal_range_m({tide} m)은 0 이상이어야 합니다. 지구 해안의 흔한 값은 1~3 m 입니다.");
        }
        int n = graph.NCells;
        bool[] ocean = f.Get<bool>("is_ocean");
        double[] exposure = f.GetFloat64("wave_exposure");
        double[] lat = Climate.LatitudeRad(graph, cfg);
        double[] relief = f.GetFloat64("relief_m");
        double[] zMean = f.GetFloat64("z_mean_m");
        double[] temp = f.GetFloat64("temperature_c");
        double[] precip = f.GetFloat64("precip_m_per_yr");
        double[] q = f.GetFloat64("discharge_m3_per_yr");
        double[] qs = f.GetFloat64("sediment_flux_m3_per_yr");
        double[] width = f.GetFloat64("river_width_m");
        bool[] river = f.Get<bool>("is_river");
        long[] rcv = f.Get<long>("receiver");
        byte[] rock = f.Get<byte>("surface_rock");
        double[] wave = new double[n];
        byte[] form = new byte[n];
        double[] cliff = new double[n];
        double[] inlet = new double[n];
        byte[] channels = new byte[n];
        Parallelism.For(0, n, c => wave[c] = ocean[c] ? WaveHeight(StrongThird * WindSpeed(lat[c] * 180.0 / Math.PI), exposure[c] * fetchCap) : 0.0);
        Parallelism.For(0, n, c =>
        {
            if (ocean[c])
            {
                return;
            }
            double high = -1.0;
            for (int s = c * CellGraph.NSlots; s < (c + 1) * CellGraph.NSlots; s++)
            {
                int v = graph.Nbr[s];
                high = v >= 0 && ocean[v] ? Math.Max(high, wave[v]) : high;
            }
            if (high < 0.0)
            {
                return;
            }
            bool mouth = river[c] && rcv[c] != c && ocean[rcv[c]];
            double water = q[c] / Constants.SecondsPerYear;
            double sediment = qs[c] / Constants.SecondsPerYear;
            double steep = Math.Min(relief[c] / HillLengthM, SlopeMax);
            double back = Math.Min(Retreat(rock[c]) * StillStandYr * Math.Min(high / RetreatWaveM, 2.0), RetreatMaxM);
            cliff[c] = steep * back;
            // 산꼭대기에만 얼음이 있던 해안은 빼야 합니다. 그래서 IceReachM 높이의 기온에서도 얼음이 남는지 봅니다.
            double low = temp[c] + (lapse * Math.Max(zMean[c] - IceReachM, 0.0));
            bool iced = Glaciation.HoldsIce(low - cooling, precip[c], lat[c], amplitude);
            if (mouth && width[c] >= DeltaRiverWidthM && !iced && DeltaProbability(water, sediment, wave[rcv[c]], tide) > 0.5)
            {
                form[c] = Delta;
                channels[c] = (byte)DeltaChannels(sediment * RhoSediment, wave[rcv[c]]);
                cliff[c] = 0.0;
            }
            else if (iced && relief[c] >= FjordReliefM)
            {
                form[c] = Fjord;
                // 뉴질랜드 피오르드랜드에서 잰 깊이 150~450 m 를 기복 600~1,800 m 에 맞춰 폅니다 (가정).
                inlet[c] = NpMath.Clip(0.25 * relief[c], 150.0, 450.0);
            }
            else if (mouth && width[c] >= DeltaRiverWidthM && relief[c] >= DrownedReliefM)
            {
                form[c] = DrownedValley;
                // 골짜기 어귀를 메운 흙 위에 남은 물의 깊이 20~60 m.
                inlet[c] = NpMath.Clip(0.08 * relief[c], 20.0, 60.0);
            }
            else if (cliff[c] >= CliffMinM)
            {
                form[c] = Cliff;
            }
            else
            {
                form[c] = Low;
                cliff[c] = 0.0;
            }
        });
        return new FieldSet
        {
            ["wave_height_m"] = wave,
            ["coast_form"] = form,
            ["sea_cliff_m"] = cliff,
            ["inlet_depth_m"] = inlet,
            ["delta_channels"] = channels,
        };
    }
}
