using World.Core.Voxel;
using Xunit;

namespace World.Tests;

public class SurfaceSmoothingTests
{
    private sealed class Hillside(bool roof = false) : IBlockReader
    {
        public ushort GetBlock(int x, int y, int z)
        {
            if (!VoxelWorld.InBounds(x, y, z)) return Block.Air;
            var surface = x < Chunk.Size ? 10 : 9;
            if (roof && x == Chunk.Size && y == 11) return Block.Planks;
            if (y > surface) return Block.Air;
            return y == surface ? Block.Grass : Block.Dirt;
        }
    }

    [Fact]
    public void OneBlockTransition_HasMatchingSlopeVerticesAcrossChunkBoundary()
    {
        var hill = new Hillside();
        var west = GreedyMesher.Build(hill, new ChunkPos(0, 0, 0), smoothGround: true).Opaque;
        var east = GreedyMesher.Build(hill, new ChunkPos(1, 0, 0), smoothGround: true).Opaque;
        Assert.Contains(west.Positions.Chunk(3), v => v[0] == 32 && v[1] == 10.5f && v[2] == 16);
        Assert.Contains(east.Positions.Chunk(3), v => v[0] == 0 && v[1] == 10.5f && v[2] == 16);
        Assert.Contains(west.Normals.Chunk(3), n => n[0] > 0 && n[1] > 0);
        Assert.Contains(east.Normals.Chunk(3), n => n[0] > 0 && n[1] > 0);
    }

    [Fact]
    public void CutawayAndCoveredGround_KeepTheVoxelEdges()
    {
        var pos = new ChunkPos(0, 0, 0);
        var cut = GreedyMesher.Build(new Hillside(), pos, cutY: 10, smoothGround: true).Opaque;
        var reference = GreedyMesher.Build(new Hillside(), pos, cutY: 10).Opaque;
        Assert.Equal(reference.Positions, cut.Positions);
        var covered = GreedyMesher.Build(new Hillside(roof: true), pos, smoothGround: true).Opaque;
        Assert.DoesNotContain(covered.Positions.Chunk(3), v => v[0] == 32 && v[1] == 10.5f);
    }
}
