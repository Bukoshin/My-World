using VoxelCore;
using Xunit;

public class RaycastTests
{
    private static VoxelWorld World()
    {
        var w = new VoxelWorld();
        w.AddChunk(new Chunk(new ChunkPos(0, 0, 0)));
        return w;
    }

    [Fact]
    public void HitsTopFaceFromAbove()
    {
        var w = World();
        w.SetBlock(4, 2, 4, Block.Stone);

        var hit = VoxelRaycast.Cast(w, 4.5, 20, 4.5, 0, -1, 0, 50);

        Assert.NotNull(hit);
        Assert.Equal((4, 2, 4), (hit!.Value.X, hit.Value.Y, hit.Value.Z));
        Assert.Equal((0, 1, 0), (hit.Value.NormalX, hit.Value.NormalY, hit.Value.NormalZ));
        Assert.Equal((4, 3, 4), hit.Value.PlaceTarget);
    }

    [Fact]
    public void HitsSideFaceDiagonally()
    {
        var w = World();
        w.SetBlock(10, 1, 1, Block.Stone);

        var hit = VoxelRaycast.Cast(w, 0.5, 1.5, 1.5, 1, 0, 0, 50);

        Assert.Equal(10, hit!.Value.X);
        Assert.Equal(-1, hit.Value.NormalX);
    }

    [Fact]
    public void IgnoresBlocksAboveCut()
    {
        var w = World();
        w.SetBlock(4, 10, 4, Block.Stone);
        w.SetBlock(4, 2, 4, Block.Dirt);

        var hit = VoxelRaycast.Cast(w, 4.5, 20, 4.5, 0, -1, 0, 50, cutY: 5);

        Assert.Equal(Block.Dirt, hit!.Value.Block);
    }

    [Fact]
    public void ReturnsNullWhenNothingInRange()
    {
        Assert.Null(VoxelRaycast.Cast(World(), 1.5, 1.5, 1.5, 1, 0, 0, 5));
    }
}
