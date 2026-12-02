using World.Core.Voxel;

namespace World.Core.Nav;

public static class Walkability
{
    public const int NoGround = int.MinValue;

    /// <summary>
    /// Height an actor stands at in this column (one above the top solid block), or <see cref="NoGround"/>.
    /// Leaves and thatch are overhead cover. Navigation checks the headroom below them.
    /// Water or a tree trunk on top makes the column unwalkable. Two air blocks of headroom are required.
    /// </summary>
    public static int StandHeight(IBlockReader world, int x, int z)
    {
        var air = 0;
        for (var y = VoxelWorld.SizeY - 1; y >= 0; y--)
        {
            var b = world.GetBlock(x, y, z);
            if (b == Block.Air) { air++; continue; }
            if (b is Block.Leaves or Block.Thatch) { air = 0; continue; }
            if (b is Block.Water or Block.Log or Block.Brace or Block.FallenLog || Block.IsHalfTimber(b)) return NoGround;
            return air >= 2 ? y + 1 : NoGround;
        }
        return NoGround;
    }

    public static bool CanStandAt(IBlockReader world, int x, int y, int z, bool lowProfile = false) =>
        y > 0 && VoxelWorld.InBounds(x, y + 1, z) &&
        IsFloor(world.GetBlock(x, y - 1, z)) &&
        world.GetBlock(x, y, z) == Block.Air && (lowProfile || world.GetBlock(x, y + 1, z) == Block.Air);

    public static float JumpClearance(IBlockReader world, int x, int y, int z) =>
        world.GetBlock(x, y + 2, z) == Block.Air ? 0.85f : 0.25f;

    public static int StepHeight(IBlockReader world, int x, int z, int fromY, bool lowProfile = false)
    {
        if (CanStandAt(world, x, fromY, z, lowProfile)) return fromY;
        if (CanStandAt(world, x, fromY - 1, z, lowProfile)) return fromY - 1;
        return CanStandAt(world, x, fromY + 1, z, lowProfile) ? fromY + 1 : NoGround;
    }

    public static int SettleHeight(IBlockReader world, int x, int z, int fromY, bool lowProfile = false)
    {
        if (CanStandAt(world, x, fromY + 1, z, lowProfile)) return fromY + 1;
        for (var y = fromY; y > 0; y--)
        {
            if (CanStandAt(world, x, y, z, lowProfile)) return y;
            if (world.GetBlock(x, y, z) is not Block.Air) break;
        }
        return NoGround;
    }

    private static bool IsFloor(ushort block) => Block.IsSolid(block) && !Block.IsHalfTimber(block) && block is not (Block.Log or Block.Brace or Block.FallenLog or Block.Thatch);
}

/// <summary>
/// Cached walkability for the simulated window of the valley (village, both banks, bridge and ford).
/// Neighbouring columns connect if the standing height differs by at most one block.
/// Edits update only the touched column. Routes leaving the window need the hierarchical
/// planner of phase 5; the slice keeps all NPC errands inside it.
/// </summary>
public sealed class NavGrid
{
    private readonly VoxelWorld _world;
    private readonly int[] _height;

    /// <summary>Raw standing heights, row major (x + z * Size), for the pathfinder's inner loop.</summary>
    internal int[] Heights => _height;

    public NavGrid(VoxelWorld world, int minX, int minZ, int size)
    {
        _world = world;
        MinX = minX; MinZ = minZ; Size = size;
        _height = new int[size * size];
        for (var z = 0; z < size; z++)
        for (var x = 0; x < size; x++)
            _height[x + z * size] = Walkability.StandHeight(world, minX + x, minZ + z);
    }

    public int MinX { get; }
    public int MinZ { get; }
    public int Size { get; }

    public bool Contains(Point p) => (uint)(p.X - MinX) < Size && (uint)(p.Z - MinZ) < Size;

    internal int Index(Point p) => (p.X - MinX) + (p.Z - MinZ) * Size;

    internal Point FromIndex(int i) => new(MinX + i % Size, MinZ + i / Size);

    public int StandHeight(Point p) => Contains(p) ? _height[Index(p)] : Walkability.NoGround;

    public bool IsWalkable(Point p) => StandHeight(p) != Walkability.NoGround;

    public void UpdateColumn(Point p)
    {
        if (Contains(p)) _height[Index(p)] = Walkability.StandHeight(_world, p.X, p.Z);
    }

    public bool CanStep(Point from, Point to)
    {
        int a = StandHeight(from), b = StandHeight(to);
        return a != Walkability.NoGround && b != Walkability.NoGround && Math.Abs(a - b) <= 1;
    }
}
