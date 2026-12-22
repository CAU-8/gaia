using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;

namespace Gaia.Planet;

/// <summary>
/// 대륙에서 떨어져 나간 조각(마다가스카르 같은 큰 섬과, 물에 잠긴 대륙 조각) (docs/pipeline.md 4.13).
/// </summary>
/// <remarks>
/// 왜 필요한가: 대륙은 큰 덩어리로만 있고, 바다 한가운데에는 화산이 만든 섬뿐이었습니다. 마다가스카르처럼 대륙과 같은 돌로 된 큰 섬이 없었습니다.
/// 지구에서는 대륙이 갈라져 바다가 열린 뒤, 갈라지는 자리가 대륙 가장자리 안쪽으로 한 번 더 옮겨 갑니다. 그러면 가장자리가 띠처럼 떨어져 나와
/// 바다를 사이에 두고 멀어집니다 (Müller 외 2001, Tetreault 와 Buiter 2014, doi 10.5194/se-5-1243-2014).
/// 갈라지는 과정은 계산하지 않습니다. 판이 부딪치지 않는 해안에서 대륙 지각을 떼어 같은 판의 바다로 옮깁니다. 떼어 낸 자리는 바다가 됩니다.
/// 조각은 늘어나며 얇아져서 대륙(35 km)보다 낮게 뜹니다. 그래서 두꺼운 조각만 섬이 되고 나머지는 물에 잠긴 고원으로 남습니다.
/// </remarks>
public static class Fragments
{
    public const long StreamPlace = 361;
    public const long StreamShape = 362;

    /// <summary>조각의 길이 ÷ 폭. 지구의 조각 여덟 개를 잰 값의 가운데값입니다.</summary>
    public const double Elongation = 2.7;

    /// <summary>떼어 낼 해안과 옮겨 놓을 바다가 판이 부딪치는 곳에서 떨어져 있어야 하는 거리 [m].</summary>
    public const double ConvergentClearanceM = 500_000.0;

    /// <summary>조각 하나를 놓으려고 살펴보는 해안 자리의 최대 수.</summary>
    public const int TriesPerFragment = 60;

    /// <summary>테두리를 울퉁불퉁하게 하는 노이즈의 세기 (타원 반지름에 대한 비율).</summary>
    public const double OutlineNoise = 0.45;

    /// <summary>떼어 낼 땅덩어리가 조각의 몇 배 이상 커야 하는지. 작은 섬에서 떼면 섬이 부서집니다.</summary>
    public const double ParentToPiece = 20.0;

    /// <summary>놓인 조각 하나. 거리는 떼어 낸 뒤의 해안에서 조각까지입니다.</summary>
    public sealed record Piece(int CoastCell, double AreaM2, double GapM, double ThicknessM, int NCells);

    /// <summary>
    /// 결과. Continental: 조각을 옮긴 뒤의 대륙 지각. ThicknessM: 조각 칸의 지각 두께 [m], 나머지는 NaN. MarginM: 조각 가장자리에서 얇아지는
    /// 띠의 폭 [m]. Pieces: 놓인 조각 목록.
    /// </summary>
    public sealed record Result(bool[] Continental, double[] ThicknessM, double[] MarginM, IReadOnlyList<Piece> Pieces);

    private sealed record Settings(
        int Count, double AreaMedianM2, double AreaSpread, double GapMinM, double GapMaxM, double ThicknessM, double ThicknessSpreadM);

    private static Settings? Read(Config cfg)
    {
        if (!cfg.Contains("fragments") || !cfg.B("fragments.enabled"))
        {
            return null;
        }
        double F(string key, bool zeroOk = false)
        {
            double v = cfg.F("fragments." + key);
            return double.IsFinite(v) && (v > 0.0 || (zeroOk && v == 0.0))
                ? v
                : throw new ArgumentException(
                    $"fragments.{key} 는 {(zeroOk ? "0 이상" : "0 보다 큰 값")}이어야 합니다. 받은 값: {v}. 대륙 조각을 두지 않으려면 fragments.enabled = false 로 두세요.");
        }
        double[] gap = cfg.FArray("fragments.gap_m");
        if (gap.Length != 2 || !(gap[0] > 0.0 && gap[1] >= gap[0]))
        {
            throw new ArgumentException($"fragments.gap_m 은 [가장 가까운 거리, 가장 먼 거리] 두 값이고 앞이 0 보다 크고 뒤보다 크지 않아야 합니다. 받은 값: [{string.Join(", ", gap)}]");
        }
        long count = cfg.I("fragments.count");
        if (count < 0)
        {
            throw new ArgumentException($"fragments.count 는 0 이상이어야 합니다. 받은 값: {count}");
        }
        return new Settings(
            (int)count, F("area_median_m2"), F("area_spread", zeroOk: true), gap[0], gap[1], F("thickness_m"), F("thickness_spread_m", zeroOk: true));
    }

    /// <summary>
    /// 대륙 조각을 떼어 옮깁니다. plates 에는 plate_id, dist_convergent_m 이 있어야 합니다. 끄거나 하나도 놓지 못하면 null 입니다.
    /// </summary>
    /// <remarks>
    /// 조각 하나마다: 넓이(로그 정규), 두께(정규), 거리(로그 균등)를 뽑고, 해시 순서로 고른 해안 칸에서 자리를 찾습니다.
    /// 해안에서 대륙 쪽으로 붙은 타원 안의 대륙 칸을 떼어, 바다 쪽으로 (거리 + 조각의 폭) 만큼 구 위에서 돌려 놓습니다.
    /// 옮긴 칸이 모두 같은 판의 바다이고, 다른 대륙과 판이 부딪치는 곳에서 떨어져 있어야 놓습니다.
    /// 예: 넓이 10만 km² 면 폭 217 km, 길이 586 km 인 조각입니다. 거리 400 km 면 617 km 바다 쪽으로 옮겨집니다.
    /// </remarks>
    public static Result? Place(CellGraph graph, bool[] continental, FieldSet plates, Config cfg)
    {
        Settings? st = Read(cfg);
        if (st is null || st.Count == 0)
        {
            return null;
        }
        int n = graph.NCells;
        int face = (int)graph.Shape[1];
        double radius = graph.R!.Value;
        double[] unit = graph.Unit();
        int[] plate = plates.Get<int>("plate_id");
        double[] dConv = plates.GetFloat64("dist_convergent_m");
        long seed = Plates.SubSeed(cfg.I("planet.seed"), StreamPlace);
        bool[] cont = (bool[])continental.Clone();
        double[] thick = new double[n];
        double[] margin = new double[n];
        Array.Fill(thick, double.NaN);
        double[] noise = Noise.Fbm3(unit, Plates.SubSeed(cfg.I("planet.seed"), StreamShape), 3, frequency: radius / 400_000.0);
        double shelfMargin = cfg.F("crust.margin_width_m");
        // 가장 큰 바다에 닿은 해안만 봅니다. 대륙 안쪽의 작은 바다에 놓으면 섬이 아니라 호수 속 땅이 됩니다.
        double[] landArea = MassArea(graph, continental, true);
        double[] seaArea = MassArea(graph, continental, false);
        double widest = seaArea.Max();
        bool[] openSea = Array.ConvertAll(seaArea, v => v == widest);
        bool Coast(int c)
        {
            for (int s = 0; s < CellGraph.NSlots; s++)
            {
                int v = graph.Nbr[(c * CellGraph.NSlots) + s];
                if (v >= 0 && openSea[v])
                {
                    return continental[c];
                }
            }
            return false;
        }
        int[] sites = Enumerable.Range(0, n).Where(c => Coast(c) && !(dConv[c] < ConvergentClearanceM))
            .OrderBy(c => Hashing.Hash3(seed, c, 1)).ToArray();
        var pieces = new List<Piece>();
        int at = 0;
        double minArea = 2.0 * graph.Spacing * graph.Spacing;
        for (int k = 0; k < st.Count; k++)
        {
            double area = Math.Max(st.AreaMedianM2 * Math.Exp(st.AreaSpread * Math.Clamp(Normal(seed, k, 2), -2.0, 2.0)), minArea);
            double h = st.ThicknessM + (st.ThicknessSpreadM * Math.Clamp(Normal(seed, k, 4), -2.5, 2.5));
            h = Math.Max(h, cfg.F("crust.oceanic_thickness_m") + 1_000.0);
            double gap = st.GapMinM * Math.Pow(st.GapMaxM / st.GapMinM, Hashing.HashUnit(seed, k, 6));
            double b = 0.5 * Math.Sqrt(4.0 * area / (Math.PI * Elongation));
            double a = Elongation * b;
            for (int t = 0; t < TriesPerFragment && at < sites.Length; t++, at++)
            {
                int site = sites[at];
                if (!cont[site] || landArea[site] < ParentToPiece * area || !TrySite(site, a, b, gap, out List<int> from, out List<int> to))
                {
                    continue;
                }
                foreach (int c in from)
                {
                    cont[c] = false;
                }
                double got = 0.0;
                foreach (int c in to)
                {
                    cont[c] = true;
                    thick[c] = h;
                    // 좁은 조각도 가운데는 제 두께가 되게, 얇아지는 띠를 조각 폭의 절반보다 넓게 두지 않습니다.
                    margin[c] = Math.Min(shelfMargin, b);
                    got += graph.Area[c];
                }
                pieces.Add(new Piece(site, got, gap, h, to.Count));
                at++;
                break;
            }
        }
        return pieces.Count == 0 ? null : new Result(cont, thick, margin, pieces);

        bool TrySite(int site, double a, double b, double gap, out List<int> from, out List<int> to)
        {
            from = [];
            to = [];
            var x0 = new Vec(unit[site * 3], unit[(site * 3) + 1], unit[(site * 3) + 2]);
            // 바다 쪽 방향: 둘레의 대륙 칸에서 멀어지는 쪽.
            double look = Math.Cos(Math.Max(1.5 * b, 2.5 * graph.Spacing) / radius);
            var land = new Vec(0.0, 0.0, 0.0);
            double nLand = 0.0;
            double nAll = 0.0;
            for (int c = 0; c < n; c++)
            {
                var p = new Vec(unit[c * 3], unit[(c * 3) + 1], unit[(c * 3) + 2]);
                if (x0.Dot(p) < look)
                {
                    continue;
                }
                nAll++;
                if (cont[c])
                {
                    nLand++;
                    land += p;
                }
            }
            // 땅이 좁은 곳(반도 끝)이나 만 안쪽에서는 떼지 않습니다.
            if (nLand < 0.35 * nAll || nLand > 0.7 * nAll)
            {
                return false;
            }
            Vec sea = (x0 * x0.Dot(land)) + (land * -1.0);
            double len = Math.Sqrt(sea.Dot(sea));
            if (!(len > 1.0e-9))
            {
                return false;
            }
            sea *= 1.0 / len;
            Vec along = x0.Cross(sea);
            double shift = (gap + (2.0 * b)) / radius;
            bool Inside(Vec q, int cell)
            {
                double u = Math.Asin(Math.Clamp(q.Dot(along), -1.0, 1.0)) * radius / a;
                double v = ((Math.Atan2(q.Dot(sea), q.Dot(x0)) * radius) + b) / b;
                double r = 1.0 + (OutlineNoise * noise[cell]);
                return (u * u) + (v * v) < r * r;
            }
            double cosNear = Math.Cos((1.6 * a / radius) + 0.02);
            double cs = Math.Cos(shift);
            double sn = Math.Sin(shift);
            Vec center = (x0 * cs) + (sea * sn);
            var taken = new HashSet<int>();
            int nSource = 0;
            for (int c = 0; c < n; c++)
            {
                var p = new Vec(unit[c * 3], unit[(c * 3) + 1], unit[(c * 3) + 2]);
                if (x0.Dot(p) > cosNear && Inside(p, c))
                {
                    nSource++;
                    if (cont[c])
                    {
                        if (plate[c] != plate[site] || !double.IsNaN(thick[c]))
                        {
                            return false;
                        }
                        from.Add(c);
                    }
                }
                if (center.Dot(p) > cosNear)
                {
                    // 옮겨 온 칸이 떠나온 자리를 찾아, 그 자리가 떼어 낸 대륙이면 대륙이 됩니다. 그래서 조각의 바다 쪽 해안은 옛 해안 모양입니다.
                    double pn = p.Dot(sea);
                    double px = p.Dot(x0);
                    Vec q = (x0 * ((px * cs) + (pn * sn))) + (sea * ((pn * cs) - (px * sn))) + (along * p.Dot(along));
                    int src = Cubesphere.CellOf(q.X, q.Y, q.Z, face);
                    if (cont[src] && Inside(q, src))
                    {
                        to.Add(c);
                    }
                }
            }
            if (from.Count < 0.6 * nSource || to.Count < 2)
            {
                return false;
            }
            var own = new HashSet<int>(from);
            foreach (int c in to)
            {
                if (cont[c] || !openSea[c] || plate[c] != plate[site] || dConv[c] < ConvergentClearanceM)
                {
                    return false;
                }
                // 다른 대륙에 닿으면 섬이 아니라 반도가 됩니다. 두 칸 떨어진 곳까지 봅니다.
                for (int s = 0; s < CellGraph.NSlots; s++)
                {
                    int v = graph.Nbr[(c * CellGraph.NSlots) + s];
                    if (v < 0)
                    {
                        continue;
                    }
                    for (int s2 = 0; s2 < CellGraph.NSlots; s2++)
                    {
                        int w = graph.Nbr[(v * CellGraph.NSlots) + s2];
                        if ((w >= 0 && cont[w] && !own.Contains(w)) || (cont[v] && !own.Contains(v)))
                        {
                            return false;
                        }
                    }
                }
            }
            return true;
        }
    }

    // 칸마다 그 칸이 든 덩어리(이어진 대륙 또는 이어진 바다)의 넓이 [m²]. want 가 아닌 칸은 0 입니다.
    private static double[] MassArea(CellGraph graph, bool[] continental, bool want)
    {
        int n = graph.NCells;
        double[] output = new double[n];
        bool[] seen = new bool[n];
        var mass = new List<int>();
        for (int start = 0; start < n; start++)
        {
            if (seen[start] || continental[start] != want)
            {
                continue;
            }
            mass.Clear();
            mass.Add(start);
            seen[start] = true;
            double sum = 0.0;
            for (int k = 0; k < mass.Count; k++)
            {
                int c = mass[k];
                sum += graph.Area[c];
                for (int s = 0; s < CellGraph.NSlots; s++)
                {
                    int v = graph.Nbr[(c * CellGraph.NSlots) + s];
                    if (v >= 0 && !seen[v] && continental[v] == want)
                    {
                        seen[v] = true;
                        mass.Add(v);
                    }
                }
            }
            foreach (int c in mass)
            {
                output[c] = sum;
            }
        }
        return output;
    }

    // 표준 정규 분포 값 (Box-Muller). 스트림 stream 과 stream + 1 을 씁니다.
    private static double Normal(long seed, long k, long stream) =>
        Math.Sqrt(-2.0 * Math.Log(1.0 - Hashing.HashUnit(seed, k, stream))) * Math.Cos(2.0 * Math.PI * Hashing.HashUnit(seed, k, stream + 1));

    private readonly record struct Vec(double X, double Y, double Z)
    {
        public double Dot(Vec o) => (X * o.X) + (Y * o.Y) + (Z * o.Z);

        public Vec Cross(Vec o) => new((Y * o.Z) - (Z * o.Y), (Z * o.X) - (X * o.Z), (X * o.Y) - (Y * o.X));

        public static Vec operator +(Vec a, Vec b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

        public static Vec operator *(Vec a, double s) => new(a.X * s, a.Y * s, a.Z * s);
    }
}
