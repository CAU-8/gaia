using System;
using System.Collections.Generic;
using Gaia.Core;

namespace Gaia.Planet;

/// <summary>
/// 대륙이 갈라져 열린 바다 (docs/pipeline.md 4.2): 판이 멀어지는 곳에서는 그 사이에 새 바다 바닥이 생깁니다. 그 자리에는 대륙이 없습니다.
/// </summary>
public static class Breakup
{
    public const long StreamAge = 341;
    public const long StreamNoise = 342;

    /// <summary>열린 바다의 테두리를 들쭉날쭉하게 하는 정도 (기간의 몫).</summary>
    public const double EdgeRoughness = 0.35;
    public const double EdgeFrequency = 3.0;
    public const int EdgeOctaves = 5;

    /// <summary>대륙 안의 갈라지는 경계 가운데 아직 바다가 열리지 않은 곳의 몫. 동아프리카 열곡 같은 곳을 남깁니다.</summary>
    public const double YoungShare = 0.15;

    // 열린 바다 안의 칸은 대륙 점수를 이만큼 낮춥니다. 대륙 점수의 폭(약 ±1.3)보다 커서, 다른 자리가 다 찬 뒤에만 대륙이 됩니다.
    private const double Penalty = 10.0;

    /// <summary>
    /// 칸마다 대륙 점수에서 뺄 값. 판이 갈라지기 시작한 뒤 생긴 바다 바닥이면 0 보다 크고, 해령에 가까울수록 큽니다.
    /// <paramref name="whole"/> 은 가르기 전의 대륙 칸입니다. 설정 <c>plates.breakup_myr</c> 이 없거나 0 이면 null 입니다.
    /// </summary>
    public static double[]? ScorePenalty(CellGraph graph, FieldSet plates, bool[] whole, Config cfg)
    {
        double myr = cfg.FOr("plates.breakup_myr", 0.0);
        if (!(myr >= 0.0) || !double.IsFinite(myr))
        {
            throw new ArgumentException($"plates.breakup_myr({myr}, 백만 년)는 0 이상이어야 합니다. 대륙을 가르지 않으려면 0 으로 두세요.");
        }
        if (myr == 0.0)
        {
            return null;
        }
        int n = graph.NCells;
        int[] plate = plates.Get<int>("plate_id");
        bool[] isDiv = Array.ConvertAll(plates.Get<byte>("boundary_type"), b => b == Plates.Divergent);
        double[] dist = plates.GetFloat64("dist_divergent_m");
        double[] rate = plates.GetFloat64("spreading_m_per_yr");
        int[] across = Plates.AcrossPlate(graph.Nbr, plate);
        long seed = cfg.I("planet.seed");
        long ageSeed = Plates.SubSeed(seed, StreamAge);
        (int A, int B) young = YoungRift(isDiv, plate, across, whole);
        double[] pairAge = new double[n];
        for (int c = 0; c < n; c++)
        {
            if (isDiv[c] && Pair(plate[c], across[c]) != young)
            {
                pairAge[c] = 2.0 * Hashing.HashUnit(ageSeed, Math.Min(plate[c], across[c]), Math.Max(plate[c], across[c]));
            }
        }
        (_, _, double[] age) = Distance.NearestSourceValues(Plates.SamePlateGraph(graph, plate), isDiv, pairAge);
        double[] noise = Noise.Fbm3(graph.Unit(), Plates.SubSeed(seed, StreamNoise), EdgeOctaves, frequency: EdgeFrequency);
        double[] output = new double[n];
        for (int c = 0; c < n; c++)
        {
            // 판에 해령이 없으면 age 가 NaN 이라 그대로 둡니다.
            double opened = age[c] * myr * 1e6 * (1.0 + (EdgeRoughness * noise[c])) * rate[c];
            if (opened > dist[c])
            {
                output[c] = Penalty * (1.0 + (1.0 - (dist[c] / opened)));
            }
        }
        return output;
    }

    private static (int A, int B) Pair(int a, int b) => (Math.Min(a, b), Math.Max(a, b));

    /// <summary>
    /// 이제 막 갈라지기 시작해 바다가 아직 열리지 않은 판 경계 하나. 가르기 전의 대륙(<paramref name="whole"/>)을 지나는 길이가
    /// 모든 갈라지는 경계의 <see cref="YoungShare"/> 에 가장 가까운 경계를 고릅니다. 없으면 (-1, -1) 입니다.
    /// </summary>
    private static (int A, int B) YoungRift(bool[] isDiv, int[] plate, int[] across, bool[] whole)
    {
        var length = new SortedDictionary<(int A, int B), int>();
        int total = 0;
        for (int c = 0; c < isDiv.Length; c++)
        {
            if (isDiv[c] && whole[c])
            {
                (int A, int B) pair = Pair(plate[c], across[c]);
                length[pair] = length.GetValueOrDefault(pair) + 1;
                total++;
            }
        }
        (int A, int B) best = (-1, -1);
        double gap = double.PositiveInfinity;
        foreach (((int A, int B) pair, int cells) in length)
        {
            double d = Math.Abs(cells - (YoungShare * total));
            if (d < gap)
            {
                (best, gap) = (pair, d);
            }
        }
        return best;
    }
}
