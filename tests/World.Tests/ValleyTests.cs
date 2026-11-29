using World.Core.Nav;
using World.Core.Sim;
using World.Core.Voxel;
using Xunit;

namespace World.Tests;

public class ValleyTests
{
    private static readonly ValleyGenerator G = new(42);

    [Fact]
    public void Generation_IsDeterministic()
    {
        var other = new ValleyGenerator(42);
        foreach (var pos in new[] { new ChunkPos(16, 0, 15), new ChunkPos(18, 1, 14), new ChunkPos(3, 0, 30) })
            Assert.True(G.Generate(pos).Blocks.SequenceEqual(other.Generate(pos).Blocks), $"chunk {pos} differs");
        Assert.False(G.Generate(new ChunkPos(16, 0, 15)).Blocks.SequenceEqual(new ValleyGenerator(7).Generate(new ChunkPos(16, 0, 15)).Blocks));
    }

    [Fact]
    public void River_IsCrossableOnlyAtBridgeAndFord()
    {
        var world = new VoxelWorld(G);
        var crossable = new List<int>();
        for (var z = 384; z < 768; z++)
        {
            var axis = G.RiverX(z);
            if (Walkability.StandHeight(world, axis, z) != Walkability.NoGround) crossable.Add(z);
        }
        Assert.Equal([.. Enumerable.Range(ValleyGenerator.BridgeZ - 1, 3), .. Enumerable.Range(ValleyGenerator.FordZ - 2, 5)], crossable);
    }

    [Fact]
    public void BridgeAndFord_AreWalkablePaths()
    {
        var w = GameWorld.CreateNew(42);
        var west = new Point(G.BridgeMinX - 3, ValleyGenerator.BridgeZ);
        var east = new Point(G.BridgeMaxX + 3, ValleyGenerator.BridgeZ);
        var path = w.Paths.Find(west, east)!;
        Assert.Equal(G.BridgeMaxX - G.BridgeMinX + 7, path.Count); // straight over the bridge

        foreach (var p in World.Core.Scenarios.BridgeGate.Targets(G)) { w.World.SetBlock(p.X, p.Y, p.Z, Block.Air); w.Nav.UpdateColumn(p.Column); }
        var detour = w.Paths.Find(west, east)!;
        Assert.Contains(detour, p => p.Z >= ValleyGenerator.FordZ - 2 && G.IsRiver(p.X, p.Z)); // over the ford
        Assert.All(detour, p => Assert.True(w.Nav.IsWalkable(p)));
    }

    [Fact]
    public void Trees_StandInTheForest_AndBlockOnlyTheirTrunk()
    {
        var world = new VoxelWorld(G);
        var trees = G.Trees().ToList();
        Assert.True(trees.Count > 50);
        var t = trees[0];
        Assert.Equal(Walkability.NoGround, Walkability.StandHeight(world, t.X, t.Z));
        var under = Walkability.StandHeight(world, t.X + 1, t.Z); // under the crown
        Assert.Equal(G.SurfaceHeight(t.X + 1, t.Z) + 1, under);
    }

    [Fact]
    public void Village_StartsOnWalkableGround()
    {
        var w = GameWorld.CreateNew(42);
        Assert.Equal(24, w.Sim.Npcs.Count);
        Assert.All(w.Sim.Npcs, n => Assert.True(w.Nav.IsWalkable(n.Pos) && w.Nav.IsWalkable(n.Work)));
        Assert.All(w.Sim.Npcs.Where(n => n.Job == Job.Farmer), n => Assert.True(n.Work.X > G.BridgeMaxX)); // fields are across the river
    }
}
