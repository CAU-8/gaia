using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Gaia.Core;
using Gaia.Geology;
using Gaia.Hero;
using Gaia.Hydro;
using Gaia.IO;
using Gaia.Landscape;
using Gaia.Metrics;
using Gaia.Numerics;
using Gaia.Planet;
using Gaia.Subsurface;

namespace Gaia;

/// <summary>행성(L0) 결과 (PlanetState).</summary>
public sealed class PlanetState(CellGraph graph, FieldSet fields, LayerColumns columns, OrderedDictionary<string, object?> info, OrderedDictionary<string, object?> diag)
{
    public CellGraph Graph { get; } = graph;

    public FieldSet Fields { get; } = fields;

    public LayerColumns Columns { get; } = columns;

    public OrderedDictionary<string, object?> Info { get; } = info;

    public OrderedDictionary<string, object?> Diag { get; } = diag;
}

/// <summary>히어로(L2) 결과 (HeroState).</summary>
public sealed class HeroState(
    CellGraph graph, FieldSet fields, LayerColumns columns, HeroSite? site, List<long[]> rivers, List<object?> fanApexes,
    OrderedDictionary<string, object?> diag)
{
    public CellGraph Graph { get; } = graph;

    public FieldSet Fields { get; } = fields;

    public LayerColumns Columns { get; } = columns;

    public HeroSite? Site { get; } = site;

    public List<long[]> Rivers { get; } = rivers;

    public List<object?> FanApexes { get; } = fanApexes;

    public OrderedDictionary<string, object?> Diag { get; } = diag;
}

/// <summary>run_stages_2_to_4 의 결과 (StageResult).</summary>
public sealed class StageResult(FieldSet fields, List<long[]> rivers, List<object?> fanApexes, SolverResult solver, OrderedDictionary<string, object?> diag,
    LayerColumns columns)
{
    /// <summary>지층 기둥. 화산이 덮은 유역은 맨 위에 화산암 층이 하나 더 있습니다.</summary>
    public LayerColumns Columns { get; } = columns;

    public FieldSet Fields { get; } = fields;

    public List<long[]> Rivers { get; } = rivers;

    public List<object?> FanApexes { get; } = fanApexes;

    public SolverResult Solver { get; } = solver;

    public OrderedDictionary<string, object?> Diag { get; } = diag;
}

/// <summary>
/// 생성 파이프라인: 1단계 재료 → 2~4단계 → 히어로 (src/gaia/pipeline.py, docs/pipeline.md 1·9·13장).
/// </summary>
public static class Pipeline
{
    public const int SolverLogEvery = 10;

    /// <summary>
    /// 선상지·둑·호수·땅속으로 사라지는 개울 때문에 지나는 물이나 흙의 양이 솔버가 쓴 값보다 이 몫 넘게 바뀐 칸에 '정상상태 아님'을
    /// 답니다 (0.01 = 100 가운데 1).
    /// </summary>
    public const double LostFlowTolerance = 0.01;

    private static double Seconds(long t0) => Stopwatch.GetElapsedTime(t0).TotalSeconds;

    // 지나는 양이 솔버가 쓴 값에서 LostFlowTolerance 넘게 바뀌었는지 (둘 다 0 이면 바뀌지 않음).
    private static bool FlowChanged(double now, double solver) => Math.Abs(now - solver) > LostFlowTolerance * Math.Abs(solver);

    internal static void Say(Action<string>? log, string msg) => log?.Invoke(msg);

    private static Action<string>? Every(Action<string>? log, int every)
    {
        if (log is null)
        {
            return null;
        }
        int count = 0;
        return msg =>
        {
            count++;
            if (count == 1 || count % every == 0)
            {
                log(msg);
            }
        };
    }

    /// <summary>기존 profile.compute.numba_threads 를 C# 병렬 커널의 최대 실행 수로 씁니다 (0 = 자동).</summary>
    /// <remarks>기존 설정 이름을 유지해 Python 설정과 하위 호환합니다.</remarks>
    public static int ApplyThreads(Config cfg)
    {
        Section profile = cfg.Sec("profile");
        long want = 0;
        if (profile.Contains("compute") && profile.Sec("compute").Contains("numba_threads"))
        {
            want = profile.I("compute.numba_threads");
        }
        if (want < 0)
        {
            throw new ArgumentException($"profile.compute.numba_threads 는 0 이상이어야 합니다: {want}");
        }
        int top = Environment.ProcessorCount;
        int threads = want == 0 ? top : (int)Math.Min(want, top);
        Parallelism.Configure(threads);
        return threads;
    }

    private static double[] Vector(double[] x, int n, string name)
    {
        if (x.Length == 1 && n != 1)
        {
            double[] o = new double[n];
            Array.Fill(o, x[0]);
            return o;
        }
        if (x.Length != n)
        {
            throw new ArgumentException($"{name} 는 ({n},) 배열 또는 스칼라여야 합니다: 길이 {x.Length}");
        }
        return x;
    }

    /// <summary>솔버 반복 상한 (solver_max_iter). level "hero" 는 profile.hero.max_flow_iterations 가 있으면 그 값.</summary>
    public static int SolverMaxIter(Config cfg, string level)
    {
        int b = (int)cfg.I("landscape.max_flow_iterations");
        if (level == "hero")
        {
            Section profile = cfg.Sec("profile");
            if (profile.Contains("hero") && profile.Sec("hero").Contains("max_flow_iterations"))
            {
                return (int)profile.I("hero.max_flow_iterations");
            }
        }
        return b;
    }

    /// <summary>점수표를 부릅니다 (score).</summary>
    public static OrderedDictionary<string, object?> Score(
        Config cfg, FieldSet? planetFields = null, CellGraph? planetGraph = null, FieldSet? heroFields = null,
        CellGraph? heroGraph = null, IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>>? diag = null) =>
        Scorecard.Build(planetFields, planetGraph, heroFields, heroGraph, diag, cfg);

    /// <summary>
    /// 점수표 요약 (scorecard_summary): n_items, n_judged, n_failed, failed, n_errors, errors. errors 는 계산이 예외로 끝난
    /// 항목(종류와 상관없이)이고, 그 가운데 check·self 는 failed 에도 들어 있습니다.
    /// </summary>
    public static OrderedDictionary<string, object?> ScorecardSummary(OrderedDictionary<string, object?> card)
    {
        var judged = card.Where(kv => ((OrderedDictionary<string, object?>)kv.Value!)["pass"] is not null).ToList();
        var failed = judged.Where(kv => ((OrderedDictionary<string, object?>)kv.Value!)["pass"] is false)
            .Select(kv => kv.Key).OrderBy(k => k, PyJson.CodePointComparer.Instance).Cast<object?>().ToList();
        var errors = Scorecard.ComputeErrors(card).OrderBy(k => k, PyJson.CodePointComparer.Instance).Cast<object?>().ToList();
        return new OrderedDictionary<string, object?>
        {
            ["n_items"] = (long)card.Count,
            ["n_judged"] = (long)judged.Count,
            ["n_failed"] = (long)failed.Count,
            ["failed"] = failed,
            ["n_errors"] = (long)errors.Count,
            ["errors"] = errors,
        };
    }

    /// <summary>
    /// 기록 줄 끝에 붙이는 점수표 결과: "불합격 없음, 계산 실패 없음". 스튜디오 경고(progress.py WARNINGS)가 '계산 실패 N개'를
    /// 찾습니다.
    /// </summary>
    public static string ScorecardLogText(OrderedDictionary<string, object?> summary) =>
        $"불합격 {LogText.Failed((List<object?>)summary["failed"]!)}, 계산 실패 {LogText.Failed((List<object?>)summary["errors"]!)}";

    /// <summary>
    /// 지표를 고친 뒤의 물길 (receiver, 하류가 먼저 오는 순서). 고친 칸(fan), 출구, 옛 수신 셀이 더는 낮지 않은 칸만
    /// 채운 지표에서 가장 가파른 이웃으로 바꾸고, 나머지는 솔버가 정한 수신 셀을 그대로 둡니다.
    /// </summary>
    public static (long[] Receiver, long[] Order) RerouteReceivers(
        CellGraph graph, double[] z, bool[] isOutlet, long[] receiver, bool[] fan, Config cfg)
    {
        int n = graph.NCells;
        double[] zt = Depressions.FillEpsilon(z, graph.Nbr, isOutlet, cfg.F("landscape.fill_epsilon_m"));
        (long[] steep, _, _) = Routing.D8Receivers(zt, graph.Nbr, graph.Dist, isOutlet);
        long[] rcv = new long[n];
        for (int c = 0; c < n; c++)
        {
            long old = receiver[c];
            bool keep = !fan[c] && !isOutlet[c] && old != c && zt[old] < zt[c];
            rcv[c] = keep ? old : steep[c];
        }
        return (rcv, Routing.TopoOrder(rcv));
    }

    /// <summary>호수 물수지와 최종 물길을 번갈아 맞추는 횟수의 상한.</summary>
    private const int LakePasses = 5;

    // 출구에 물수지가 정한 끝 칸을 더합니다. 끝 칸이 없으면 받은 배열을 그대로 돌려줍니다 (물길을 다시 정할지를 이것으로 가립니다).
    private static bool[] WithSinks(bool[] isOutlet, bool[] sink)
    {
        if (Array.IndexOf(sink, true) < 0)
        {
            return isOutlet;
        }
        bool[] o = new bool[isOutlet.Length];
        for (int c = 0; c < o.Length; c++)
        {
            o[c] = isOutlet[c] || sink[c];
        }
        return o;
    }

    /// <summary>
    /// 선상지를 얹은 뒤 물길만 다시 계산합니다 (reroute_after_fans). 반환: receiver, order, discharge_m3_per_yr,
    /// drainage_area_m2, sediment_flux_m3_per_yr, slope.
    /// </summary>
    public static FieldSet RerouteAfterFans(
        CellGraph graph, double[] z, bool[] isOutlet, long[] receiver, bool[] fan, double[] runoffEff, double[] uplift,
        Config cfg, double[]? extraInflow = null)
    {
        int n = graph.NCells;
        z = Vector(z, n, "z");
        runoffEff = Vector(runoffEff, n, "runoff_eff");
        uplift = Vector(uplift, n, "uplift");
        if (isOutlet.Length != n || fan.Length != n)
        {
            throw new ArgumentException($"is_outlet, fan 은 ({n},) bool 배열이어야 합니다");
        }
        if (receiver.Length != n || receiver.Any(r => r < 0 || r >= n))
        {
            throw new ArgumentException($"receiver 는 0..{n - 1} 범위의 ({n},) 정수 배열이어야 합니다");
        }
        (long[] rcv, long[] order) = RerouteReceivers(graph, z, isOutlet, receiver, fan, cfg);
        double[] weight = new double[n];
        double[] sedW = new double[n];
        for (int c = 0; c < n; c++)
        {
            weight[c] = extraInflow is null ? graph.Area[c] * runoffEff[c] : (graph.Area[c] * runoffEff[c]) + extraInflow[c];
            sedW[c] = uplift[c] * graph.Area[c];
        }
        double[] q = AccumulateModule.Accumulate(rcv, order, weight);
        double[] aUp = AccumulateModule.Accumulate(rcv, order, graph.Area);
        double[] qs = AccumulateModule.Accumulate(rcv, order, sedW);
        double[] slope = new double[n];
        for (int c = 0; c < n; c++)
        {
            qs[c] = Math.Max(qs[c], 0.0);
            double d = double.PositiveInfinity;
            for (int s = 0; s < CellGraph.NSlots; s++)
            {
                if (graph.Nbr[(c * CellGraph.NSlots) + s] == rcv[c])
                {
                    d = Math.Min(d, graph.Dist[(c * CellGraph.NSlots) + s]);
                }
            }
            slope[c] = double.IsFinite(d) ? Math.Max(z[c] - z[rcv[c]], 0.0) / d : 0.0;
        }
        return new FieldSet
        {
            ["receiver"] = rcv,
            ["order"] = order,
            ["discharge_m3_per_yr"] = q,
            ["drainage_area_m2"] = aUp,
            ["sediment_flux_m3_per_yr"] = qs,
            ["slope"] = slope,
        };
    }

    /// <summary>
    /// 2~4단계를 한 경로로 돌립니다 (run_stages_2_to_4). zOutlet·temperatureSeaC·runoff 는 길이 1(스칼라) 또는 (N,).
    /// </summary>
    public static StageResult RunStages2To4(
        CellGraph graph, bool[] isOutlet, double[] zOutlet, double[] uplift, double[] runoffEff, double[] precip,
        LayerColumns columns, Config cfg, double[]? extraInflow = null, double? latDeg = null, Action<string>? log = null,
        double[]? runoff = null, bool[]? isOcean = null, double[]? zSeafloor = null, double[]? temperatureSeaC = null,
        int? maxIter = null, double[]? zInit = null, double[]? pet = null,
        IReadOnlyList<SiteVolcano>? volcanoes = null, double[]? islandRise = null,
        InlandBasinPlan? inland = null)
    {
        int n = graph.NCells;
        if (columns.NCells != n)
        {
            throw new ArgumentException($"columns 의 칸 수 {columns.NCells} 가 그래프 칸 수 {n} 와 다릅니다");
        }
        if (isOutlet.Length != n)
        {
            throw new ArgumentException($"is_outlet 은 ({n},) bool 배열이어야 합니다");
        }
        bool sphere = graph.Kind == "sphere";
        bool[] ocean;
        if (isOcean is null)
        {
            ocean = sphere ? (bool[])isOutlet.Clone() : new bool[n];
        }
        else
        {
            if (isOcean.Length != n)
            {
                throw new ArgumentException($"is_ocean 은 ({n},) bool 배열이어야 합니다");
            }
            for (int c = 0; c < n; c++)
            {
                if (isOcean[c] && !isOutlet[c])
                {
                    throw new ArgumentException("바다 칸은 모두 출구(is_outlet)여야 합니다");
                }
            }
            ocean = isOcean;
        }
        double[] u = Vector(uplift, n, "uplift");
        double[] rEff = Vector(runoffEff, n, "runoff_eff");
        double[] p = Vector(precip, n, "precip");
        foreach (double v in p)
        {
            if (!(double.IsFinite(v) && v > 0))
            {
                throw new ArgumentException("precip 는 0 보다 큰 유한한 값이어야 합니다");
            }
        }
        double[] rGw = runoff is null ? rEff : Vector(runoff, n, "runoff");
        double[]? inflow = extraInflow is null ? null : Vector(extraInflow, n, "extra_inflow");
        if (!sphere && temperatureSeaC is null && latDeg is null)
        {
            throw new ArgumentException("평면 그래프에는 lat_deg 나 temperature_sea_c 를 줘야 합니다 (기온)");
        }

        var sec = new OrderedDictionary<string, object?>();
        long tAll = Stopwatch.GetTimestamp();

        // --- 2단계: 정상상태 솔버
        long t = Stopwatch.GetTimestamp();
        Say(log, $"[2단계] 솔버 시작: 칸 {LogText.N(n)}개, 물이 빠지는 출구 칸 {LogText.N(isOutlet.Count(b => b))}개");
        // 닫힌 분지가 있으면 분지의 가장 낮은 칸도 물이 끝나는 칸으로 두고, 분지의 경계를 끊은 그래프에서 풉니다.
        // 그 뒤의 단계는 원래 그래프와 원래 출구를 씁니다. 분지가 정말 닫히는지는 아래 호수 물수지가 정합니다.
        bool[] solverOutlet = isOutlet;
        double[] solverZOutlet = zOutlet;
        if (inland is not null)
        {
            solverOutlet = (bool[])isOutlet.Clone();
            solverZOutlet = (double[])Vector(zOutlet, n, "z_outlet").Clone();
            for (int c = 0; c < n; c++)
            {
                if (inland.Sink[c])
                {
                    solverOutlet[c] = true;
                    solverZOutlet[c] = inland.ZSink[c];
                }
            }
        }
        SolverResult res = Solver.SolveSteadyState(
            inland?.Graph ?? graph, solverOutlet, solverZOutlet, u, rEff, columns, cfg, zInit, inflow, maxIter, Every(log, SolverLogEvery));
        sec["solver"] = Seconds(t);
        if (res.UpliftEffective is not null)
        {
            u = res.UpliftEffective;
        }
        OrderedDictionary<string, object?> sd = res.Diag();
        // '수렴 못 함' 은 스튜디오 경고(progress.py WARNINGS)가 찾는 글자입니다.
        Say(log, $"[2단계] 솔버 끝: 반복 {sd["iterations"]}번, {((bool)sd["converged"]! ? "수렴함" : "반복 상한까지 수렴 못 함")}, "
            + $"방향을 묶은 칸 {LogText.N((long)sd["n_frozen"]!)}개, {(double)sec["solver"]!:F2} s");

        // --- 3단계: 골짜기 바닥(히어로 유역만) → 선상지 → 물길만 다시
        // 선상지의 꼭짓점은 골짜기 바닥을 넣기 전의 경사로 찾습니다. 넣은 뒤의 경사로 찾으면 지류가 바닥에 닿는 곳마다 선상지가 생깁니다.
        t = Stopwatch.GetTimestamp();
        SolverResult resV = res;
        ValleyFloorResult valley = ValleyFloor.Apply(graph, res, isOutlet, u, rEff, columns, cfg);
        res = valley.Solver;
        sec["valley_floor"] = Seconds(t);
        if (valley.Diag["applied"] is true)
        {
            Say(log, $"[3단계] 골짜기 바닥: {LogText.N((long)valley.Diag["n_floor_cells"]!)}칸, 가장 넓은 폭 {(double)valley.Diag["width_max_m"]!:F0} m, "
                + $"깎아 낸 땅 {(double)valley.Diag["removed_m3"]! / 1.0e9:F1} km³, {(double)sec["valley_floor"]!:F2} s");
        }
        t = Stopwatch.GetTimestamp();
        (double[] z, bool[] fan, bool[] notSteady, List<object?> apexes) = Fans.AddFans(graph, res.Z, resV, cfg);
        // 산사태 둑과 메운 흙 (히어로 유역만): 둑이 있을 기대 수를 솟는 속도와 골짜기 모양에서 계산해 뽑고, 둑과 선상지 뒤의
        // 웅덩이를 강이 실어 온 흙으로 메웁니다. 덜 메워진 둑 뒤에만 호수가 남고, 호수는 4단계에서 정합니다.
        DamResult damResult = Dams.Apply(graph, z, res, u, rEff, isOutlet, cfg, fan);
        z = damResult.Z;
        bool[] dam = damResult.Dam;
        bool[] valleyFill = damResult.Fill;
        List<object?> dams = damResult.Sites;
        // 빙하가 깎은 골짜기 (히어로 유역만): 둑이 놓인 뒤에 깎습니다. 물이 고이는 자리는 뒤의 호수 단계가 찾습니다.
        long tIce = Stopwatch.GetTimestamp();
        double latIce = latDeg is null ? 0.0 : latDeg.Value * (Math.PI / 180.0);
        GlacialResult glacial = GlacialValleys.Apply(
            graph, z, res, isOutlet, p,
            sphere ? [] : temperatureSeaC is not null ? Vector(temperatureSeaC, n, "temperature_sea_c")
                : Climate.SurfaceTemperature(Climate.LatitudeRad(graph, cfg, latDeg), null, cfg),
            latIce, cfg);
        z = glacial.Z;
        sec["glacial_valleys"] = Seconds(tIce);
        if (glacial.Diag["applied"] is true)
        {
            Say(log, $"[3단계] 빙하기에 얼음이 덮였던 칸 {LogText.N((long)glacial.Diag["n_ice_cells"]!)}개(눈이 남는 높이 {(double)glacial.Diag["snowline_m"]!:F0} m), "
                + $"골짜기 머리의 우묵한 자리 {glacial.Diag["n_cirques"]}곳, 깎아 낸 땅 {(double)glacial.Diag["removed_m3"]! / 1.0e9:F1} km³, "
                + $"빙하의 끝 {glacial.Diag["n_glacier_ends"]}곳에 쌓은 둑 {(double)glacial.Diag["moraine_m3"]! / 1.0e6:F1}백만 m³, "
                + $"{(double)sec["glacial_valleys"]!:F2} s");
        }
        // 화산: 히어로 유역에서는 원뿔을 얹고 나이만큼 깎습니다. 둑 뒤를 메우는 계산 뒤에 놓아야, 용암이 막은 강과 분화구에 물이 고입니다.
        // 행성 지도에서는 바다 위로 솟은 화산섬의 높이를 더합니다.
        ConeResult? cones = volcanoes is null ? null : VolcanicCones.Apply(graph, z, isOutlet, res.Receiver, rEff, u, inflow, volcanoes, cfg);
        double[] volcanicM = new double[n];
        if (cones is not null)
        {
            z = cones.Z;
            volcanicM = cones.Thickness;
            // 화산이 막은 골짜기의 호수는 화산의 나이만큼 강이 실어 온 흙으로 메웁니다.
            (z, bool[] lakeFill) = VolcanicCones.FillLakes(graph, z, isOutlet, cones, res.SedimentFlux, cfg.I("planet.seed"));
            for (int c = 0; c < n; c++)
            {
                valleyFill[c] |= lakeFill[c];
            }
        }
        else if (islandRise is not null)
        {
            z = (double[])z.Clone();
            // 화산섬이 화산 줄의 산맥 위에 겹치면 두 높이가 더해져 9 km 까지 올라갑니다. 지각은 그 무게를 버티지 못해 가라앉으므로,
            // 더한 높이의 칸 평균이 지각 세기 한계에 다가갈수록 화산이 높인 몫을 줄입니다.
            Section up = cfg.Sec("uplift");
            double limit = up.Contains("elevation_limit_m") && up.Get("elevation_limit_m") is not null ? up.F("elevation_limit_m") : double.PositiveInfinity;
            (_, double[] ground) = Relief.SubgridRelief(graph, z, res.KS, res.SCritSurface, rEff, u, ocean, cfg);
            for (int c = 0; c < n; c++)
            {
                volcanicM[c] = isOutlet[c] ? 0.0 : SupportedRise(ground[c], islandRise[c], limit);
                z[c] += volcanicM[c];
            }
        }
        bool[] volcanic = Array.ConvertAll(volcanicM, v => v > 0.0);
        // 우묵한 자리: 행성 지도에서 땅이 가라앉는 자리와 빙하기의 얼음이 긁은 자리를 낮춰 물이 고일 자리를 만듭니다
        // (물이 고이는 칸만 낮춘 채로 둠). 얼음이 덮였던 땅은 솔버 지형의 칸 평균 높이에서 잰 기온으로 가립니다.
        LakeSettings? lakeSettings = Hollows.Settings(cfg);
        BasinCauses? causes = null;
        if (sphere && lakeSettings?.LgmCoolingC is not null)
        {
            (_, double[] zMean0) = Relief.SubgridRelief(graph, z, res.KS, res.SCritSurface, rEff, u, ocean, cfg);
            double[] lat0 = Climate.LatitudeRad(graph, cfg);
            causes = new BasinCauses(res.Receiver, res.Order, u, Climate.SurfaceTemperature(lat0, zMean0, cfg), p, lat0);
        }
        BasinResult basins = Hollows.AddBasins(graph, z, isOutlet, res.SedimentFlux, cfg, causes);
        z = basins.Z;
        bool[] hollow = basins.Hollow;
        // 작은 웅덩이 메우기: 가장 깊은 곳이 lakes.min_depth_m 에 못 미치거나 넓이가 lakes.min_area_m2 에 못 미치는 웅덩이는
        // 호수로 두지 않고 흙으로 메웁니다.
        bool[] pitFilled = new bool[n];
        int nPitsFilled = 0;
        if (lakeSettings is not null && (lakeSettings.MinDepthM > 0.0 || lakeSettings.MinAreaM2 > 0.0))
        {
            (z, pitFilled, nPitsFilled, _) = Hollows.FillShallow(
                graph, z, isOutlet, lakeSettings.MinDepthM, lakeSettings.MinAreaM2, cfg.F("landscape.fill_epsilon_m"));
        }
        // 호수 물수지: 들어오는 물보다 수면에서 증발하는 물이 많은 분지는 넘치지 못합니다. 그런 호수의 칸과 마른 분지의 바닥은
        // 물길이 끝나는 칸이 됩니다 (그 아래 옛 물길은 물이 줄어 '정상상태 아님').
        LakeBalanceResult? balance = null;
        bool[] routeOutlet = isOutlet;
        int nLakesLowered = 0;
        if (lakeSettings is not null && lakeSettings.Evaporation && pet is not null)
        {
            // 물길은 뒤에서 쓸 것과 같은 규칙으로 정합니다 (고친 칸만 다시, 나머지는 솔버의 수신 셀).
            bool[] touched = new bool[n];
            for (int c = 0; c < n; c++)
            {
                touched[c] = fan[c] || dam[c] || valleyFill[c] || hollow[c] || pitFilled[c] || volcanic[c] || glacial.Carved[c];
            }
            double[] zBed = z;
            // 물 깊이가 lakes.min_depth_m 에 못 미치는 넘치지 못하는 호수는 마른 분지(소금 평지)로 셉니다. 작은 웅덩이 메우기와 같은 문턱입니다.
            // 물수지가 정한 끝 칸으로 물길을 다시 정하면, 넘친 물이 물수지가 고른 호수와 다른 호수로 가기도 합니다. 그때는 실제로 가는
            // 호수를 알려 주고 다시 풉니다.
            double[] petV = Vector(pet, n, "pet");
            var spillTo = new Dictionary<int, int>();
            for (int pass = 0; ; pass++)
            {
                balance = LakeBalance.Solve(
                    graph, z, isOutlet, rGw, p, petV, inflow,
                    outlet => RerouteReceivers(graph, zBed, outlet, res.Receiver, touched, cfg), lakeSettings.MinDepthM, spillTo);
                routeOutlet = WithSinks(isOutlet, balance.Sink);
                (long[] rcvLake, long[] orderLake) = RerouteReceivers(graph, zBed, routeOutlet, res.Receiver, touched, cfg);
                Dictionary<int, int> differ = LakeBalance.SpillTargets(balance, rcvLake, isOutlet);
                bool news = differ.Any(kv => !spillTo.TryGetValue(kv.Key, out int known) || known != kv.Value);
                if (news && pass < LakePasses)
                {
                    foreach (KeyValuePair<int, int> kv in differ)
                    {
                        spillTo[kv.Key] = kv.Value;
                    }
                    continue;
                }
                (balance, nLakesLowered) = LakeBalance.FitToInflow(graph, balance, z, rcvLake, orderLake, rGw, p, petV, inflow);
                routeOutlet = WithSinks(isOutlet, balance.Sink);
                break;
            }
        }
        // 선상지·둑·메운 흙이 쌓아 올린 두께. 흙 단계가 이 두께를 쌓인 흙(충적층)으로 봅니다.
        double[] fanRaise = new double[n];
        bool[] raised = new bool[n];
        bool anyMoved = apexes.Count > 0 || dams.Count > 0 || !ReferenceEquals(routeOutlet, isOutlet);
        for (int c = 0; c < n; c++)
        {
            fanRaise[c] = Math.Max(Math.Max(z[c] - res.Z[c] - volcanicM[c], 0.0), glacial.Till.Length > 0 ? glacial.Till[c] : 0.0)
                + (valley.Floor[c] ? valley.AlluviumM : 0.0);
            notSteady[c] |= valley.Gentle[c] || (inland is not null && inland.Basin[c] >= 0);
            raised[c] = fan[c] || dam[c] || valleyFill[c] || hollow[c] || pitFilled[c] || volcanic[c] || glacial.Carved[c];
            notSteady[c] |= dam[c] || valleyFill[c] || hollow[c] || pitFilled[c] || volcanic[c] || glacial.Carved[c];
            anyMoved |= valleyFill[c] || hollow[c] || pitFilled[c] || volcanic[c] || glacial.Carved[c];
        }
        long nRerouted = 0;
        long[] rcv;
        long[] order;
        double[] q;
        double[] aUp;
        double[] qs;
        double[] slope;
        if (anyMoved)
        {
            FieldSet rr = RerouteAfterFans(graph, z, routeOutlet, res.Receiver, raised, rEff, u, cfg, inflow);
            rcv = rr.Get<long>("receiver");
            order = rr.Get<long>("order");
            q = rr.Get<double>("discharge_m3_per_yr");
            aUp = rr.Get<double>("drainage_area_m2");
            qs = rr.Get<double>("sediment_flux_m3_per_yr");
            slope = rr.Get<double>("slope");
            for (int c = 0; c < n; c++)
            {
                bool changed = rcv[c] != res.Receiver[c];
                nRerouted += changed ? 1 : 0;
                // 솔버가 경사를 정할 때 쓴 값이 뒤에서 바뀐 칸은 솔버의 균형(정상상태)에서 벗어납니다. 물을 보낼 칸이 바뀐 칸,
                // 물을 받는 칸의 높이가 바뀐 칸(낮춘 호수 바닥이나 흙으로 메운 칸으로 흘러드는 칸), 지나는 물이나 흙의 양이
                // 1% 넘게 바뀐 칸(닫힌 호수가 물을 가둔 아래쪽 옛 물길, 선상지·둑이 물길을 돌려 물이 불어난 칸)입니다.
                notSteady[c] |= changed
                    || z[rcv[c]] != res.Z[rcv[c]]
                    || FlowChanged(q[c], res.Discharge[c])
                    || FlowChanged(qs[c], res.SedimentFlux[c]);
            }
        }
        else
        {
            rcv = res.Receiver;
            order = res.Order;
            q = res.Discharge;
            aUp = res.DrainageArea;
            qs = res.SedimentFlux;
            slope = res.Slope;
        }
        sec["fans"] = Seconds(t);
        string basinText = causes is null
            ? ""
            : $"(가라앉는 땅 {LogText.N(basins.NTectonic)}개, 얼음이 긁은 땅 {LogText.N(basins.NGlacial)}개, "
                + $"바닥이 바다 아래로 내려가지 않게 같은 비율로 얕게 누른 웅덩이 {LogText.N(basins.NSqueezed)}개)";
        string balanceText = balance is null
            ? ""
            : $", 넘치지 못하는 호수 {LogText.N(balance.NClosed)}개, 마른 분지 {LogText.N(balance.NDry)}개"
                + $"(이 가운데 물 깊이가 {lakeSettings!.MinDepthM:G} m에 못 미친 호수 {LogText.N(balance.NShallow)}개), "
                + $"호수 물수지: 웅덩이 바닥 {LogText.N(balance.NPits)}곳, 턱을 넘긴 물 {LogText.N(balance.NSpills)}번, "
                + $"합친 호수 {LogText.N(balance.NMerges)}번";
        if (cones is not null)
        {
            Say(log, $"[3단계] 화산 {cones.Placed.Count}개(처음 부피 {cones.BuiltM3 / 1e9:F1} km³ 가운데 {LogText.Pct(cones.ErodedM3 / cones.BuiltM3)} 깎임), "
                + $"화산이 덮은 칸 {LogText.N(volcanic.Count(b => b))}개, 용암 동굴 {cones.Tubes.Count}개");
        }
        Say(log, $"[3단계] 선상지 {apexes.Count}개, 흙을 쌓아 올린 칸 {LogText.N(fan.Count(b => b))}개, 산사태 둑 {dams.Count}개"
            + $"(이 가운데 흙이 다 메우지 못한 둑 {damResult.Diag["n_lakes"]}개), 흙이 메운 칸 {LogText.N(valleyFill.Count(b => b))}개, "
            + $"낮춘 칸 {LogText.N(hollow.Count(b => b))}개{basinText}, 메운 작은 웅덩이 {LogText.N(nPitsFilled)}개{balanceText}, "
            + $"물길이 바뀐 칸 {LogText.N(nRerouted)}개");

        if (zSeafloor is not null)
        {
            double[] zs = Vector(zSeafloor, n, "z_seafloor");
            z = (double[])z.Clone();
            for (int c = 0; c < n; c++)
            {
                if (ocean[c])
                {
                    if (!double.IsFinite(zs[c]))
                    {
                        throw new ArgumentException("바다 칸의 z_seafloor 에 NaN 이나 inf 가 있습니다");
                    }
                    z[c] = zs[c];
                }
            }
        }

        // --- 3단계: 기복 보정 (L0 만)
        var output = new FieldSet { ["uplift_m_per_yr"] = u };
        double[] zAir = z;
        double[]? reliefArr = null;
        if (sphere)
        {
            t = Stopwatch.GetTimestamp();
            (double[] relief, double[] zMean) = Relief.SubgridRelief(graph, z, res.KS, res.SCritSurface, rEff, u, ocean, cfg);
            output["relief_m"] = relief;
            output["z_mean_m"] = zMean;
            reliefArr = relief;
            zAir = zMean;
            sec["relief"] = Seconds(t);
        }

        // --- 최종 고도로 기온만 다시
        t = Stopwatch.GetTimestamp();
        double[] temp;
        if (temperatureSeaC is not null)
        {
            double[] tSea = Vector(temperatureSeaC, n, "temperature_sea_c");
            double lapse = cfg.F("climate.lapse_rate_c_per_m");
            temp = new double[n];
            for (int c = 0; c < n; c++)
            {
                temp[c] = tSea[c] - (lapse * Math.Max(zAir[c], 0.0));
            }
        }
        else
        {
            double[] lat = Climate.LatitudeRad(graph, cfg, sphere ? null : latDeg);
            temp = Climate.SurfaceTemperature(lat, zAir, cfg);
        }
        sec["climate_final"] = Seconds(t);

        // --- 4단계: 물
        t = Stopwatch.GetTimestamp();
        double[]? zr = null;
        if (sphere)
        {
            // L0 칸은 골짜기 창보다 커서 칸 안의 능선 높이 z + 기복을 '골짜기 가장자리'로 씁니다.
            zr = new double[n];
            for (int c = 0; c < n; c++)
            {
                zr[c] = z[c] + reliefArr![c];
            }
        }
        FieldSet wb = Water.WaterBodies(graph, z, rcv, order, q, ocean, cfg, valleyZ: zr, closedLevel: balance?.Level);
        sec["water"] = Seconds(t);

        // --- 지표 암석 (화산이 덮은 칸은 맨 위에 화산암 층이 하나 더 있음)
        t = Stopwatch.GetTimestamp();
        double[] sCritSurface = res.SCritSurface;
        if (cones is not null)
        {
            columns = VolcanicCones.WithLava(columns, cones, z);
            sCritSurface = (double[])res.SCritSurface.Clone();
            for (int c = 0; c < n; c++)
            {
                sCritSurface[c] = volcanic[c] ? Rocks.SCrit[Rocks.Volcanic] : sCritSurface[c];
            }
        }
        byte[] rock = Model.SurfaceRock(columns, z);
        sec["surface_rock"] = Seconds(t);

        // --- 석회암 땅에서 땅속으로 사라지는 개울 (히어로 유역만): 지하수면보다 높이 떠 있는 작은 개울은 물을 잃고, 그 물은
        //     큰 강가에서 다시 솟습니다. 유량이 바뀌므로 강·호수를 다시 정합니다. 지형은 그대로라 물이 준 골짜기는 마른 골짜기로 남습니다.
        //     사라진 물은 아래층 동굴을 타고 샘까지 가야 합니다(굽기가 그 길에 통로를 둡니다). 그래서 흙·지하수면·동굴 층을 만든 뒤
        //     샘까지 갈 수 없는 칸(KarstStreams.DrainsToSpring 이 거짓)에서 개울이 사라졌으면, 그런 칸을 모두 막고 네 계산을 다시
        //     합니다. 막는 칸은 늘기만 하므로 끝나지만, KarstStreams.MaxCaveRounds 번에서 멈춥니다.
        double[] qSolver = q;
        FieldSet wbSolver = wb;
        double[]? made = null;
        if (!sphere)
        {
            made = new double[n];
            for (int c = 0; c < n; c++)
            {
                made[c] = (graph.Area[c] * rEff[c]) + (inflow is null ? 0.0 : inflow[c]);
            }
        }
        bool[]? noSink = null;
        int nKept = 0;
        int caveRounds = 0;
        int[] stray = [];
        double secKarst = 0.0;
        double secSoil = 0.0;
        double secGw = 0.0;
        double secCaves = 0.0;
        KarstStreamResult? karst;
        FieldSet soil;
        bool[] isLake;
        bool[] isRiver;
        double[] zGw;
        double[] zGwLower;
        double[] baseLevel;
        OrderedDictionary<string, object?> gwDiag;
        FieldSet caves;
        while (true)
        {
            caveRounds++;
            t = Stopwatch.GetTimestamp();
            karst = null;
            stray = [];
            q = qSolver;
            wb = wbSolver;
            if (made is not null)
            {
                karst = KarstStreams.Apply(
                    graph, z, rcv, order, made, qSolver, wbSolver.Get<bool>("is_river"), wbSolver.Get<bool>("is_lake"), ocean,
                    wbSolver.Get<double>("water_level_m"), rock, u, columns, cfg, noSink);
                if (karst is not null)
                {
                    q = karst.Discharge;
                    wb = Water.WaterBodies(graph, z, rcv, order, q, ocean, cfg, valleyZ: zr, closedLevel: balance?.Level);
                }
            }
            secKarst += Seconds(t);

            // --- 흙과 충적층
            t = Stopwatch.GetTimestamp();
            soil = Soil.SoilAndAlluvium(z, slope, sCritSurface, u, temp, p, q, qs, fanRaise, rock, cfg, ocean, graph);
            secSoil += Seconds(t);

            // --- 지하수면
            t = Stopwatch.GetTimestamp();
            isLake = wb.Get<bool>("is_lake");
            isRiver = wb.Get<bool>("is_river");
            bool[] isWater = new bool[n];
            for (int c = 0; c < n; c++)
            {
                isWater[c] = ocean[c] || isLake[c] || isRiver[c];
            }
            (zGw, zGwLower, baseLevel, gwDiag) = Groundwater.WaterTable(
                graph, z, wb.Get<double>("water_level_m"), isWater, rock, slope, rGw, aUp, columns, cfg, isOcean: ocean,
                karstBase: karst?.Big);
            secGw += Seconds(t);

            // --- 동굴 층 (녹는 암석 안의 물 높이인 아래 지하수면에 맞춤)
            t = Stopwatch.GetTimestamp();
            // 위층 높이 = 기준 물의 수면 + k·Δ (Caves.LevelGap), 골짜기 깊이까지만. 히어로에서는 수면(baseLevel)을 가장 가까운 큰 물(karst.Big)에서
            // 가져오므로, 골짜기 깊이도 같은 큰 물의 값을 씁니다. 필드 valley_depth_m 은 가장 가까운 강(크기와 상관없음)의
            // 값이라, 그대로 쓰면 수면과 골짜기 깊이가 서로 다른 강에서 와서 '마른 옛 강 높이'가 가까운 개울보다 낮아집니다.
            double[] valleyDepth = wb.Get<double>("valley_depth_m");
            double[]? bigDist = null;
            if (karst?.Big is bool[] bigWater && Array.IndexOf(bigWater, true) >= 0)
            {
                (bigDist, _, valleyDepth) = Distance.NearestSourceValues(graph, bigWater, valleyDepth);
            }
            caves = Caves.CaveLevels(graph, z, zGwLower, baseLevel, valleyDepth, u, bigDist, columns, cfg);
            secCaves += Seconds(t);

            if (karst is null)
            {
                break;
            }
            // --- 사라지는 자리마다 아래층 동굴로 샘까지 갈 수 있는지 (굽기와 같은 판단). 길은 지표에서 300 m 보다 깊어
            //     굽지 않는 석회암도 지날 수 있습니다(Caves.RouteLevel0).
            t = Stopwatch.GetTimestamp();
            double[] level0 = caves.Get<double>("cave_level_0_m");
            double[] route0 = Caves.RouteLevel0(level0, zGwLower, z, columns, cfg.F("groundwater.max_depth_m"));
            bool[] drains = KarstStreams.DrainsToSpring(graph, level0, route0, z, isWater, wb.Get<double>("water_level_m"));
            stray = KarstStreams.WithoutSpring(karst.Exchange, drains);
            secKarst += Seconds(t);
            if (stray.Length == 0 || caveRounds >= KarstStreams.MaxCaveRounds)
            {
                break;
            }
            // 샘까지 갈 수 없는 칸을 모두 막습니다. 막은 개울은 아래로 흘러 샘까지 닿는 첫 떠 있는 칸에서 사라집니다.
            noSink ??= new bool[n];
            for (int c = 0; c < n; c++)
            {
                noSink[c] |= !drains[c];
            }
            nKept += stray.Length;
        }
        if (karst is not null)
        {
            for (int c = 0; c < n; c++)
            {
                // 솔버가 쓴 물의 양에서 벗어난 칸 (사라진 아래쪽의 마른 골짜기, 솟은 아래쪽의 불어난 강).
                notSteady[c] |= FlowChanged(karst.Discharge[c], qSolver[c]);
            }
        }
        sec["karst_streams"] = secKarst;
        sec["soil"] = secSoil;
        sec["groundwater"] = secGw;
        sec["caves"] = secCaves;

        t = Stopwatch.GetTimestamp();
        List<long[]> rivers = Network.RiverSegments(rcv, order, isRiver);
        sec["rivers"] = Seconds(t);
        sec["total"] = Seconds(tAll);

        output["z_m"] = z;
        output["receiver"] = rcv;
        output["drainage_area_m2"] = aUp;
        if (res.HillArea is not null)
        {
            output["hillslope_area_m2"] = res.HillArea;
        }
        output["discharge_m3_per_yr"] = q;
        output["sediment_flux_m3_per_yr"] = qs;
        output["slope"] = slope;
        output["k_s"] = res.KS;
        output["s_crit"] = sCritSurface;
        output["not_steady"] = notSteady;
        output["fan"] = fan;
        output["dam"] = dam;
        if (volcanoes is not null || islandRise is not null)
        {
            output["volcano_rise_m"] = volcanicM;
        }
        output["temperature_c"] = temp;
        output["biome"] = Biomes.Classify(temp, p, ocean, cfg);
        if (causes is not null)
        {
            output["glaciated"] = basins.Ice;
        }
        else if (glacial.Diag["applied"] is true)
        {
            output["glaciated"] = glacial.Ice;
        }
        output.Update(wb);
        if (balance is not null)
        {
            output["lake_closed"] = balance.Closed;
        }
        if (karst is not null)
        {
            output["karst_exchange_m3_per_yr"] = karst.Exchange;
        }
        output["surface_rock"] = rock;
        output.Update(soil);
        output["water_table_m"] = zGw;
        output["water_table_lower_m"] = zGwLower;
        output.Update(caves);
        output.Set2D("strata_bottom_m", columns.Bottom, columns.NLayers);
        output.Set2D("strata_rock", columns.Rock, columns.NLayers + 1);
        Fields.CheckFields(output.Names);

        var caveCells = new OrderedDictionary<string, object?>();
        foreach (KeyValuePair<string, Array> kv in caves)
        {
            if (kv.Key.StartsWith("cave_l", StringComparison.Ordinal))
            {
                caveCells[kv.Key] = (long)((double[])kv.Value).Count(double.IsFinite);
            }
        }
        double zLandMax = double.NegativeInfinity;
        bool anyLand = false;
        for (int c = 0; c < n; c++)
        {
            if (!ocean[c])
            {
                anyLand = true;
                zLandMax = Math.Max(zLandMax, z[c]);
            }
        }
        var solverDiag = new OrderedDictionary<string, object?>(sd) { ["history"] = res.History.Cast<object?>().ToList() };
        var cavesDiag = new OrderedDictionary<string, object?>(caveCells)
        {
            ["n_entrance_cells"] = (long)caves.Get<byte>("cave_entrance").Count(b => b > 0),
        };
        var diag = new OrderedDictionary<string, object?>
        {
            ["seconds"] = sec,
            ["solver"] = solverDiag,
            ["fans"] = new OrderedDictionary<string, object?>
            {
                ["n_apexes"] = (long)apexes.Count,
                ["n_raised"] = (long)fan.Count(b => b),
                ["n_rerouted"] = nRerouted,
            },
            ["valley_floor"] = valley.Diag,
            ["glacial_valleys"] = glacial.Diag,
            ["dams"] = new OrderedDictionary<string, object?>(damResult.Diag)
            {
                ["n_raised"] = (long)dam.Count(b => b),
                ["sites"] = dams,
            },
            ["volcanoes"] = VolcanicCones.Describe(cones),
            ["hollows"] = new OrderedDictionary<string, object?>
            {
                ["n_lowered"] = (long)hollow.Count(b => b),
                ["n_lowered_subsiding"] = (long)basins.NTectonic,
                ["n_lowered_ice_scoured"] = (long)basins.NGlacial,
                ["n_shallow_pits_filled"] = (long)nPitsFilled,
                ["n_shallow_cells_filled"] = (long)pitFilled.Count(b => b),
                ["n_open_lakes"] = balance is null ? null : (long)balance.NOpen,
                ["n_closed_lakes"] = balance is null ? null : (long)balance.NClosed,
                ["n_dry_basins"] = balance is null ? null : (long)balance.NDry,
                ["n_closed_lake_cells"] = balance is null ? null : (long)balance.Closed.Count(b => b),
                ["n_basins_squeezed"] = (long)basins.NSqueezed,
                ["n_closed_lakes_too_shallow"] = balance is null ? null : (long)balance.NShallow,
                ["n_lake_pits"] = balance is null ? null : (long)balance.NPits,
                ["n_lake_spills"] = balance is null ? null : (long)balance.NSpills,
                ["n_lake_merges"] = balance is null ? null : (long)balance.NMerges,
                ["n_lakes_lowered_to_inflow"] = balance is null ? null : (long)nLakesLowered,
                ["lake_balance_residual"] = balance is null ? null : LakeBalance.Residual(balance),
            },
            ["water"] = new OrderedDictionary<string, object?>
            {
                ["n_river_cells"] = (long)isRiver.Count(b => b),
                ["n_lake_cells"] = (long)isLake.Count(b => b),
                ["n_river_segments"] = (long)rivers.Count,
            },
            ["groundwater"] = gwDiag,
            ["karst_streams"] = new OrderedDictionary<string, object?>
            {
                ["n_sinks"] = karst is null ? 0L : (long)karst.NSinks,
                ["n_springs"] = karst is null ? 0L : (long)karst.NSprings,
                ["lost_m3_per_yr"] = karst is null ? 0.0 : karst.LostM3PerYr,
                ["risen_m3_per_yr"] = karst is null ? 0.0 : karst.RisenM3PerYr,
                ["n_kept_without_spring"] = (long)nKept,
                ["n_without_spring"] = (long)stray.Length,
                ["cave_rounds"] = (long)caveRounds,
                ["n_loops_cut"] = karst is null ? 0L : (long)karst.NLoopsCut,
            },
            ["caves"] = cavesDiag,
            ["z_land_max_m"] = anyLand ? zLandMax : double.NaN,
        };
        string caveText = string.Join("·", caveCells.Select((kv, k) => $"{LogText.CaveLevel(k)} {LogText.N((long)kv.Value!)}칸"));
        string keptText = (nKept > 0 ? $", 동굴로 샘까지 물이 빠지지 않아 개울을 사라지게 하지 않은 자리 {LogText.N(nKept)}곳" : "")
            + (stray.Length > 0
                ? $", 동굴 층을 {KarstStreams.MaxCaveRounds}번 만들어도 샘까지 물이 빠지지 않는 자리 {LogText.N(stray.Length)}곳"
                : "");
        string karstText = karst is null
            ? (nKept > 0 ? $"땅속으로 사라지는 개울 0곳({keptText[2..]}), " : "")
            : $"땅속으로 사라지는 개울 {LogText.N(karst.NSinks)}곳(모두 {karst.LostM3PerYr / Constants.SecondsPerYear:F1} m³/s, 다시 솟는 샘 {LogText.N(karst.NSprings)}곳"
                + keptText + "), ";
        Say(log, $"[4단계] 강 칸 {LogText.N(isRiver.Count(b => b))}개(강 구간 {LogText.N(rivers.Count)}개), 호수 칸 {LogText.N(isLake.Count(b => b))}개, "
            + $"{karstText}동굴 {caveText}, 2~4단계 {(double)sec["total"]!:F2} s");
        return new StageResult(output, rivers, apexes, res, diag, columns);
    }

    /// <summary>
    /// L0 에서 쓰는 설정 (l0_config): landscape.deposition_g_l0 가 있으면 deposition_g 를 그 값으로 바꿉니다. 그 키가 없거나
    /// 비어 있으면, 또는 landscape 절이 없으면 받은 설정을 그대로 돌려줍니다. 점수표(Scorecard.Build)는 히어로만 셀 때도 이 함수를
    /// 부르므로, 합격선만 담은 작은 설정에서도 멈추면 안 됩니다. 두 번 거쳐도 결과는 같습니다. 행성 점수표의 설정은
    /// GeneratePlanet 에서 한 번, Scorecard.Build 에서 또 한 번 이 함수를 거칩니다.
    /// </summary>
    public static Config L0Config(Config cfg)
    {
        if (!cfg.Contains("landscape") || !cfg.Sec("landscape").Contains("deposition_g_l0"))
        {
            return cfg;
        }
        object? g = cfg.Sec("landscape").Get("deposition_g_l0");
        if (g is null)
        {
            return cfg;
        }
        return cfg.WithOverrides([new("landscape.deposition_g", cfg.F("landscape.deposition_g_l0"))]);
    }

    /// <summary>
    /// 평균 높이 ground 인 땅에 화산이 rise 를 더 쌓을 때 실제로 높아지는 양 [m]. 합 h 를 h ÷ (1 + (h ÷ limit)⁴)^¼ 로 눌러 limit 를 넘지 않게 합니다.
    /// 예: limit 5,500 m 에서 3,000 m 땅에 6,000 m 를 쌓으면 합 9,000 m 가 약 5,320 m 로 눌려, 2,320 m 만 높아집니다.
    /// 1,000 m 땅에 2,000 m 를 쌓으면 합 3,000 m 가 약 2,940 m 로 거의 그대로입니다.
    /// </summary>
    public static double SupportedRise(double ground, double rise, double limit)
    {
        double h = ground + rise;
        if (rise <= 0.0 || h <= 0.0 || double.IsPositiveInfinity(limit))
        {
            return Math.Max(rise, 0.0);
        }
        double q = h / limit;
        double held = h / Math.Sqrt(Math.Sqrt(1.0 + (q * q * q * q)));
        return NpMath.Clip(held - ground, 0.0, rise);
    }

    /// <summary>지각 세기 한계로 줄인 융기 (strength_limited_uplift). 반환: (U', 첫 풀이 지형 또는 null, 진단).</summary>
    public static (double[] Uplift, double[]? ZStart, InlandBasinPlan? Inland, OrderedDictionary<string, object?> Diag) StrengthLimitedUplift(
        CellGraph graph, bool[] ocean, FieldSet fields, LayerColumns columns, Config cfg, Action<string>? log = null)
    {
        double[] u = fields.GetFloat64("uplift_m_per_yr");
        Section up = cfg.Sec("uplift");
        if (!up.Contains("elevation_limit_m") || up.Get("elevation_limit_m") is null)
        {
            return (u, null, null, new OrderedDictionary<string, object?> { ["applied"] = false });
        }
        double zLim = up.F("elevation_limit_m");
        double power = up.Contains("elevation_limit_power") ? up.F("elevation_limit_power") : 4.0;
        long t = Stopwatch.GetTimestamp();
        double[] reff = fields.GetFloat64("runoff_eff_m_per_yr");
        SolverResult res = Solver.SolveSteadyState(
            graph, ocean, [0.0], u, reff, columns, cfg, maxIter: SolverMaxIter(cfg, "planet"));
        (_, double[] zMean) = Relief.SubgridRelief(graph, res.Z, res.KS, res.SCritSurface, reff, u, ocean, cfg);
        // 산이 생긴 뒤의 기후: 1단계는 땅의 높이를 모르므로, 첫 풀이의 높이로 기온과 비를 다시 정합니다. 산맥 너머가 마르고 높은 땅이 차가워집니다.
        // 비가 줄어든 땅은 강이 덜 깎아 첫 풀이보다 높아집니다. 강 경사는 유출의 θ 제곱에 반비례하므로, 그만큼 높아진 값으로 한계를 겁니다.
        double[] zLimited = zMean;
        if (Moisture.Settings(cfg) is not null)
        {
            fields.Update(Climate.GenerateClimate(graph, cfg, z: Array.ConvertAll(zMean, v => Math.Max(v, 0.0)), ocean: ocean));
            double theta = cfg.F("landscape.theta");
            double[] drier = fields.GetFloat64("runoff_eff_m_per_yr");
            zLimited = new double[u.Length];
            for (int c = 0; c < zLimited.Length; c++)
            {
                zLimited[c] = zMean[c] * Math.Max(NpMath.Power(reff[c] / drier[c], theta), 1.0);
            }
        }
        double b = cfg.F("uplift.craton_erosion_m_per_myr") * 1e-6;
        int n = u.Length;
        double[] u2 = new double[n];
        long reduced = 0;
        double zMax = double.NegativeInfinity;
        bool anyLand = false;
        for (int c = 0; c < n; c++)
        {
            double taper = Numerics.NpMath.Clip(1.0 - Numerics.NpMath.Power(Math.Max(zLimited[c], 0.0) / zLim, power), 0.0, 1.0);
            u2[c] = u[c] > 0.0 ? Math.Max(u[c] * taper, Math.Min(u[c], b)) : u[c];
            if (!ocean[c])
            {
                anyLand = true;
                zMax = Math.Max(zMax, zMean[c]);
                reduced += u2[c] < u[c] ? 1 : 0;
            }
        }
        var diag = new OrderedDictionary<string, object?>
        {
            ["applied"] = true,
            ["elevation_limit_m"] = zLim,
            ["first_pass_iterations"] = (long)res.Iterations,
            ["first_pass_converged"] = res.Converged,
            ["first_pass_solver"] = res.Diag(),
            ["first_pass_history"] = res.History.Cast<object?>().ToList(),
            ["first_pass_z_mean_max_m"] = anyLand ? zMax : 0.0,
            ["reduced_cells"] = reduced,
            ["seconds"] = Seconds(t),
        };
        // 첫 풀이가 반복 상한에 닿아 멈추면, 융기를 줄일 칸을 덜 풀렸을 수 있는 지형으로 고른 셈입니다. 최종 풀이의 수렴과 따로 알립니다
        // (스튜디오 progress.py 의 WARNINGS 가 '첫 풀이 … 수렴 못 함' 을 읽습니다).
        string firstPass = res.Converged
            ? $"첫 풀이 반복 {res.Iterations}번, 수렴함"
            : $"첫 풀이 반복 {res.Iterations}번, 반복 상한까지 수렴 못 함";
        Say(log, $"[2단계] 지각 세기 한계 {zLim:F0} m: {firstPass}, 첫 풀이의 평균 지표 최고 {(double)diag["first_pass_z_mean_max_m"]!:F0} m, "
            + $"융기를 줄인 칸 {LogText.N(reduced)}개, {(double)diag["seconds"]!:F1} s");
        InlandBasinPlan? inland = InlandBasins.Find(
            graph, res, ocean, u, fields.GetFloat64("runoff_m_per_yr"), fields.GetFloat64("precip_m_per_yr"), fields.GetFloat64("pet_m_per_yr"), cfg);
        double[] zStart = res.Z;
        if (inland is not null)
        {
            Say(log, $"[2단계] 바다의 침식이 닿지 않은 마른 땅: 닫힌 분지 후보 {LogText.N(inland.Count)}곳, 넓이 {LogText.N((long)Math.Round(inland.AreaM2 / 1.0e6))} km²");
            diag["inland_basins"] = new OrderedDictionary<string, object?> { ["n_planned"] = (long)inland.Count, ["area_planned_m2"] = inland.AreaM2 };
        }
        return (u2, zStart, inland, diag);
    }

    /// <summary>행성 하나를 1~4단계로 만듭니다 (generate_planet). 진행 기록은 표준 출력.</summary>
    public static PlanetState GeneratePlanet(Config cfg) => GeneratePlanet(cfg, Console.WriteLine);

    /// <summary>행성 하나를 1~4단계로 만듭니다 (generate_planet, `gaia planet`).</summary>
    public static PlanetState GeneratePlanet(Config cfg, Action<string>? log)
    {
        long tAll = Stopwatch.GetTimestamp();
        int threads = ApplyThreads(cfg);
        double r = cfg.F("planet.radius_m");
        int nC = (int)cfg.I("profile.grid.coarse_n_per_face");
        int nL0 = (int)cfg.I("profile.grid.l0_n_per_face");
        var sec = new OrderedDictionary<string, object?>();

        long t = Stopwatch.GetTimestamp();
        CellGraph coarse = Graph.SphereGraph(nC, r);
        (FieldSet coarseFields, OrderedDictionary<string, object?> coarseInfo) = Materials.BuildMaterials(coarse, cfg);
        sec["materials_coarse"] = Seconds(t);
        Say(log, $"[1단계] 거친 격자 면당 {nC} × {nC}칸: 바다 {LogText.Pct((double)coarseInfo["ocean_fraction"]!)}, {(double)sec["materials_coarse"]!:F2} s");

        t = Stopwatch.GetTimestamp();
        CellGraph l0 = Graph.SphereGraph(nL0, r, cfg.F("landscape.jitter"), cfg.I("planet.seed"));
        (FieldSet fields, OrderedDictionary<string, object?> info) = Materials.TransferMaterials(coarse, coarseFields, coarseInfo, l0, cfg);
        sec["transfer"] = Seconds(t);
        Say(log, $"[1단계] L0 면당 {nL0} × {nL0}칸 (모두 {LogText.N(l0.NCells)}칸): 바다 {LogText.Pct((double)info["ocean_fraction"]!)}, "
            + $"해수면 {(double)info["sea_level_m"]!:F0} m, {(double)sec["transfer"]!:F2} s");

        t = Stopwatch.GetTimestamp();
        (FieldSet geoFields, LayerColumns columns, OrderedDictionary<string, object?> geoDiag) =
            Model.GenerateGeology(fields, cfg, l0.Unit(), graph: l0);
        fields.Update(geoFields);
        // 지각 세기 한계(2단계)가 uplift_m_per_yr 를 줄인 값으로 바꾸기 전에, 판이 준 융기를 따로 남깁니다. 지질 기둥의 습곡 변위가
        // 이 값으로 정해졌으므로, 히어로도 이 값으로 같은 지층을 다시 만듭니다(Refine.HeroColumns).
        fields["uplift_tectonic_m_per_yr"] = (double[])fields.GetFloat64("uplift_m_per_yr").Clone();
        sec["geology"] = Seconds(t);
        string[] templateNames = ["탄산염 탁상지", "습곡충상대", "기반암 + 화산호"];
        string counts = string.Join(", ", ((List<object?>)geoDiag["template_counts"]!).Select((v, k) =>
            $"{(k < templateNames.Length ? templateNames[k] : $"{k}번")} {LogText.N(Convert.ToInt64(v, CultureInfo.InvariantCulture))}"));
        Say(log, $"[1단계] 지질 템플릿 칸 수: {counts}, {(double)sec["geology"]!:F2} s");

        byte[] nVolcano = fields.Get<byte>("volcano_count");
        byte[] kVolcano = fields.Get<byte>("volcano_kind");
        long OfKind(byte kind) => nVolcano.Where((_, c) => kVolcano[c] == kind).Sum(v => (long)v);
        // 바다 지각인데 물 위로 나온 칸이 화산섬입니다 (열점이 올렸거나 화산 줄의 두꺼운 지각이 떠오름).
        byte[] crustOf = fields.Get<byte>("crust_type");
        double[] height = (double[])info["bathymetry_m"]!;
        long islandCells = fields.Get<bool>("is_ocean").Where((sea, c) => !sea && crustOf[c] == 0 && height[c] > 0.0).LongCount();
        Say(log, $"[1단계] 화산: 화산호 {LogText.N(OfKind(Volcanoes.KindArc))}개, 열곡 {LogText.N(OfKind(Volcanoes.KindRift))}개, "
            + $"열점 {LogText.N(OfKind(Volcanoes.KindHotspot))}개, 화산섬 {LogText.N(islandCells)}칸, "
            + $"칸보다 작은 화산섬 {LogText.N(fields.Get<byte>("islet_count").Sum(v => (long)v))}개");

        // 용암이 덮은 땅: 솔버에는 화산암으로 주고, 용암층의 바닥은 솔버가 끝난 뒤 그 지표에서 잽니다.
        t = Stopwatch.GetTimestamp();
        (double[] ThicknessM, List<LavaProvince> Provinces)? lava = LavaFields.Place(l0, fields, cfg);
        LayerColumns solverColumns = lava is null ? columns : LavaFields.ForSolver(columns, lava.Value.ThicknessM);
        if (lava is not null)
        {
            sec["lava"] = Seconds(t);
            double covered = 0.0;
            for (int c = 0; c < l0.NCells; c++)
            {
                covered += lava.Value.ThicknessM[c] > 0.0 ? l0.Area[c] : 0.0;
            }
            Say(log, $"[1단계] 용암이 덮은 땅 {LogText.N((long)(covered / 1.0e6))} km², 이 가운데 용암 대지 {lava.Value.Provinces.Count}곳 "
                + $"{LogText.N((long)(lava.Value.Provinces.Sum(v => v.KeptM2) / 1.0e6))} km², {(double)sec["lava"]!:F2} s");
        }

        bool[] ocean = fields.Get<bool>("is_ocean");
        Config cfgL0 = L0Config(cfg);
        t = Stopwatch.GetTimestamp();
        (double[] uplift, double[]? zStart, InlandBasinPlan? inland, OrderedDictionary<string, object?> limitDiag) =
            StrengthLimitedUplift(l0, ocean, fields, solverColumns, cfgL0, log);
        sec["strength_limit"] = Seconds(t);
        t = Stopwatch.GetTimestamp();
        StageResult st = RunStages2To4(
            l0, ocean, [0.0], uplift, fields.GetFloat64("runoff_eff_m_per_yr"), fields.GetFloat64("precip_m_per_yr"),
            solverColumns, cfgL0, zInit: zStart, log: log, runoff: fields.GetFloat64("runoff_m_per_yr"), isOcean: ocean,
            zSeafloor: (double[])info["bathymetry_m"]!, maxIter: SolverMaxIter(cfg, "planet"),
            pet: fields.GetFloat64("pet_m_per_yr"), islandRise: fields.Contains("volcano_rise_m") ? fields.GetFloat64("volcano_rise_m") : null,
            inland: inland);
        fields.Update(st.Fields);
        if (lava is not null)
        {
            double[] zNow = fields.GetFloat64("z_m");
            double[] lavaBase = new double[l0.NCells];
            for (int c = 0; c < lavaBase.Length; c++)
            {
                lavaBase[c] = zNow[c] - lava.Value.ThicknessM[c];
            }
            columns = LavaFields.WithLava(columns, lavaBase);
            fields[LavaFields.BaseField] = lavaBase;
            fields[LavaFields.ThicknessField] = Array.ConvertAll(lava.Value.ThicknessM, v => Math.Max(v, 0.0));
            fields.Set2D("strata_bottom_m", columns.Bottom, columns.NLayers);
            fields.Set2D("strata_rock", columns.Rock, columns.NLayers + 1);
            fields["surface_rock"] = Model.SurfaceRock(columns, zNow);
            st.Diag["lava_provinces"] = lava.Value.Provinces.Select(v => (object?)new OrderedDictionary<string, object?>
            {
                ["unit"] = v.Unit.Cast<object?>().ToList(),
                ["age_myr"] = v.AgeYr / 1.0e6,
                ["area_m2"] = v.AreaM2,
                ["kept_m2"] = v.KeptM2,
            }).ToList();
        }
        st.Diag["strength_limit"] = limitDiag;
        sec["stages"] = Seconds(t);
        // 큰 강 앞바다 메우기: 강이 실어 온 토사의 양은 솔버가 풀어야 알 수 있으므로 여기서 합니다. 육지는 바뀌지 않습니다.
        t = Stopwatch.GetTimestamp();
        double[]? fill = RiverShelf.Fill(
            l0, fields.GetFloat64("z_m"), ocean, fields.Get<long>("receiver"), fields.GetFloat64("sediment_flux_m3_per_yr"), cfgL0);
        if (fill is not null)
        {
            double[] zSea = (double[])fields.GetFloat64("z_m").Clone();
            double filled = 0.0;
            double seaArea = 0.0;
            for (int c = 0; c < zSea.Length; c++)
            {
                zSea[c] += fill[c];
                filled += fill[c] * l0.Area[c];
                seaArea += ocean[c] ? l0.Area[c] : 0.0;
            }
            // 메운 칸의 땅속: 바다 밑에 쌓인 토사를 충적층 한 층으로 얹고 지표 암석을 다시 정합니다.
            columns = columns.WithCover(Rocks.Alluvium, Array.ConvertAll(fill, v => v > RiverShelf.MinCoverM), fields.GetFloat64("z_m"));
            fields.Set2D("strata_bottom_m", columns.Bottom, columns.NLayers);
            fields.Set2D("strata_rock", columns.Rock, columns.NLayers + 1);
            fields["surface_rock"] = Model.SurfaceRock(columns, zSea);
            fields["z_m"] = zSea;
            fields["z_mean_m"] = fields.GetFloat64("z_mean_m").Select((v, c) => v + fill[c]).ToArray();
            st.Diag["river_shelf"] = new OrderedDictionary<string, object?> { ["filled_m3"] = filled, ["mean_rise_m"] = filled / seaArea };
            sec["river_shelf"] = Seconds(t);
            Say(log, $"[행성] 강 앞바다 메우기: 토사가 높인 바다 밑 {LogText.N((long)(filled / 1.0e9))} km³ (바다 전체로 펴면 {filled / seaArea:F1} m), {(double)sec["river_shelf"]!:F2} s");
        }
        fields["sea_fill_m"] = fill ?? new double[l0.NCells];
        // 광상 가능성 값: 판과 물길이 다 정해진 뒤에 셈합니다. 판의 값(화산호까지 거리 등)이 있어야 하므로 행성 단계에만 있습니다.
        fields.Update(Prospects.Compute(l0, fields, cfgL0));
        // 바다 필드: 바다와 물길, 기온이 다 정해진 뒤에 셈합니다. 구면 격자에서 방향을 재므로 행성 단계에만 있습니다.
        t = Stopwatch.GetTimestamp();
        fields.Update(SeaFields.Compute(l0, fields, cfgL0));
        if (CoastForms.Compute(l0, fields, cfgL0) is FieldSet coastForms)
        {
            fields.Update(coastForms);
            byte[] form = coastForms.Get<byte>("coast_form");
            int total = form.Count(v => v != CoastForms.None);
            string Share(byte kind) => LogText.Pct(form.Count(v => v == kind) / (double)Math.Max(total, 1));
            Say(log, $"[행성] 해안 {LogText.N(total)}칸: 절벽 {Share(CoastForms.Cliff)}, 낮은 해안 {Share(CoastForms.Low)}, "
                + $"물에 잠긴 골짜기 {Share(CoastForms.DrownedValley)}, 피오르 {Share(CoastForms.Fjord)}, 삼각주 {LogText.N(form.Count(v => v == CoastForms.Delta))}칸");
        }
        sec["sea"] = Seconds(t);
        Fields.CheckFields(fields.Names);

        t = Stopwatch.GetTimestamp();
        var sd = (OrderedDictionary<string, object?>)st.Diag["solver"]!;
        var planetDiag = new Dictionary<string, object?> { ["converged"] = sd["converged"], ["iterations"] = sd["iterations"] };
        if (limitDiag.TryGetValue("first_pass_converged", out object? fpc))
        {
            planetDiag["first_pass_converged"] = fpc;
            planetDiag["first_pass_iterations"] = limitDiag["first_pass_iterations"];
        }
        // 점수표의 법칙 검사(law_consistency)는 솔버가 푼 설정으로 다시 계산해야 맞습니다. L0 은 cfgL0
        // (landscape.deposition_g 를 deposition_g_l0 으로 바꾼 설정)로 풀었으므로 같은 설정을 넘깁니다.
        OrderedDictionary<string, object?> card = Score(
            cfgL0, planetFields: fields, planetGraph: l0,
            diag: new Dictionary<string, IReadOnlyDictionary<string, object?>> { ["planet"] = planetDiag });
        sec["scorecard"] = Seconds(t);
        sec["total"] = Seconds(tAll);
        OrderedDictionary<string, object?> summary = ScorecardSummary(card);
        Say(log, $"[점수표] 항목 {summary["n_items"]}개 가운데 합격·불합격을 가리는 것 {summary["n_judged"]}개, {ScorecardLogText(summary)}");
        Say(log, $"[행성] 끝: {(double)sec["total"]!:F2} s");

        object? plateInfo = coarseInfo.TryGetValue("plates", out object? pi) ? pi : new OrderedDictionary<string, object?>();
        var outInfo = new OrderedDictionary<string, object?>(info)
        {
            ["coarse"] = new OrderedDictionary<string, object?>
            {
                ["n_per_face"] = (long)nC,
                ["sea_level_m"] = coarseInfo["sea_level_m"],
                ["ocean_fraction"] = coarseInfo["ocean_fraction"],
                ["continental_fraction"] = coarseInfo["continental_fraction"],
            },
            ["plates"] = plateInfo,
            ["fragments"] = coarseInfo["fragments"],
            ["n_per_face"] = (long)nL0,
        };
        var secAll = new OrderedDictionary<string, object?>(sec) { ["stages_detail"] = st.Diag["seconds"] };
        var stages = new OrderedDictionary<string, object?>();
        foreach (KeyValuePair<string, object?> kv in st.Diag)
        {
            if (kv.Key is not "seconds" and not "solver")
            {
                stages[kv.Key] = kv.Value;
            }
        }
        var diag = new OrderedDictionary<string, object?>
        {
            ["seconds"] = secAll,
            ["solver"] = sd,
            ["geology"] = geoDiag,
            ["stages"] = stages,
            ["scorecard"] = card,
            ["scorecard_summary"] = summary,
            ["threads"] = (long)threads,
            ["n_river_segments"] = (long)st.Rivers.Count,
        };
        return new PlanetState(l0, fields, columns, outInfo, diag);
    }

    /// <summary>Python 의 문자열 목록 repr ['a', 'b'].</summary>
    internal static string PyListRepr(IEnumerable<object?> items) =>
        "[" + string.Join(", ", items.Select(i => $"'{i}'")) + "]";

    /// <summary>히어로 유역(L2)을 만듭니다 (generate_hero). 진행 기록은 표준 출력.</summary>
    public static HeroState GenerateHero(Config cfg, PlanetState? planet = null) => GenerateHero(cfg, planet, Console.WriteLine);

    /// <summary>
    /// 히어로 유역(L2)을 만듭니다 (generate_hero, `gaia hero`). planet 이 있으면 find_hero → refine_hero, null 이면 flat_hero.
    /// </summary>
    public static HeroState GenerateHero(Config cfg, PlanetState? planet, Action<string>? log)
    {
        ApplyThreads(cfg);
        if (planet is null)
        {
            return Flat.FlatHero(cfg, log);
        }
        long t = Stopwatch.GetTimestamp();
        HeroSite site = Finder.FindHero(planet, cfg);
        double tFind = Seconds(t);
        var partNames = new Dictionary<string, string>
        {
            ["uplift_gradient"] = "융기 기울기",
            ["carbonate"] = "지표 탄산염",
            ["relief"] = "기복",
            ["dry_fraction"] = "건조 칸 비율",
            ["volcano"] = "화산",
        };
        string parts = string.Join(", ", site.Parts.Select(kv => $"{partNames.GetValueOrDefault(kv.Key, kv.Key)} {kv.Value:F2}"));
        string how = Finder.RequestedSite(cfg) is (double lat, double lon)
            ? $", 설정 hero.site_lat_lon_deg [{lat:F2}, {lon:F2}] 에서 가장 가까운 칸"
            : "";
        Say(log, $"[히어로] 후보: L0 칸 {site.L0Cell}, 위도 {site.LatDeg:F2}°, 경도 {site.LonDeg:F2}°, 점수 {site.Score:F3} ({parts}){how}, {tFind:F2} s");
        HeroState hero = Refine.RefineHero(planet, site, cfg, log);
        if (!hero.Diag.TryGetValue("seconds", out object? s) || s is not OrderedDictionary<string, object?>)
        {
            hero.Diag["seconds"] = new OrderedDictionary<string, object?>();
        }
        ((OrderedDictionary<string, object?>)hero.Diag["seconds"]!)["find"] = tFind;
        return hero;
    }
}
