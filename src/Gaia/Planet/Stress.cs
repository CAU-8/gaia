using System;
using Gaia.Core;
using Gaia.Numerics;

namespace Gaia.Planet;

/// <summary>
/// 판이 바위를 가장 세게 누르는 수평 방향 (docs/pipeline.md 4.9).
/// </summary>
/// <remarks>
/// 바위에 나는 금(절리)의 방향은 바위가 어느 쪽으로 눌리는지를 따릅니다. 그 방향은 가장 가까운 판 경계에서 두 판이 서로 어떻게
/// 움직이는지로 정해집니다. 세계 응력 지도(관측 33,081개)와 견준 연구(Scientific Reports 13, 2023, doi 10.1038/s41598-023-42433-2)의
/// 규칙을 씁니다.
/// - 부딪히는 경계: 상대 속도와 나란함 (관측의 약 77% 가 맞음, 경계에서 1,500 km 까지).
/// - 벌어지는 경계: 상대 속도와 수직 (약 92%, 500 km 까지).
/// - 스쳐 지나가는 경계: 상대 속도에서 45° (약 81%, 500 km 까지). 건너편 판이 오른쪽으로 움직이면 시계 방향으로 45° 돌립니다.
/// 상대 속도의 방향은 경계 칸이 아니라 그 칸 자리에서 셈합니다: 두 판의 회전축 차이 Δω 로 Δω × p 입니다.
/// 위 거리보다 먼 판 한가운데에는 규칙이 맞지 않아, 판마다 시드로 정한 방향 하나를 씁니다 (가정).
/// </remarks>
public static class Stress
{
    public const byte Interior = 0;
    public const byte Compression = 1;
    public const byte Extension = 2;
    public const byte StrikeSlip = 3;

    /// <summary>규칙이 맞는 거리 ÷ 행성 반지름. 지구(6,371 km)에서 1,500 km 와 500 km 입니다. 작은 행성에서는 같은 비율로 줄입니다.</summary>
    public const double ConvergentReach = 1_500.0 / 6_371.0;
    public const double OtherReach = 500.0 / 6_371.0;

    private const long StreamInterior = 331;

    /// <summary>
    /// 칸마다 가장 세게 눌리는 수평 방향과 힘의 종류. 반환: stress_azimuth_deg (북쪽에서 시계 방향으로 잰 각 [°], 0 이상 180 미만.
    /// 앞뒤 구분이 없는 방향이라 180° 를 넘지 않음), stress_regime (0 판 한가운데, 1 누르는 힘, 2 당기는 힘, 3 스치는 힘).
    /// omega: (M, 3) 판마다의 회전 벡터 [rad/yr]. sameplate: 같은 판 안에서만 이어진 그래프. axis: 자전축.
    /// </summary>
    internal static FieldSet Generate(
        CellGraph graph, CellGraph samePlate, int[] plate, double[] omega, BoundaryClassification cls, double[] axis, long seed)
    {
        int n = graph.NCells;
        double[] unit = graph.Unit();
        double radius = graph.R!.Value;
        bool[] isBoundary = Array.ConvertAll(cls.BoundaryType, t => t != 0);
        (double[] dist, long[] src) = Plates.BoundaryDistance(samePlate, isBoundary, cls.HalfGap);
        double na = LinAlg.Norm3(axis);
        double[] ax = [axis[0] / na, axis[1] / na, axis[2] / na];
        double[] azimuth = new double[n];
        byte[] regime = new byte[n];
        Parallelism.For(0, n, c =>
        {
            int k = plate[c];
            byte kind = Interior;
            double az = 180.0 * Hashing.HashUnit(seed, StreamInterior, k);
            int s = (int)src[c];
            if (s >= 0 && cls.Other[s] >= 0)
            {
                byte type = cls.BoundaryType[s];
                double reach = radius * (type == Plates.Convergent ? ConvergentReach : OtherReach);
                int other = cls.Other[s];
                double wx = omega[other * 3] - omega[k * 3];
                double wy = omega[(other * 3) + 1] - omega[(k * 3) + 1];
                double wz = omega[(other * 3) + 2] - omega[(k * 3) + 2];
                double a = AzimuthOfCross(wx, wy, wz, unit, c, ax);
                if (dist[c] <= reach && double.IsFinite(a))
                {
                    if (type == Plates.Convergent)
                    {
                        (kind, az) = (Compression, a);
                    }
                    else if (type == Plates.Divergent)
                    {
                        (kind, az) = (Extension, a + 90.0);
                    }
                    else
                    {
                        (kind, az) = (StrikeSlip, a + (MovesRight(graph, unit, plate, s, other, wx, wy, wz) ? 45.0 : -45.0));
                    }
                }
            }
            az %= 180.0;
            azimuth[c] = az < 0.0 ? az + 180.0 : az;
            regime[c] = kind;
        });
        // float32 로 저장할 때 179.99999 가 180 으로 반올림되지 않게 여기서 맞춥니다.
        for (int c = 0; c < n; c++)
        {
            azimuth[c] = (float)azimuth[c] >= 180.0f ? 0.0 : azimuth[c];
        }
        return new FieldSet { ["stress_azimuth_deg"] = azimuth, ["stress_regime"] = regime };
    }

    // 칸 c 에서 Δω × p 가 가리키는 쪽의 방위각 [°]. 움직임이 없거나 극점이면 NaN.
    private static double AzimuthOfCross(double wx, double wy, double wz, double[] unit, int c, double[] ax)
    {
        double px = unit[c * 3];
        double py = unit[(c * 3) + 1];
        double pz = unit[(c * 3) + 2];
        double vx = (wy * pz) - (wz * py);
        double vy = (wz * px) - (wx * pz);
        double vz = (wx * py) - (wy * px);
        // 동쪽 = 자전축 × p, 북쪽 = 자전축에서 p 쪽 성분을 뺀 것. 두 벡터의 길이가 같아 나누지 않아도 각이 맞습니다.
        double ex = (ax[1] * pz) - (ax[2] * py);
        double ey = (ax[2] * px) - (ax[0] * pz);
        double ez = (ax[0] * py) - (ax[1] * px);
        double ap = (ax[0] * px) + (ax[1] * py) + (ax[2] * pz);
        double e = (vx * ex) + (vy * ey) + (vz * ez);
        double m = (vx * (ax[0] - (ap * px))) + (vy * (ax[1] - (ap * py))) + (vz * (ax[2] - (ap * pz)));
        return e == 0.0 && m == 0.0 ? double.NaN : Math.Atan2(e, m) * (180.0 / Math.PI);
    }

    // 경계 칸 s 에 서서 건너편 판 other 를 바라볼 때, 건너편이 오른쪽으로 움직이는지.
    private static bool MovesRight(CellGraph graph, double[] unit, int[] plate, int s, int other, double wx, double wy, double wz)
    {
        double px = unit[s * 3];
        double py = unit[(s * 3) + 1];
        double pz = unit[(s * 3) + 2];
        double bx = 0.0;
        double by = 0.0;
        double bz = 0.0;
        for (int q = 0; q < CellGraph.NSlots; q++)
        {
            int v = graph.Nbr[(s * CellGraph.NSlots) + q];
            if (v >= 0 && plate[v] == other)
            {
                bx += unit[v * 3] - px;
                by += unit[(v * 3) + 1] - py;
                bz += unit[(v * 3) + 2] - pz;
            }
        }
        // 오른쪽 = 바라보는 쪽 b × 바깥쪽 p.
        double rx = (by * pz) - (bz * py);
        double ry = (bz * px) - (bx * pz);
        double rz = (bx * py) - (by * px);
        double vx = (wy * pz) - (wz * py);
        double vy = (wz * px) - (wx * pz);
        double vz = (wx * py) - (wy * px);
        return (vx * rx) + (vy * ry) + (vz * rz) > 0.0;
    }
}
