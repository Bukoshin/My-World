using System;
using System.Linq;
using VoxelCore;
using Xunit;

public class MesherTests
{
    private static VoxelWorld WorldWith(params ChunkPos[] chunks)
    {
        var world = new VoxelWorld();
        foreach (var c in chunks) world.AddChunk(new Chunk(c));
        return world;
    }

    [Fact]
    public void SingleBlockHasSixQuads()
    {
        var world = WorldWith(new ChunkPos(0, 0, 0));
        world.SetBlock(5, 5, 5, Block.Stone);

        var mesh = GreedyMesher.Build(world, new ChunkPos(0, 0, 0));

        Assert.Equal(6, mesh.QuadCount);
        Assert.Equal(24, mesh.Positions.Count / 3);
    }

    [Fact]
    public void FlatSlabMergesIntoSixQuads()
    {
        var world = WorldWith(new ChunkPos(0, 0, 0));
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            world.SetBlock(x, 0, z, Block.Stone);

        var mesh = GreedyMesher.Build(world, new ChunkPos(0, 0, 0));

        // Top, bottom and four sides, each merged into one quad.
        Assert.Equal(6, mesh.QuadCount);
    }

    [Fact]
    public void DifferentBlockTypesAreNotMerged()
    {
        var world = WorldWith(new ChunkPos(0, 0, 0));
        world.SetBlock(0, 0, 0, Block.Stone);
        world.SetBlock(1, 0, 0, Block.Dirt);

        var top = TopQuads(GreedyMesher.Build(world, new ChunkPos(0, 0, 0)));

        Assert.Equal(2, top);
    }

    [Fact]
    public void NoFacesBetweenSolidBlocksAcrossChunkBorder()
    {
        var world = WorldWith(new ChunkPos(0, 0, 0), new ChunkPos(1, 0, 0));
        world.SetBlock(Chunk.Size - 1, 0, 0, Block.Stone);
        world.SetBlock(Chunk.Size, 0, 0, Block.Stone);

        var left = GreedyMesher.Build(world, new ChunkPos(0, 0, 0));
        var right = GreedyMesher.Build(world, new ChunkPos(1, 0, 0));

        Assert.Equal(5, left.QuadCount);
        Assert.Equal(5, right.QuadCount);
    }

    [Fact]
    public void BorderEditMarksNeighbourDirty()
    {
        var world = WorldWith(new ChunkPos(0, 0, 0), new ChunkPos(1, 0, 0));

        var dirty = world.SetBlock(Chunk.Size - 1, 3, 3, Block.Stone);

        Assert.Contains(new ChunkPos(0, 0, 0), dirty);
        Assert.Contains(new ChunkPos(1, 0, 0), dirty);
        Assert.Empty(world.SetBlock(Chunk.Size - 1, 3, 3, Block.Stone)); // no change, nothing dirty
    }

    [Fact]
    public void NegativeCoordinatesMapToCorrectChunk()
    {
        var world = WorldWith(new ChunkPos(-1, 0, -1));
        world.SetBlock(-1, 0, -1, Block.Stone);

        Assert.Equal(Block.Stone, world.GetChunk(new ChunkPos(-1, 0, -1))!.Get(Chunk.Size - 1, 0, Chunk.Size - 1));
    }

    [Fact]
    public void CutHidesBlocksAboveAndCapsTheCut()
    {
        var world = WorldWith(new ChunkPos(0, 0, 0));
        for (var y = 0; y < 10; y++) world.SetBlock(3, y, 3, Block.Stone);

        var mesh = GreedyMesher.Build(world, new ChunkPos(0, 0, 0), cutY: 5);

        var maxY = Enumerable.Range(0, mesh.Positions.Count / 3).Max(i => mesh.Positions[i * 3 + 1]);
        Assert.Equal(5, maxY);
        Assert.Equal(1, TopQuads(mesh)); // closed cap at the cut
    }

    [Fact]
    public void TrianglesAreClockwiseSeenFromTheFront()
    {
        var world = WorldWith(new ChunkPos(0, 0, 0));
        world.SetBlock(5, 5, 5, Block.Stone);
        var mesh = GreedyMesher.Build(world, new ChunkPos(0, 0, 0));

        for (var t = 0; t < mesh.Indices.Count; t += 3)
        {
            var a = V(mesh, mesh.Indices[t]);
            var b = V(mesh, mesh.Indices[t + 1]);
            var c = V(mesh, mesh.Indices[t + 2]);
            var cross = Cross(Sub(b, a), Sub(c, a));
            var n = N(mesh, mesh.Indices[t]);
            Assert.True(Dot(cross, n) < 0, "Godot treats clockwise triangles as front faces.");
        }
    }

    [Fact]
    public void GeneratorIsDeterministicPerSeed()
    {
        var a = new TerrainGenerator(42).Generate(new ChunkPos(0, 1, 0));
        var b = new TerrainGenerator(42).Generate(new ChunkPos(0, 1, 0));
        var c = new TerrainGenerator(43).Generate(new ChunkPos(0, 1, 0));

        var same = true; var differs = false;
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            same &= a.Get(x, y, z) == b.Get(x, y, z);
            differs |= a.Get(x, y, z) != c.Get(x, y, z);
        }

        Assert.True(same);
        Assert.True(differs);
    }

    private static int TopQuads(MeshData mesh) =>
        Enumerable.Range(0, mesh.QuadCount).Count(q => mesh.Normals[q * 12 + 1] > 0);

    private static float[] V(MeshData m, int i) => [m.Positions[i * 3], m.Positions[i * 3 + 1], m.Positions[i * 3 + 2]];
    private static float[] N(MeshData m, int i) => [m.Normals[i * 3], m.Normals[i * 3 + 1], m.Normals[i * 3 + 2]];
    private static float[] Sub(float[] a, float[] b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
    private static float[] Cross(float[] a, float[] b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
    private static float Dot(float[] a, float[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
}
