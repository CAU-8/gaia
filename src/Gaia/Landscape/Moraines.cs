using System;
using System.Collections.Generic;
using Gaia.Core;
using Gaia.Numerics;

namespace Gaia.Landscape;

/// <summary>빙하가 쌓은 둑의 설정 ([moraines]).</summary>
public sealed record MoraineSettings(double HeightRatio, double HeightMinM, double HeightMaxM, double LateralShare, long Stages)
{
    /// <summary>설정에서 읽어 검사합니다. 절이 없거나 enabled 가 false 이면 null.</summary>
    public static MoraineSettings? FromConfig(Config cfg)
    {
        if (!cfg.Contains("moraines") || !cfg.B("moraines.enabled"))
        {
            return null;
        }
        var st = new MoraineSettings(
            cfg.F("moraines.height_ratio"), cfg.F("moraines.height_min_m"), cfg.F("moraines.height_max_m"), cfg.F("moraines.lateral_share"),
            cfg.I("moraines.stages"));
        if (!(st.HeightRatio >= 0.0 && st.HeightMinM >= 0.0 && st.HeightMaxM >= st.HeightMinM && st.LateralShare is >= 0.0 and <= 1.0 && st.Stages is >= 1 and <= 6))
        {
            throw new ArgumentException(
                "moraines 는 height_ratio ≥ 0, 0 ≤ height_min_m ≤ height_max_m, lateral_share 0~1, stages 1~6 이어야 합니다. 받은 값: "
                + $"height_ratio {st.HeightRatio}, height_min_m {st.HeightMinM}, height_max_m {st.HeightMaxM}, lateral_share {st.LateralShare}, stages {st.Stages}");
        }
        return st;
    }
}

/// <summary>
/// 빙하가 쌓은 둑(빙퇴석) (docs/pipeline.md 7.10). 빙하는 바위 부스러기를 싣고 내려와 녹는 자리에 내려놓습니다. 빙하의 끝에는 골짜기를
/// 가로지르는 활 모양의 둑이, 옆에는 골짜기 벽을 따라가는 긴 둑이 남습니다.
/// </summary>
/// <remarks>
/// 하는 일:
/// 1. 빙하의 끝에서 위로 거리 x 떨어진 자리의 얼음 두께를 T = sqrt(2·h₀·x) 로 봅니다 (h₀ = 11.1 m, 바닥이 버티는 힘 100 kPa 에서 나온 값).
///    예: 끝에서 1 km 위는 약 149 m 입니다.
/// 2. 얼음의 표면이 골짜기 벽과 만나는 거리를 얼음 가장자리로 둡니다. 벽의 모양은 <see cref="GlacialValleys.TroughWall"/> 입니다.
/// 3. 얼음 가장자리를 따라 둑을 쌓습니다. 얼음 쪽은 37°, 바깥쪽은 32° 이고, 높이는 가장 두꺼웠던 얼음의 HeightRatio 배입니다.
/// 4. 빙하가 물러나다 멈춘 자리마다 낮은 둑을 한 번 더 쌓습니다 (Stages).
/// 5. 물이 모이는 칸에는 쌓지 않습니다. 강이 둑을 뚫고 지나간 자리입니다.
/// 설선보다 높은 곳에는 쌓지 않습니다. 거기서는 얼음이 녹지 않아 부스러기를 내려놓지 않습니다.
/// 한계: 둑의 높이를 잰 통계를 찾지 못해 높이의 비와 위아래 한계는 가정입니다. 둑 아래로 퍼지는 자갈 평야는 만들지 않습니다.
/// </remarks>
public static class Moraines
{
    /// <summary>얼음 바닥이 버티는 힘 100 kPa ÷ (얼음의 밀도 917 kg/m³ × 중력 9.81 m/s²) [m].</summary>
    public const double PlasticM = 11.1;

    // 얼음 쪽 비탈 37°, 바깥쪽 비탈 32°.
    private const double InnerSlope = 0.75;
    private const double OuterSlope = 0.62;

    // 강이 뚫고 지나간 자리: 이 넓이 이상 물이 모이는 칸에서 BreachM 안은 쌓지 않고, 그 두 배 거리부터 제 높이입니다.
    private const double BreachAreaM2 = 2.5e5;
    private const double BreachM = 25.0;

    // 빙하가 물러나다 멈춘 자리: 설선 아래 길이의 이 몫씩 위로 올라가고, 둑의 높이는 이 배씩 낮아집니다 (가정).
    private const double StageStep = 0.18;
    private const double StageHeight = 0.7;

    // 둑의 높이가 자리마다 들쭉날쭉한 정도와 그 길이 (가정).
    private const double WaveM = 300.0;
    private const long StreamMoraine = 9601;

    /// <summary>빙하의 끝에서 x [m] 위의 얼음 두께 [m]. 예: 1,000 m 이면 약 149 m 입니다.</summary>
    public static double IceThickness(double x) => Math.Sqrt(2.0 * PlasticM * Math.Max(x, 0.0));

    /// <summary>둑의 단면: 얼음 가장자리에서 s [m] (얼음 쪽이 음수) 떨어진 자리의 높이 [m]. height 는 마루의 높이입니다.</summary>
    public static double Profile(double s, double height) =>
        Math.Max(height - (s < 0.0 ? -s * InnerSlope : s * OuterSlope), 0.0);

    /// <summary>
    /// 둑의 두께 [m] (N,) 를 구합니다. z: 빙하가 깎고 흙이 메운 뒤의 높이 [m]. flux: 얼음이 모이는 넓이 [m²]. trunk: 골짜기 빙하가 지난 물길 칸.
    /// snowline: 설선 [m]. area: 상류 면적 [m²]. isOutlet: 유역의 출구.
    /// </summary>
    public static double[] Build(
        CellGraph graph, double[] z, long[] rcv, long[] order, double[] flux, bool[] trunk, double[] snowline, double[] area, bool[] isOutlet,
        GlacialSettings ice, MoraineSettings st, long seed, out int nEnds)
    {
        int n = graph.NCells;
        double[] till = new double[n];
        // 빙하마다 끝 칸, 끝에서의 거리, 가장 두꺼웠던 얼음의 양을 모읍니다. order 는 하류가 먼저입니다.
        int[] end = new int[n];
        double[] up = new double[n];
        double[] peak = new double[n];
        double[] ablation = new double[n];
        Array.Fill(end, -1);
        var ends = new List<int>();
        foreach (long k in order)
        {
            int c = (int)k;
            int r = (int)rcv[c];
            if (!trunk[c])
            {
                continue;
            }
            // 유역의 출구까지 얼음이 찬 골짜기는 끝이 유역 밖에 있습니다.
            bool leaves = r == c || isOutlet[r];
            end[c] = trunk[r] && r != c ? end[r] : (leaves ? -1 : c);
            if (end[c] < 0)
            {
                continue;
            }
            up[c] = end[c] == c ? 0.0 : up[r] + Distance(graph, c, r);
            if (end[c] == c)
            {
                ends.Add(c);
            }
            peak[end[c]] = Math.Max(peak[end[c]], flux[c]);
            if (z[c] < snowline[c])
            {
                ablation[end[c]] = Math.Max(ablation[end[c]], up[c]);
            }
        }
        nEnds = ends.Count;
        if (ends.Count == 0)
        {
            return till;
        }
        int nx = (int)graph.Shape[1];
        int ny = (int)graph.Shape[0];
        // 얼음 가장자리까지의 부호 붙은 거리 (얼음 안이 음수) 와 그 자리를 정한 물길 칸.
        for (long stage = 0; stage < st.Stages; stage++)
        {
            double[] margin = new double[n];
            int[] by = new int[n];
            Array.Fill(margin, double.PositiveInfinity);
            Array.Fill(by, -1);
            for (int o = 0; o < n; o++)
            {
                if (end[o] < 0)
                {
                    continue;
                }
                double x = up[o] - (stage * StageStep * ablation[end[o]]);
                double half = 0.5 * GlacialValleys.TroughWidth(flux[o], ice);
                double r = x > 0.0 ? GlacialValleys.TroughReachAt(IceThickness(x), half) : -1.0;
                double wide = st.HeightMaxM / OuterSlope;
                if (!(r > 0.0))
                {
                    continue;
                }
                int reach = (int)Math.Ceiling((r + wide) / graph.Spacing);
                int oi = o % nx;
                int oj = o / nx;
                for (int j = Math.Max(oj - reach, 0); j <= Math.Min(oj + reach, ny - 1); j++)
                {
                    for (int i = Math.Max(oi - reach, 0); i <= Math.Min(oi + reach, nx - 1); i++)
                    {
                        int c = (j * nx) + i;
                        double s = Distance(graph, c, o) - r;
                        if (s < margin[c])
                        {
                            margin[c] = s;
                            by[c] = o;
                        }
                    }
                }
            }
            double lower = NpMath.Power(StageHeight, stage);
            double[] p = new double[3];
            for (int c = 0; c < n; c++)
            {
                int o = by[c];
                if (o < 0 || isOutlet[c] || z[c] >= snowline[c])
                {
                    continue;
                }
                double thick = GlacialValleys.ExtraDepth(peak[end[o]], ice) + IceThickness(ablation[end[o]]);
                double height = lower * NpMath.Clip(st.HeightRatio * thick, st.HeightMinM, st.HeightMaxM);
                // 끝의 활 모양 둑에서 옆의 긴 둑으로 갈수록 LateralShare 배까지 낮아집니다. 물러나며 멈춘 자리는 끝의 둑만 남깁니다.
                double x = up[o] - (stage * StageStep * ablation[end[o]]);
                double side = NpMath.Clip((x - 200.0) / 600.0, 0.0, 1.0);
                height *= 1.0 - (side * (1.0 - (stage == 0 ? st.LateralShare : 0.0)));
                p[0] = graph.Pos[c * 3];
                p[1] = graph.Pos[(c * 3) + 1];
                height *= NpMath.Clip(1.0 + (1.2 * Noise.Fbm3(p, seed + StreamMoraine + stage, 2, frequency: 1.0 / WaveM)[0]), 0.3, 1.3);
                till[c] = Math.Max(till[c], Profile(margin[c], height));
            }
        }
        Breach(graph, till, area);
        return till;
    }

    // 물이 모이는 칸과 그 둘레의 둑을 없앱니다.
    private static void Breach(CellGraph graph, double[] till, double[] area)
    {
        int nx = (int)graph.Shape[1];
        int ny = (int)graph.Shape[0];
        int reach = (int)Math.Ceiling(2.0 * BreachM / graph.Spacing);
        double[] keep = new double[till.Length];
        Array.Fill(keep, 1.0);
        for (int o = 0; o < till.Length; o++)
        {
            if (area[o] < BreachAreaM2)
            {
                continue;
            }
            for (int j = Math.Max((o / nx) - reach, 0); j <= Math.Min((o / nx) + reach, ny - 1); j++)
            {
                for (int i = Math.Max((o % nx) - reach, 0); i <= Math.Min((o % nx) + reach, nx - 1); i++)
                {
                    int c = (j * nx) + i;
                    keep[c] = Math.Min(keep[c], NpMath.Clip((Distance(graph, c, o) - BreachM) / BreachM, 0.0, 1.0));
                }
            }
        }
        for (int c = 0; c < till.Length; c++)
        {
            till[c] *= keep[c];
        }
    }

    private static double Distance(CellGraph graph, int a, int b)
    {
        double dx = graph.Pos[a * 3] - graph.Pos[b * 3];
        double dy = graph.Pos[(a * 3) + 1] - graph.Pos[(b * 3) + 1];
        return Math.Sqrt((dx * dx) + (dy * dy));
    }
}
