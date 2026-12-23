using System;
using System.Collections.Generic;
using Gaia.Core;
using Gaia.Numerics;

namespace Gaia.Volume;

/// <summary>석회암 평지에 흩어진 꺼진 땅의 설정 ([caves] 의 doline_field_*).</summary>
public sealed record DolineFieldSettings(
    double DensityPerKm2, double MeanAreaM2, double AreaSpread, double DepthRatio, double DepthRatioSpread, double MaxSlope)
{
    /// <summary>설정에서 읽습니다. 키가 없거나 밀도가 0 이면 null.</summary>
    public static DolineFieldSettings? FromConfig(Config cfg)
    {
        Section caves = cfg.Sec("caves");
        if (!caves.Contains("doline_field_per_km2") || !(cfg.F("caves.doline_field_per_km2") > 0.0))
        {
            return null;
        }
        var st = new DolineFieldSettings(
            cfg.F("caves.doline_field_per_km2"), cfg.F("caves.doline_field_area_m2"), cfg.F("caves.doline_field_spread"),
            cfg.F("caves.doline_depth_ratio"), DolineField.DepthRatioSpread, cfg.F("caves.doline_max_slope"));
        if (!(st.MeanAreaM2 > 0.0 && st.AreaSpread >= 0.0 && st.DepthRatio >= 0.0 && st.MaxSlope > DolineField.FullSlope))
        {
            throw new ArgumentException(
                $"[caves] 는 doline_field_area_m2 > 0, doline_field_spread ≥ 0, doline_depth_ratio ≥ 0, doline_max_slope > {DolineField.FullSlope} 이어야 합니다. "
                + $"받은 값: {st.MeanAreaM2}, {st.AreaSpread}, {st.DepthRatio}, {st.MaxSlope}");
        }
        return st;
    }
}

/// <summary>
/// 석회암 평지에 흩어진 꺼진 땅(돌리네) (docs/pipeline.md 10장). 큰 골짜기에 놓인 싱크홀 말고도, 완만한 석회암 땅에는 빗물이 그 자리에서
/// 땅속으로 스며 만든 작은 그릇 모양의 땅이 1 km² 에 수십 개씩 있습니다.
/// </summary>
/// <remarks>
/// 어디에 몇 개가 생기나: 1 km² 의 개수 = DensityPerKm2 × 경사 몫 × 물 몫 × 깊이 몫입니다.
/// - 경사 몫: 경사 4° 까지 1, MaxSlope(약 12°)에서 0. 꺼진 땅의 90% 가 8° 보다 완만한 땅에 있습니다 (Telbisz 외 2024).
/// - 물 몫: 석회암은 스며든 빗물에 녹습니다. 녹는 속도를 유출 1 m/yr 마다 1000년에 74 mm 로 보고, 50 mm 이상이면 1 입니다.
/// - 깊이 몫: 지하수면이 지표에서 10 m 안이면 0, 50 m 보다 깊으면 1. 물이 아래로 빠질 깊이가 있어야 땅이 꺼집니다 (가정).
/// 크기: 넓이는 로그 정규 분포, 깊이는 지름 × (0.10 ± 0.04) 이고 지하수면과 동굴 층까지 깊이의 절반을 넘지 않습니다.
/// 자리와 크기는 칸 번호의 해시로 정하므로 같은 시드면 같습니다. 3D 샘플 함수의 지표만 낮추고 히어로 묶음의 높이와 물길은 바꾸지 않습니다.
/// </remarks>
public sealed class DolineField
{
    /// <summary>이 경사까지는 완만한 땅으로 봅니다 [m/m] (약 4°).</summary>
    public const double FullSlope = 0.07;

    /// <summary>깊이 ÷ 지름의 표준편차 (Telbisz 외 2016).</summary>
    public const double DepthRatioSpread = 0.04;

    /// <summary>반지름의 위 한계 [m]. 이보다 넓은 자리는 꺼진 땅 여럿이 이어진 우묵한 땅이라 하나로 그리지 않습니다 (가정).</summary>
    public const double RadiusMaxM = 125.0;

    private const double DissolvedMmPerKyrPerRunoff = 74.0;
    private const double DissolvedFull = 50.0;
    private const double VadoseNoneM = 10.0;
    private const double VadoseFullM = 50.0;
    private const long StreamDoline = 9501;

    private readonly double[] _x;
    private readonly double[] _y;
    private readonly double[] _r;
    private readonly double[] _d;
    private readonly int[] _start;
    private readonly int[] _items;
    private readonly double _x0;
    private readonly double _y0;
    private readonly double _dx;
    private readonly int _nx;
    private readonly int _ny;

    private DolineField(List<(double X, double Y, double R, double D)> list, int ny, int nx, double dx, double x0, double y0)
    {
        (_ny, _nx, _dx, _x0, _y0) = (ny, nx, dx, x0, y0);
        int m = list.Count;
        (_x, _y, _r, _d) = (new double[m], new double[m], new double[m], new double[m]);
        _start = new int[(ny * nx) + 1];
        for (int k = 0; k < m; k++)
        {
            (_x[k], _y[k], _r[k], _d[k]) = list[k];
            foreach (int c in Cells(k))
            {
                _start[c + 1]++;
            }
        }
        for (int c = 0; c < ny * nx; c++)
        {
            _start[c + 1] += _start[c];
        }
        _items = new int[_start[^1]];
        int[] next = _start[..^1];
        for (int k = 0; k < m; k++)
        {
            foreach (int c in Cells(k))
            {
                _items[next[c]++] = k;
            }
        }
    }

    /// <summary>꺼진 땅의 수.</summary>
    public int Count => _x.Length;

    /// <summary>k 번째 꺼진 땅의 자리, 반지름, 깊이 [m].</summary>
    public (double X, double Y, double RadiusM, double DepthM) this[int k] => (_x[k], _y[k], _r[k], _d[k]);

    /// <summary>1 km² 에 생기는 꺼진 땅의 수. slope: 둘레 땅의 평균 경사 [m/m], runoff [m/yr], vadoseM: 지표에서 지하수면까지 [m].</summary>
    public static double DensityPerKm2(double slope, double runoff, double vadoseM, DolineFieldSettings st)
    {
        double bySlope = NpMath.Clip((st.MaxSlope - slope) / (st.MaxSlope - FullSlope), 0.0, 1.0);
        double byWater = NpMath.Clip(DissolvedMmPerKyrPerRunoff * runoff / DissolvedFull, 0.0, 1.0);
        double byDepth = NpMath.Clip((vadoseM - VadoseNoneM) / (VadoseFullM - VadoseNoneM), 0.0, 1.0);
        return st.DensityPerKm2 * bySlope * byWater * byDepth;
    }

    /// <summary>
    /// 꺼진 땅을 놓습니다. 배열은 모두 (ny·nx,): soluble 지표가 녹는 암석인 마른 칸, runoff 유출 [m/yr],
    /// meanSlope: (x, y, 반지름) 둘레의 평균 경사. roomM 지표에서 지하수면과 가장 얕은 동굴 층 가운데 가까운 쪽까지의 깊이 [m], vadoseM 지표에서 지하수면까지 [m].
    /// </summary>
    public static DolineField Build(
        int ny, int nx, double dx, double x0, double y0, bool[] soluble, Func<double, double, double, double> meanSlope, double[] runoff,
        double[] vadoseM, double[] roomM, DolineFieldSettings st, long seed)
    {
        var list = new List<(double, double, double, double)>();
        double cellKm2 = dx * dx / 1.0e6;
        double mu = Math.Log(st.MeanAreaM2) - (0.5 * st.AreaSpread * st.AreaSpread);
        for (int c = 0; c < ny * nx; c++)
        {
            // 경사를 재는 일이 느리므로, 경사 몫을 1 로 본 밀도에서 먼저 떨어지는 칸을 거릅니다.
            double u = Hashing.HashUnit(seed, StreamDoline, c);
            if (!soluble[c] || !(u < cellKm2 * DensityPerKm2(0.0, runoff[c], vadoseM[c], st)))
            {
                continue;
            }
            double x = x0 + (((c % nx) + Hashing.HashUnit(seed, StreamDoline + 1, c)) * dx);
            double y = y0 - (((c / nx) + Hashing.HashUnit(seed, StreamDoline + 2, c)) * dx);
            double area = Math.Exp(mu + (st.AreaSpread * Normal(seed, StreamDoline + 3, c)));
            double r = NpMath.Clip(Math.Sqrt(area / Math.PI), HeroVolume.DolineRadiusMinM, RadiusMaxM);
            if (!(u < cellKm2 * DensityPerKm2(meanSlope(x, y, Math.Max(2.0 * r, 2.0 * dx)), runoff[c], vadoseM[c], st)))
            {
                continue;
            }
            double ratio = Math.Max(st.DepthRatio + (st.DepthRatioSpread * Normal(seed, StreamDoline + 4, c)), 0.3 * st.DepthRatio);
            double depth = Math.Min(ratio * 2.0 * r, HeroVolume.DolineMaxDepthShare * roomM[c]);
            if (depth > 0.0 && double.IsFinite(depth))
            {
                list.Add((x, y, r, depth));
            }
        }
        return new DolineField(list, ny, nx, dx, x0, y0);
    }

    /// <summary>점 (x, y) 에서 지표를 낮추는 깊이 [m]. 겹친 자리는 더 깊은 쪽을 따릅니다.</summary>
    public double DepthAt(double x, double y)
    {
        int i = (int)Math.Floor((x - _x0) / _dx);
        int j = (int)Math.Floor((_y0 - y) / _dx);
        if (_items.Length == 0 || i < 0 || i >= _nx || j < 0 || j >= _ny)
        {
            return 0.0;
        }
        double depth = 0.0;
        for (int k = _start[(j * _nx) + i]; k < _start[(j * _nx) + i + 1]; k++)
        {
            int d = _items[k];
            depth = Math.Max(depth, HeroVolume.DolineProfile(_d[d], _r[d], double.Hypot(x - _x[d], y - _y[d])));
        }
        return depth;
    }

    // 꺼진 땅 k 가 걸칠 수 있는 칸.
    private IEnumerable<int> Cells(int k)
    {
        int j1 = Math.Min((int)Math.Floor((_y0 - _y[k] + _r[k]) / _dx), _ny - 1);
        int i1 = Math.Min((int)Math.Floor((_x[k] + _r[k] - _x0) / _dx), _nx - 1);
        for (int j = Math.Max((int)Math.Floor((_y0 - _y[k] - _r[k]) / _dx), 0); j <= j1; j++)
        {
            for (int i = Math.Max((int)Math.Floor((_x[k] - _r[k] - _x0) / _dx), 0); i <= i1; i++)
            {
                yield return (j * _nx) + i;
            }
        }
    }

    private static double Normal(long seed, long stream, long id) =>
        Math.Sqrt(-2.0 * Math.Log(1.0 - Hashing.HashUnit(seed, stream * 10, id))) * Math.Cos(2.0 * Math.PI * Hashing.HashUnit(seed, (stream * 10) + 1, id));
}
