using System;
using System.Collections.Generic;
using System.Linq;
using Gaia.Core;
using Gaia.Geology;
using Gaia.Subsurface;
using Xunit;

namespace Gaia.Tests.Subsurface;

/// <summary>동굴 조각의 모양, 방, 틈 동굴 (docs/pipeline.md 8.7, 8.8).</summary>
public sealed class CaveFormTests
{
    private const int N = 40;
    private const double Dx = 25.0;

    private static readonly CaveShapeParams Shape = new(0.69, 8.0, 120.0, 0.3, 12.0, 150.0, 1.0, 12.0, 120.0, 0.22);

    private static readonly FissureParams Cracks = new(20.0, 20.0, 0.45, 30.0, 520.0, 0.04, 15.0, 5.0, 57.5);

    private static JointSystem Joints(CellGraph g, double azimuth) =>
        JointSystem.Build(g, Enumerable.Repeat(azimuth, g.NCells).ToArray(), null, null, new JointParams(0.5, 0.25, 0.0, 50.0, 800.0, 0.0), 3);

    [Fact]
    public void DistanceIsZeroOnTheWallAndNegativeInside()
    {
        // 폭 6 m(절반 3), 높이 4 m(절반 2)인 타원 통로가 동쪽으로 20 m. 바닥은 축에서 1 m 아래에서 평평합니다.
        var p = new CaveForm
        {
            Shape = CaveShapeKind.Passage,
            Bx = 20.0,
            WidthA = 3.0,
            WidthB = 3.0,
            HeightA = 2.0,
            HeightB = 2.0,
            FloorA = 1.0,
            FloorB = 1.0,
        };
        Assert.Equal(0.0, p.Distance(10.0, 3.0, 0.0), 12);
        Assert.Equal(0.0, p.Distance(10.0, 0.0, 2.0), 12);
        Assert.Equal(0.0, p.Distance(10.0, 0.0, -1.0), 12);
        Assert.True(p.Distance(10.0, 0.0, -1.5) > 0.0);   // 평평한 바닥 아래
        Assert.True(p.Distance(10.0, 0.0, 0.0) < 0.0);
        // 옛 개울이 판 골: 폭 2 m, 축에서 6 m 아래까지. 골 안은 비고 골 옆은 바위입니다.
        CaveForm canyon = p with { FloorA = 6.0, FloorB = 6.0, TrenchA = 6.0, TrenchB = 6.0, TrenchHalfWidth = 1.0 };
        Assert.True(canyon.Distance(10.0, 0.0, -5.0) < 0.0);
        Assert.True(canyon.Distance(10.0, 1.5, -5.0) > 0.0);
        // 가운데가 원점인 방: 길이 40, 폭 30, 천장 12 m, 바닥 3 m 아래, 가운데 돌무더기 2 m.
        var room = new CaveForm
        {
            Shape = CaveShapeKind.Room,
            Bx = 20.0,
            WidthA = 15.0,
            WidthB = 15.0,
            HeightA = 12.0,
            HeightB = 12.0,
            FloorA = 3.0,
            FloorB = 3.0,
            Mound = 2.0,
        };
        Assert.Equal(0.0, room.Distance(20.0, 0.0, 0.0), 12);
        Assert.Equal(0.0, room.Distance(0.0, 15.0, 0.0), 12);
        Assert.Equal(0.0, room.Distance(0.0, 0.0, 12.0), 12);
        Assert.Equal(0.0, room.Distance(0.0, 0.0, -1.0), 12);
        Assert.True(room.Distance(0.0, 13.0, -2.0) < 0.0);
        // 틈: 폭 4 m, 높이 40 m. 맨 아래의 폭은 SlotBottomRatio 배입니다.
        var slot = new CaveForm { Shape = CaveShapeKind.Slot, Bx = 12.0, WidthA = 2.0, WidthB = 2.0, HeightA = 20.0, HeightB = 20.0 };
        Assert.Equal(0.0, slot.Distance(6.0, 2.0, 20.0), 12);
        Assert.Equal(0.0, slot.Distance(6.0, 2.0 * CaveForm.SlotBottomRatio, -20.0), 12);
        Assert.Equal(5.0, slot.Distance(6.0, 0.0, 25.0), 12);
        // 상자는 벽을 모두 담습니다.
        foreach (CaveForm f in new[] { p, canyon, room, slot })
        {
            (double x0, double x1, double y0, double y1, double z0, double z1) = f.Bounds();
            for (int i = 0; i < 4000; i++)
            {
                double x = -45.0 + (90.0 * Hashing.HashUnit(1, i, 0));
                double y = -45.0 + (90.0 * Hashing.HashUnit(1, i, 1));
                double z = -45.0 + (90.0 * Hashing.HashUnit(1, i, 2));
                Assert.True(f.Distance(x, y, z) > 0.0 || (x >= x0 && x <= x1 && y >= y0 && y <= y1 && z >= z0 && z <= z1));
            }
        }
    }

    [Fact]
    public void PassagesVaryInSizeAndRoomsKeepARoofAndStandApart()
    {
        // 물 높이가 동쪽으로 조금씩 오르는 석회암 땅. 지표는 물 높이보다 90 m 위이고 싱크홀이 여섯입니다.
        CellGraph g = Graph.FlatGraph(N, N, Dx, jitter: 1.0, seed: 11);
        int n = N * N;
        double[] levels = Enumerable.Range(0, n).Select(c => 100.0 + (0.002 * Dx * (c % N))).ToArray();
        double[] z = levels.Select(v => v + 90.0).ToArray();
        bool[] outlet = new bool[n];
        outlet[(N / 2) * N] = true;
        double[] area = new double[n];
        foreach ((int row, int col) in new[] { (4, 36), (12, 30), (20, 37), (27, 28), (35, 35), (18, 20) })
        {
            area[(row * N) + col] = 2.0e5;
        }
        CaveNetwork net = CaveNetwork.Build(
            g, z, levels, outlet, outlet.Select(v => !v).ToArray(), area, new CaveNetworkParams(3.0, 0.0, 1.0e4, 200.0, 3));
        double[] Ground(double[] x, double[] y) => x.Select(v => 190.0 + (0.002 * v)).ToArray();
        (List<CaveForm> forms, List<CaveRoom> rooms) = CaveForms.Build(g, net, Joints(g, 90.0), levels, new bool[n], Shape, 5, Ground);
        CaveForm[] passages = forms.Where(f => f.Shape == CaveShapeKind.Passage).ToArray();
        Assert.All(passages, f => Assert.InRange(f.WidthA, CaveForms.HalfMinM, Shape.SizeMaxM));
        Assert.True(passages.Max(f => f.WidthA) > 2.0 * passages.Min(f => f.WidthA), "통로의 굵기가 거의 바뀌지 않습니다");
        Assert.NotEmpty(rooms);
        Assert.Equal(rooms.Count, forms.Count(f => f.Shape == CaveShapeKind.Room));
        for (int i = 0; i < rooms.Count; i++)
        {
            CaveRoom r = rooms[i];
            Assert.InRange(r.WidthM, Shape.RoomWidthMinM, r.OnFracture ? Shape.RoomWidthMaxM : 35.0);
            double roof = Ground([r.X], [r.Y])[0] - (r.Z + r.HeightM);
            Assert.True(roof >= 0.29 * r.WidthM, $"폭 {r.WidthM} m 인 방의 천장 두께가 {roof} m 뿐입니다");
        }
        // 같은 입력이면 같은 모양입니다.
        (List<CaveForm> again, _) = CaveForms.Build(g, net, Joints(g, 90.0), levels, new bool[n], Shape, 5, Ground);
        Assert.Equal(forms, again);
        // 방을 끄면(비율 0) 방이 없습니다.
        Assert.Empty(CaveForms.Build(g, net, null, levels, new bool[n], Shape with { RoomChance = 0.0 }, 5, Ground).Rooms);
    }

    [Theory]
    [InlineData(2.0, 1)]  // 판이 당기는 땅
    [InlineData(1.0, 0)]  // 판이 누르는 땅
    public void PlatePullOpensFissuresAlongTheStressDirection(double regime, int expected)
    {
        // 평평한 화강암 땅. 가장 세게 눌리는 방향이 북쪽(0°)이면 틈도 남북으로 뻗습니다. 가파른 비탈이 없어 산비탈의 틈은 없습니다.
        CellGraph g = Graph.FlatGraph(N, N, Dx);
        int n = N * N;
        double[] z = Enumerable.Repeat(200.0, n).ToArray();
        byte[] rock = Enumerable.Repeat(Rocks.Granite, n).ToArray();
        double[] force = Enumerable.Repeat(regime, n).ToArray();
        static double[] Ground(double[] x, double[] y) => x.Select(_ => 200.0).ToArray();
        Fissures f = Fissures.Build(N, N, Dx, 0.0, 0.0, z, rock, force, Joints(g, 0.0), Cracks, 7, Ground);
        if (expected == 0)
        {
            Assert.Empty(f.Items);
            return;
        }
        Assert.NotEmpty(f.Items);
        Assert.True(f.Mouths.Count >= f.Items.Count, "들어갈 자리가 없는 틈이 있습니다");
        Assert.All(f.Items, q =>
        {
            Assert.True(q.ByTension);
            Assert.InRange(q.LengthM, 30.0, 520.0);
            Assert.InRange(q.WidthM, Fissures.WidthMinM, 15.0);
            Assert.InRange(q.DepthM, Fissures.DepthMinM, 57.5);
        });
        double along = f.Forms.Sum(q => Math.Abs(q.By - q.Ay));
        double across = f.Forms.Sum(q => Math.Abs(q.Bx - q.Ax));
        Assert.True(along > 3.0 * across, $"남북 {along} m, 동서 {across} m");
        // 몸통은 지표 4 m 아래보다 깊은 곳에만 있고, 어귀만 지표를 뚫습니다.
        Assert.All(f.Forms, q => Assert.Equal(q.Opening == CaveOpening.AnyRockOpen, q.Az + q.HeightA > 196.0 + 1e-9));
        // 셰일은 무너져 틈을 메웁니다.
        Array.Fill(rock, Rocks.Shale);
        Assert.Empty(Fissures.Build(N, N, Dx, 0.0, 0.0, z, rock, force, Joints(g, 0.0), Cracks, 7, Ground).Items);
    }

    [Fact]
    public void SteepSlopesOpenFissuresAlongTheContour()
    {
        // 동쪽으로 0.6 의 기울기로 오르는 산비탈: 등고선은 남북입니다. 금이 남북과 동서로 나 있으면 남북 금만 벌어집니다.
        CellGraph g = Graph.FlatGraph(N, N, Dx);
        int n = N * N;
        double[] z = Enumerable.Range(0, n).Select(c => 0.6 * Dx * ((c % N) + 0.5)).ToArray();
        byte[] rock = Enumerable.Repeat(Rocks.Sandstone, n).ToArray();
        static double[] Ground(double[] x, double[] y) => x.Select(v => 0.6 * v).ToArray();
        Fissures f = Fissures.Build(N, N, Dx, 0.0, 0.0, z, rock, null, Joints(g, 90.0), Cracks, 7, Ground);
        Assert.NotEmpty(f.Items);
        Assert.All(f.Items, q => Assert.False(q.ByTension));
        Assert.True(f.Forms.Sum(q => Math.Abs(q.By - q.Ay)) > 3.0 * f.Forms.Sum(q => Math.Abs(q.Bx - q.Ax)));
        // 두 금이 모두 등고선과 45° 어긋나면 벌어지지 않습니다.
        Assert.Empty(Fissures.Build(N, N, Dx, 0.0, 0.0, z, rock, null, Joints(g, 45.0), Cracks, 7, Ground).Items);
    }

    [Fact]
    public void MissingSectionsKeepPlainTubesAndWrongValuesAreReported()
    {
        Config cfg = Config.LoadConfig("earth", "tiny");
        Assert.NotNull(CaveShapeParams.FromConfig(cfg));
        Assert.NotNull(FissureParams.FromConfig(cfg));
        Assert.Null(FissureParams.FromConfig(cfg.WithOverrides([new("fissures.enabled", false)])));
        ArgumentException e = Assert.Throws<ArgumentException>(
            () => CaveShapeParams.FromConfig(cfg.WithOverrides([new("cave_shape.room_chance", 1.5)])));
        Assert.Contains("1.5", e.Message, StringComparison.Ordinal);
        e = Assert.Throws<ArgumentException>(() => FissureParams.FromConfig(cfg.WithOverrides([new("fissures.width_ratio", -0.5)])));
        Assert.Contains("-0.5", e.Message, StringComparison.Ordinal);
    }

    /// <summary>가운데가 회랑 밖에 있어도 한쪽 끝이 회랑 안에 들어온 틈은 회랑의 틈으로 셉니다.</summary>
    [Theory]
    [InlineData(-50.0, 50.0, 1.0, 0.0, true)] // 서쪽 밖에서 동쪽으로 뻗어 끝이 안에 들어옴
    [InlineData(-50.0, 50.0, 0.0, 1.0, false)] // 서쪽 밖에서 변과 나란함
    [InlineData(-150.0, 50.0, 1.0, 0.0, false)] // 끝이 변에 닿지 못함
    [InlineData(50.0, 50.0, 0.6, 0.8, true)] // 가운데가 안에 있음
    [InlineData(-60.0, 160.0, 0.8, 0.6, false)] // 모서리 바깥을 스쳐 지나감
    public void FissureTouchesCorridor(double x, double y, double ux, double uy, bool expected)
    {
        var crack = new Fissure(false, x, y, 200.0, 3.0, 20.0, ux, uy);
        Assert.Equal(expected, crack.Touches(0.0, 100.0, 0.0, 100.0));
    }
}
