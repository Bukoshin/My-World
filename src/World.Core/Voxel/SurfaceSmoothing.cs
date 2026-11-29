using System.Numerics;

namespace World.Core.Voxel;

/// <summary>Rounds a one-block transition between exposed terrain columns. Shared corners
/// are derived from the same four world columns on either side of a chunk boundary.</summary>
internal sealed class SurfaceSmoothing(IBlockReader world, ChunkPos chunk)
{
    private readonly int _originX = chunk.X * Chunk.Size;
    private readonly int _originY = chunk.Y * Chunk.Size;
    private readonly int _originZ = chunk.Z * Chunk.Size;
    private readonly Dictionary<Point, int> _tops = new();
    private readonly Dictionary<Point, float?> _corners = new();

    private int Top(int x, int z)
    {
        var key = new Point(x, z);
        if (_tops.TryGetValue(key, out var top)) return top;

        top = -1;
        if (VoxelWorld.InBounds(x, 0, z))
        {
            for (var y = VoxelWorld.SizeY - 1; y > 0; y--)
            {
                var material = world.GetBlock(x, y, z);
                if (material == Block.Air) continue;
                if (material is Block.Grass or Block.Dirt or Block.Sand or Block.Gravel &&
                    Block.IsTerrain(world.GetBlock(x, y - 1, z)))
                    top = y;
                break;
            }
        }
        _tops.Add(key, top);
        return top;
    }

    private float? Corner(int x, int z)
    {
        var key = new Point(x, z);
        if (_corners.TryGetValue(key, out var result)) return result;
        var a = Top(x - 1, z - 1);
        var b = Top(x, z - 1);
        var c = Top(x - 1, z);
        var d = Top(x, z);
        var low = Math.Min(Math.Min(a, b), Math.Min(c, d));
        var high = Math.Max(Math.Max(a, b), Math.Max(c, d));
        result = low >= 0 && high == low + 1 ? low + 1.5f - _originY : null;
        _corners.Add(key, result);
        return result;
    }

    internal bool TryEmit(MeshData mesh, int axis, int u, int v, int slice, int i, int j, int sign, ushort block)
    {
        if (axis == 1 && sign < 0 || block is not (Block.Grass or Block.Dirt or Block.Sand or Block.Gravel))
            return false;
        Span<int> cell = stackalloc int[3];
        cell[axis] = slice;
        cell[u] = i;
        cell[v] = j;
        int x = _originX + cell[0], y = _originY + cell[1], z = _originZ + cell[2];
        if (Top(x, z) != y) return false;

        var lowerSide = axis != 1 && Top(x + (axis == 0 ? sign : 0), z + (axis == 2 ? sign : 0)) == y - 1;
        ReadOnlySpan<(int U, int V)> order = sign > 0
            ? [(0, 0), (0, 1), (1, 1), (1, 0)]
            : [(0, 0), (1, 0), (1, 1), (0, 1)];
        Span<Vector3> corners = stackalloc Vector3[4];
        Span<float> point = stackalloc float[3];
        var changed = false;
        for (var k = 0; k < 4; k++)
        {
            point[axis] = slice + (sign > 0 ? 1 : 0);
            point[u] = i + order[k].U;
            point[v] = j + order[k].V;
            if ((point[1] > cell[1] || lowerSide) &&
                Corner(_originX + (int)point[0], _originZ + (int)point[2]) is { } height)
            {
                point[1] = height;
                changed = true;
            }
            corners[k] = new Vector3(point[0], point[1], point[2]);
        }
        if (!changed) return false;

        AddTriangle(mesh, corners[0], corners[1], corners[2], block);
        AddTriangle(mesh, corners[0], corners[2], corners[3], block);
        return true;
    }

    private static void AddTriangle(MeshData mesh, Vector3 a, Vector3 b, Vector3 c, ushort block)
    {
        var cross = Vector3.Cross(c - a, b - a);
        if (cross.LengthSquared() < 0.0001f) return;
        var normal = Vector3.Normalize(cross);
        var start = mesh.Positions.Count / 3;
        foreach (var point in (ReadOnlySpan<Vector3>)[a, b, c])
        {
            mesh.Positions.Add(point.X);
            mesh.Positions.Add(point.Y);
            mesh.Positions.Add(point.Z);
            mesh.Normals.Add(normal.X);
            mesh.Normals.Add(normal.Y);
            mesh.Normals.Add(normal.Z);
            mesh.BlockIds.Add(block);
        }
        mesh.Indices.Add(start);
        mesh.Indices.Add(start + 1);
        mesh.Indices.Add(start + 2);
    }
}
