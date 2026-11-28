using VoxelCore;

namespace NpcSim;

/// <summary>
/// 2D walkability derived from the voxel world: for every column the standing height
/// (top solid block with two air blocks above). Neighbouring columns connect if the height
/// differs by at most one block. Edits update only the touched columns, never the whole grid.
/// </summary>
public sealed class NavGrid
{
    public const int NoGround = int.MinValue;

    private readonly VoxelWorld _world;
    private readonly int[] _height;

    public NavGrid(VoxelWorld world, int minX, int minZ, int size, int maxY)
    {
        _world = world;
        MinX = minX; MinZ = minZ; Size = size; MaxY = maxY;
        _height = new int[size * size];
        for (var z = 0; z < size; z++)
        for (var x = 0; x < size; x++)
            UpdateColumn(minX + x, minZ + z);
    }

    public int MinX { get; }
    public int MinZ { get; }
    public int Size { get; }
    public int MaxY { get; }

    public bool Contains(int x, int z) => (uint)(x - MinX) < Size && (uint)(z - MinZ) < Size;

    public int StandHeight(int x, int z) => Contains(x, z) ? _height[(x - MinX) + (z - MinZ) * Size] : NoGround;

    public void UpdateColumn(int x, int z)
    {
        if (!Contains(x, z)) return;
        var h = NoGround;
        for (var y = MaxY; y >= 0; y--)
        {
            if (_world.GetBlock(x, y, z) == Block.Air) continue;
            if (_world.GetBlock(x, y + 1, z) == Block.Air && _world.GetBlock(x, y + 2, z) == Block.Air) h = y + 1;
            break;
        }
        _height[(x - MinX) + (z - MinZ) * Size] = h;
    }

    public bool CanStep(int fromX, int fromZ, int toX, int toZ)
    {
        int a = StandHeight(fromX, fromZ), b = StandHeight(toX, toZ);
        return a != NoGround && b != NoGround && Math.Abs(a - b) <= 1;
    }
}
