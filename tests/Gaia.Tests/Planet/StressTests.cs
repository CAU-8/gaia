using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.IO;
using Gaia.Numerics;
using Gaia.Planet;
using Xunit;

namespace Gaia.Tests.Planet;

/// <summary>
/// 판이 바위를 가장 세게 누르는 방향(Stress)이 경계의 종류마다 정한 방향과 맞는지 봅니다. 방향은 판의 회전 벡터에서 상대 속도를
/// 따로 계산해 견줍니다.
/// </summary>
public sealed class StressTests
{
    [Fact]
    public void AzimuthFollowsRelativePlateMotionAtBoundaries()
    {
        Config cfg = Config.LoadConfig("earth", "tiny");
        CellGraph g = Graph.SphereGraph(32, cfg.F("planet.radius_m"));
        (FieldSet f, OrderedDictionary<string, object?> info) = Materials.BuildMaterials(g, cfg);
        double[] omega = (double[])((NpyArray)((IReadOnlyDictionary<string, object?>)info["plates"]!)["omegas"]!).Data;
        double[] az = f.GetFloat64("stress_azimuth_deg");
        byte[] regime = f.Get<byte>("stress_regime");
        byte[] type = f.Get<byte>("boundary_type");
        int[] plate = f.Get<int>("plate_id");
        double[] unit = g.Unit();
        int[] seen = new int[4];
        for (int c = 0; c < g.NCells; c++)
        {
            Assert.InRange(az[c], 0.0, 179.9999999);
            int[] others = Enumerable.Range(0, CellGraph.NSlots).Select(s => g.Nbr[(c * CellGraph.NSlots) + s])
                .Where(v => v >= 0 && plate[v] != plate[c]).Select(v => plate[v]).Distinct().ToArray();
            if (type[c] == 0 || others.Length != 1)
            {
                continue;
            }
            double[] p = [unit[c * 3], unit[(c * 3) + 1], unit[(c * 3) + 2]];
            double[] w = Enumerable.Range(0, 3).Select(i => omega[(others[0] * 3) + i] - omega[(plate[c] * 3) + i]).ToArray();
            double[] v = new double[3];
            LinAlg.Cross3(w, p, v);
            // 자전축이 z 이므로 동쪽은 (−y, x, 0), 북쪽은 p × 동쪽입니다.
            double[] east = [-p[1], p[0], 0.0];
            double[] north = new double[3];
            LinAlg.Cross3(p, east, north);
            double motion = Math.Atan2(LinAlg.Dot3Np(v, east), LinAlg.Dot3Np(v, north)) * 180.0 / Math.PI;
            double expected = type[c] == Plates.Convergent ? 0.0 : type[c] == Plates.Divergent ? 90.0 : 45.0;
            double diff = Math.Abs(az[c] - motion) % 180.0;
            diff = Math.Min(diff, 180.0 - diff);
            Assert.Equal(expected, diff, 3);
            Assert.Equal(type[c] == Plates.Convergent ? Stress.Compression : type[c] == Plates.Divergent ? Stress.Extension : Stress.StrikeSlip, regime[c]);
            seen[type[c]]++;
        }
        Assert.True(seen[1] > 0 && seen[2] > 0 && seen[3] > 0, "세 종류의 경계가 모두 있어야 시험이 뜻을 가집니다");
        Assert.Contains(Stress.Interior, regime);
    }
}
