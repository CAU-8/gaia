using System;
using Gaia.Core;

namespace Gaia.Planet;

/// <summary>
/// 바다에서 두 판이 부딪치는 곳의 화산 줄(호상열도) 밑에서 지각이 두꺼워지는 양 (docs/pipeline.md 4.11).
/// </summary>
/// <remarks>
/// 왜 필요한가: 화산 줄의 자리는 있었지만 바다 밑이 그대로라, 화산이 수심 약 4 km 에 잠겨 섬이 하나도 되지 못했습니다.
/// 바다 판이 파고드는 동안 마그마가 위쪽 판 밑에 쌓여 지각이 두꺼워집니다. 두꺼운 지각은 물에 뜬 두꺼운 나무처럼 더 높이 뜹니다.
/// 알류샨 열도의 화산 사이 수심은 지각이 약 35 km 인 동쪽에서 0~500 m, 10~20 km 인 서쪽에서 2,000~4,000 m 입니다
/// (Tamura 외 2016, doi 10.1038/srep33517). 전 세계 평균 두께는 26 km 입니다 (Tetreault 와 Buiter 2014, doi 10.5194/se-5-1243-2014).
/// </remarks>
public static class IslandArcs
{
    public const long StreamSegment = 341;

    /// <summary>줄을 따라 두께가 달라지는 노이즈의 옥타브 수.</summary>
    public const int SegmentOctaves = 2;

    /// <summary>화산 줄 가운데에서 지각에 더해지는 두께의 식에 넣는 값. 뜻과 단위는 earth.toml [island_arcs] 의 주석에 있습니다.</summary>
    private sealed record Settings(
        double GrowthM2PerYr, double ConvergenceRefMPerYr, double MaxAgeYr, double WidthM, double MaxThicknessM, double Density,
        double SegmentM, double SegmentSpread);

    private static Settings? Read(Config cfg)
    {
        // 화산을 끄면 화산이 쌓는 지각도 두지 않습니다.
        if (!cfg.Contains("island_arcs") || !cfg.B("island_arcs.enabled") || !cfg.Contains("volcanoes") || !cfg.B("volcanoes.enabled"))
        {
            return null;
        }
        double F(string key, bool zeroOk = false)
        {
            double v = cfg.F("island_arcs." + key);
            return double.IsFinite(v) && (v > 0.0 || (zeroOk && v == 0.0))
                ? v
                : throw new ArgumentException(
                    $"island_arcs.{key} 는 {(zeroOk ? "0 이상" : "0 보다 큰 값")}이어야 합니다. 받은 값: {v}. 바다의 화산 줄을 끄려면 island_arcs.enabled = false 로 두세요.");
        }
        double density = F("crust_density");
        double mantle = cfg.F("crust.rho_mantle");
        if (density >= mantle)
        {
            throw new ArgumentException(
                $"island_arcs.crust_density({density} kg/m³)는 crust.rho_mantle({mantle} kg/m³)보다 작아야 합니다. 맨틀보다 가벼워야 지각이 뜹니다.");
        }
        return new Settings(
            F("growth_m2_per_yr"), F("convergence_ref_m_per_yr"), F("max_age_yr"), F("width_m"), F("max_thickness_m"), density,
            F("segment_m"), F("segment_spread", zeroOk: true));
    }

    /// <summary>
    /// 바다 지각 칸마다 (화산 줄이 더한 지각 두께 [m], 그만큼 바다 밑이 떠오른 높이 [m]). 화산 줄 밖과 대륙 지각은 0 입니다.
    /// fields 에는 crust_type, crust_thickness_m, convergence_kind, subduction_side, convergence_m_per_yr, dist_convergent_m, ocean_age_myr 가 있어야 합니다.
    /// </summary>
    /// <remarks>
    /// 줄 가운데의 두께 = 자라는 속도 × (부딪치는 속도 ÷ 기준 속도) × 자란 햇수 ÷ 폭 × 구간 배율.
    /// 자란 햇수는 max_age_yr 와 그 자리의 바다 지각 나이 가운데 작은 값입니다. 화산 줄은 자기가 올라앉은 바다 바닥보다 오래될 수 없습니다.
    /// 줄에서 벗어나면 가우스 곡선으로 얇아집니다. 곡선 아래 넓이가 두께 × 폭과 같게 폭을 √π 로 나눕니다.
    /// 떠오른 높이 = 두께 × (맨틀 밀도 − 지각 밀도) ÷ (맨틀 밀도 − 물 밀도).
    /// </remarks>
    public static (double[] ThickeningM, double[] RiseM) Thickening(CellGraph graph, FieldSet fields, Config cfg)
    {
        int n = graph.NCells;
        double[] thick = new double[n];
        double[] rise = new double[n];
        Settings? st = Read(cfg);
        if (st is null)
        {
            return (thick, rise);
        }
        byte[] crust = fields.Get<byte>("crust_type");
        byte[] kind = fields.Get<byte>("convergence_kind");
        sbyte[] side = fields.Get<sbyte>("subduction_side");
        double[] speed = fields.GetFloat64("convergence_m_per_yr");
        double[] dConv = fields.GetFloat64("dist_convergent_m");
        double[] seaAge = fields.GetFloat64("ocean_age_myr");
        double[] crustThick = fields.GetFloat64("crust_thickness_m");
        double dArc = Uplift.ArcDistanceM(cfg);
        double sigma = st.WidthM / Math.Sqrt(Math.PI);
        double buoyancy = (cfg.F("crust.rho_mantle") - st.Density) / (cfg.F("crust.rho_mantle") - cfg.F("crust.rho_water"));
        double[] xi = Noise.Fbm3(
            graph.Unit(), Plates.SubSeed(cfg.I("planet.seed"), StreamSegment), SegmentOctaves, frequency: cfg.F("planet.radius_m") / st.SegmentM);
        for (int c = 0; c < n; c++)
        {
            bool upper = side[c] == 1 && (kind[c] == Plates.KindOceanContinent || kind[c] == Plates.KindOceanOcean);
            if (crust[c] != 0 || !upper)
            {
                continue;
            }
            double years = Math.Min(st.MaxAgeYr, seaAge[c] * 1.0e6);
            double peak = st.GrowthM2PerYr * (Math.Max(speed[c], 0.0) / st.ConvergenceRefMPerYr) * years / st.WidthM
                * Math.Max(1.0 + (st.SegmentSpread * xi[c]), 0.0);
            double q = (dConv[c] - dArc) / sigma;
            thick[c] = Math.Clamp(peak, 0.0, Math.Max(st.MaxThicknessM - crustThick[c], 0.0)) * Math.Exp(-(q * q));
            rise[c] = buoyancy * thick[c];
        }
        return (thick, rise);
    }
}
