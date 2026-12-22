using System;
using System.Collections.Generic;
using Gaia.Core;

namespace Gaia.Geology;

/// <summary>대륙 안쪽을 덮은 퇴적층 설정 ([sediment_cover]).</summary>
public sealed record SedimentCoverSettings(double WavelengthM, double ShieldFraction, double BasinFraction);

/// <summary>
/// 대륙 안쪽의 퇴적층 두께와 그 층 기둥 (docs/pipeline.md 5.3).
/// </summary>
/// <remarks>
/// 지질 템플릿은 대륙 안쪽 어디에나 같은 두께의 층을 둡니다. 거기서는 땅이 어디서나 비슷하게 깎이므로, 그대로 두면 지표가 한 가지
/// 암석으로 덮입니다. 실제 대륙에는 기반암이 드러난 오래된 땅(순상지), 얇은 층이 덮은 땅(대지), 두꺼운 층이 쌓인 낮은 땅(분지)이
/// 섞여 있습니다. 그래서 칸마다 퇴적층 두께를 다르게 정하고, 기반암 위로 사암·셰일·석회암을 되풀이해 쌓습니다.
/// </remarks>
public static class SedimentCover
{
    /// <summary>기반암 꼭대기 높이를 담는 필드 이름 [m].</summary>
    public const string Field = "basement_top_m";

    /// <summary>기반암 위로 되풀이되는 층 (암석, 두께 [m]). 세 암석의 비율은 드러난 퇴적암의 비율에서 왔고, 한 벌의 두께 900 m 는 가정입니다.</summary>
    public static readonly (byte Rock, double Thickness)[] Cycle =
        [(Rocks.Sandstone, 315.0), (Rocks.Shale, 315.0), (Rocks.Limestone, 270.0)];

    /// <summary>퇴적층 두께를 재는 기준 높이 [m]. 기반암 꼭대기 = 이 높이 − 두께. 대륙 안쪽의 흔한 지표 높이에 맞춘 값입니다 (가정).</summary>
    public const double ReferenceM = 300.0;

    /// <summary>분지가 시작하는 퇴적층 두께 [m].</summary>
    public const double PlatformMaxM = 3_000.0;

    /// <summary>가장 두꺼운 분지의 퇴적층 두께 [m].</summary>
    public const double BasinMaxM = 8_000.0;

    /// <summary>순상지에서 기반암이 기준 높이 위로 솟은 가장 큰 값 [m] (이만큼 더 깎였다는 뜻, 가정).</summary>
    public const double ShieldMaxM = 3_000.0;

    /// <summary>순상지에서 기반암이 이보다 깊이 깎인 곳에는 더 깊은 곳에서 굳은 편마암이 드러납니다 [m] (가정).</summary>
    public const double GneissM = 1_500.0;

    /// <summary>아직 굳지 않은 흙과 자갈이 기준 높이에서 아래로 차지하는 가장 큰 두께 [m] (가정).</summary>
    public const double LooseMaxM = 600.0;

    // 솔버가 읽는 층은 이 높이 아래에 둡니다. 이보다 높은 땅은 모두 맨 위층의 암석입니다.
    private const double WindowTopM = 1_200.0;
    private const double CoastM = 150_000.0;
    private const double ForedeepM = 550_000.0;
    private const double ForedeepWidthM = 150_000.0;
    private const int NoiseOctaves = 3;
    private const long NoiseStream = 5211;

    /// <summary>설정 [sediment_cover] 를 읽어 검사합니다. 절이 없거나 enabled 가 false 이면 null.</summary>
    public static SedimentCoverSettings? Settings(Config cfg)
    {
        if (!cfg.Contains("sediment_cover") || !cfg.B("sediment_cover.enabled"))
        {
            return null;
        }
        var st = new SedimentCoverSettings(
            cfg.F("sediment_cover.wavelength_m"), cfg.F("sediment_cover.shield_fraction"), cfg.F("sediment_cover.basin_fraction"));
        if (!(st.WavelengthM > 0.0 && st.ShieldFraction >= 0.0 && st.BasinFraction >= 0.0 && st.ShieldFraction + st.BasinFraction < 1.0))
        {
            throw new ArgumentException(
                "sediment_cover 는 wavelength_m > 0, shield_fraction ≥ 0, basin_fraction ≥ 0, 두 비율의 합 < 1 이어야 합니다. 받은 값: "
                + $"wavelength_m {st.WavelengthM}, shield_fraction {st.ShieldFraction}, basin_fraction {st.BasinFraction}");
        }
        return st;
    }

    /// <summary>
    /// 칸마다 기반암 꼭대기의 높이 [m] (<see cref="Field"/>). 설정이 없으면 null. fields 에는 is_ocean, template_id, dist_convergent_m 이 있어야 합니다.
    /// </summary>
    /// <remarks>
    /// 칸마다 점수를 매기고(노이즈, 바닷가와 산맥 앞에서 높음), 점수가 낮은 땅부터 순상지·대지·분지로 나눕니다. 넓이의 몫은 설정값과
    /// 같습니다. 습곡대와 화산호 칸은 순위를 매길 때 빼고, 값만 같은 규칙으로 채웁니다.
    /// </remarks>
    public static double[]? BasementTop(CellGraph graph, FieldSet fields, byte[] templateId, Config cfg)
    {
        SedimentCoverSettings? st = Settings(cfg);
        if (st is null)
        {
            return null;
        }
        int n = graph.NCells;
        bool[] ocean = fields.Get<bool>("is_ocean");
        double[] conv = fields.GetFloat64("dist_convergent_m");
        double[] score = Noise.Fbm3(
            graph.Unit(), (long)(Hashing.Hash3(cfg.I("planet.seed"), NoiseStream, 0) >> 33), NoiseOctaves,
            frequency: graph.R!.Value / st.WavelengthM);
        double sum = 0.0;
        double sum2 = 0.0;
        double area = 0.0;
        for (int c = 0; c < n; c++)
        {
            if (!ocean[c])
            {
                sum += score[c] * graph.Area[c];
                sum2 += score[c] * score[c] * graph.Area[c];
                area += graph.Area[c];
            }
        }
        if (!(area > 0.0))
        {
            return null;
        }
        double mean = sum / area;
        double sd = Math.Sqrt(Math.Max((sum2 / area) - (mean * mean), 1e-30));
        (double[] coast, _) = Distance.NearestSource(graph, ocean);
        var ranked = new List<int>();
        for (int c = 0; c < n; c++)
        {
            double foredeep = double.IsFinite(conv[c]) ? (conv[c] - ForedeepM) / ForedeepWidthM : double.PositiveInfinity;
            score[c] = ((score[c] - mean) / sd) + Math.Exp(-coast[c] / CoastM) + Math.Exp(-(foredeep * foredeep));
            if (!ocean[c] && templateId[c] == Model.Platform)
            {
                ranked.Add(c);
            }
        }
        if (ranked.Count == 0)
        {
            return null;
        }
        ranked.Sort((a, b) => score[a] != score[b] ? score[a].CompareTo(score[b]) : a.CompareTo(b));
        double[] sorted = new double[ranked.Count];
        double[] share = new double[ranked.Count];
        double run = 0.0;
        for (int k = 0; k < sorted.Length; k++)
        {
            sorted[k] = score[ranked[k]];
            run += graph.Area[ranked[k]];
            share[k] = run;
        }
        double[] top = new double[n];
        Parallelism.For(0, n, c =>
        {
            int k = Array.BinarySearch(sorted, score[c]);
            k = Math.Clamp(k < 0 ? ~k : k, 0, sorted.Length - 1);
            top[c] = ReferenceM - Thickness(share[k] / run, st);
        });
        return top;
    }

    /// <summary>
    /// 넓이 순위 q (0~1) 의 퇴적층 두께 [m]. 음수는 기반암이 그만큼 더 깎였다는 뜻입니다. 순상지에서 −3,000~0, 대지에서 0~3,000, 분지에서 3,000~8,000 m.
    /// </summary>
    /// <remarks>예: 순상지 0.22, 분지 0.30 이면 q = 0.45 의 두께는 3,000 × (0.45 − 0.22) ÷ 0.48 ≈ 1,438 m 입니다.</remarks>
    public static double Thickness(double q, SedimentCoverSettings st)
    {
        double basin = 1.0 - st.BasinFraction;
        if (q < st.ShieldFraction)
        {
            return -ShieldMaxM * (1.0 - (q / st.ShieldFraction));
        }
        return q < basin
            ? PlatformMaxM * (q - st.ShieldFraction) / (basin - st.ShieldFraction)
            : PlatformMaxM + ((BasinMaxM - PlatformMaxM) * (q - basin) / st.BasinFraction);
    }

    /// <summary>
    /// 기반암 꼭대기가 basementTop [m] 인 칸의 층 기둥을 bottom (nLayers 개, 위에서부터) 과 rock (nLayers + 1 개) 에 씁니다.
    /// </summary>
    public static void WriteColumn(double basementTop, int nLayers, Span<double> bottom, Span<byte> rock)
    {
        double thickness = ReferenceM - basementTop;
        byte basement = thickness < -GneissM ? Rocks.Gneiss : Rocks.Granite;
        double limit = WindowTopM;
        int used = 0;
        if (thickness > PlatformMaxM)
        {
            // 분지의 맨 위: 아직 굳지 않은 흙과 자갈. 분지가 깊을수록 두껍습니다.
            limit = ReferenceM - (LooseMaxM * (thickness - PlatformMaxM) / (BasinMaxM - PlatformMaxM));
            bottom[0] = limit;
            rock[0] = Rocks.Alluvium;
            used = 1;
        }
        double cycle = 0.0;
        foreach ((_, double t) in Cycle)
        {
            cycle += t;
        }
        // limit 보다 낮은 가장 높은 층 바닥에서 시작해 아래로 내려갑니다. 층 k 의 바닥은 기반암 꼭대기에 아래층 두께를 더한 높이입니다.
        long k0 = 0;
        double low = basementTop;
        if (low < limit)
        {
            long turns = (long)Math.Floor((limit - basementTop) / cycle);
            k0 = turns * Cycle.Length;
            low += turns * cycle;
            while (low + Cycle[k0 % Cycle.Length].Thickness < limit)
            {
                low += Cycle[k0 % Cycle.Length].Thickness;
                k0++;
            }
        }
        for (long k = k0; k >= 0 && used < nLayers; k--)
        {
            bottom[used] = low;
            rock[used] = Cycle[k % Cycle.Length].Rock;
            used++;
            low = k > 0 ? low - Cycle[(k - 1) % Cycle.Length].Thickness : low;
            rock[used] = k > 0 ? Cycle[(k - 1) % Cycle.Length].Rock : basement;
        }
        for (; used < nLayers; used++)
        {
            bottom[used] = bottom[used - 1];
            rock[used + 1] = basement;
        }
    }
}
