using World.Core.Voxel;
using Xunit;

namespace World.Tests;

public class MesherTests
{
    private sealed class Blocks : IBlockReader
    {
        public Dictionary<(int, int, int), ushort> Map { get; } = new();
        public ushort GetBlock(int x, int y, int z) => Map.GetValueOrDefault((x, y, z));
    }

    [Fact]
    public void SingleBlock_HasSixQuads()
    {
        var b = new Blocks();
        b.Map[(3, 3, 3)] = Block.Stone;
        var (opaque, water) = GreedyMesher.Build(b, new ChunkPos(0, 0, 0));
        Assert.Equal(6, opaque.QuadCount);
        Assert.Equal(0, water.QuadCount);
    }

    [Fact]
    public void FlatLayer_MergesIntoFewQuads_AndHasNoFacesAtChunkBorders()
    {
        var b = new Blocks();
        for (var x = -32; x < 64; x++)
        for (var z = -32; z < 64; z++)
            b.Map[(x, 0, z)] = Block.Grass;
        var (opaque, _) = GreedyMesher.Build(b, new ChunkPos(0, 0, 0));
        Assert.Equal(2, opaque.QuadCount); // top and bottom, no side faces at the borders
    }

    [Fact]
    public void Water_IsSeparate_AndRiverBedStaysVisible()
    {
        var b = new Blocks();
        b.Map[(5, 0, 5)] = Block.Sand;
        b.Map[(5, 1, 5)] = Block.Water;
        var (opaque, water) = GreedyMesher.Build(b, new ChunkPos(0, 0, 0));
        Assert.Equal(6, opaque.QuadCount);  // sand top under water is drawn
        Assert.Equal(5, water.QuadCount);   // no face towards the sand
    }

    [Fact]
    public void Cut_HidesBlocksAboveAndClosesTheCap()
    {
        var b = new Blocks();
        for (var y = 0; y < 10; y++) b.Map[(4, y, 4)] = Block.Stone;
        var (opaque, _) = GreedyMesher.Build(b, new ChunkPos(0, 0, 0), cutY: 5);
        Assert.Equal(6, opaque.QuadCount); // one column of height 5, merged sides, closed top
        Assert.All(Enumerable.Range(0, opaque.Positions.Count / 3), i => Assert.True(opaque.Positions[i * 3 + 1] <= 5));
    }

    [Fact]
    public void Raycast_PassesWater_AndReportsThePlaceTarget()
    {
        var b = new Blocks();
        b.Map[(0, 0, 0)] = Block.Sand;
        b.Map[(0, 1, 0)] = Block.Water;
        var hit = VoxelRaycast.Cast(b, 0.5, 5.5, 0.5, 0, -1, 0, 20)!.Value;
        Assert.Equal(new BlockPos(0, 0, 0), hit.Block);
        Assert.Equal(new BlockPos(0, 1, 0), hit.PlaceTarget);
    }
}
