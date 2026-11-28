using System;
using System.Collections.Generic;

namespace VoxelCore;

/// <summary>Mesh output in chunk-local coordinates. Triangles are clockwise when seen from the front (Godot convention).</summary>
public sealed class MeshData
{
    public List<float> Positions { get; } = new();
    public List<float> Normals { get; } = new();
    /// <summary>Block id per vertex, used by the renderer for colour or texture lookup.</summary>
    public List<ushort> BlockIds { get; } = new();
    public List<int> Indices { get; } = new();

    public int QuadCount => Indices.Count / 6;
    public int TriangleCount => Indices.Count / 3;
}

/// <summary>
/// Greedy meshing: merges coplanar faces of the same block type into large quads.
/// Neighbour chunks are read through the world, so no faces appear at chunk borders between solid voxels.
/// A cut height hides everything at or above it (world y), which produces closed caps for the underground view.
/// </summary>
public static class GreedyMesher
{
    public const int NoCut = int.MaxValue;

    private const int S = Chunk.Size;
    private const int P = S + 2; // padded size: one voxel of neighbour data on each side

    public static MeshData Build(VoxelWorld world, ChunkPos pos, int cutY = NoCut)
    {
        var padded = Pad(world, pos, cutY);
        var mesh = new MeshData();
        var mask = new ushort[S * S];

        for (var d = 0; d < 3; d++)
        {
            int u = (d + 1) % 3, v = (d + 2) % 3;
            foreach (var sign in stackalloc[] { 1, -1 })
            {
                for (var slice = 0; slice < S; slice++)
                {
                    FillMask(padded, mask, d, u, v, slice, sign);
                    EmitQuads(mesh, mask, d, u, v, slice, sign);
                }
            }
        }

        return mesh;
    }

    /// <summary>Copies the chunk plus a one-voxel border from its neighbours, with the cut applied.</summary>
    private static ushort[] Pad(VoxelWorld world, ChunkPos pos, int cutY)
    {
        var padded = new ushort[P * P * P];
        var chunk = world.GetChunk(pos);
        int ox = pos.X * S, oy = pos.Y * S, oz = pos.Z * S;

        for (var y = -1; y <= S; y++)
        {
            var wy = oy + y;
            if (wy >= cutY) continue;
            for (var z = -1; z <= S; z++)
            for (var x = -1; x <= S; x++)
            {
                var inside = chunk != null && Chunk.InBounds(x, y, z);
                var block = inside ? chunk!.Get(x, y, z) : world.GetBlock(ox + x, wy, oz + z);
                padded[PIndex(x, y, z)] = block;
            }
        }

        return padded;
    }

    private static int PIndex(int x, int y, int z) => (x + 1) + P * ((z + 1) + P * (y + 1));

    private static void FillMask(ushort[] padded, ushort[] mask, int d, int u, int v, int slice, int sign)
    {
        Span<int> a = stackalloc int[3];
        for (var j = 0; j < S; j++)
        for (var i = 0; i < S; i++)
        {
            a[d] = slice; a[u] = i; a[v] = j;
            var block = padded[PIndex(a[0], a[1], a[2])];
            a[d] = slice + sign;
            var neighbour = padded[PIndex(a[0], a[1], a[2])];
            mask[i + j * S] = block != Block.Air && neighbour == Block.Air ? block : Block.Air;
        }
    }

    private static void EmitQuads(MeshData mesh, ushort[] mask, int d, int u, int v, int slice, int sign)
    {
        for (var j = 0; j < S; j++)
        {
            for (var i = 0; i < S;)
            {
                var block = mask[i + j * S];
                if (block == Block.Air) { i++; continue; }

                var w = 1;
                while (i + w < S && mask[i + w + j * S] == block) w++;

                var h = 1;
                while (j + h < S && RowMatches(mask, i, j + h, w, block)) h++;

                AddQuad(mesh, d, u, v, slice + (sign > 0 ? 1 : 0), i, j, w, h, sign, block);

                for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                    mask[i + x + (j + y) * S] = Block.Air;
                i += w;
            }
        }
    }

    private static bool RowMatches(ushort[] mask, int i, int j, int w, ushort block)
    {
        for (var x = 0; x < w; x++)
            if (mask[i + x + j * S] != block) return false;
        return true;
    }

    private static void AddQuad(MeshData mesh, int d, int u, int v, int plane, int i, int j, int w, int h, int sign, ushort block)
    {
        // Corners in (u, v) offsets. e_u × e_v = e_d for the cyclic axis order used here.
        // Clockwise front faces need cross(v1 - v0, v2 - v0) to point against the normal,
        // so the corner order flips with the face direction.
        ReadOnlySpan<(int du, int dv)> corners = sign > 0
            ? [(0, 0), (0, h), (w, h), (w, 0)]
            : [(0, 0), (w, 0), (w, h), (0, h)];

        var start = mesh.Positions.Count / 3;
        Span<float> p = stackalloc float[3];
        foreach (var (cu, cv) in corners)
        {
            p[d] = plane; p[u] = i + cu; p[v] = j + cv;
            mesh.Positions.Add(p[0]); mesh.Positions.Add(p[1]); mesh.Positions.Add(p[2]);
            mesh.Normals.Add(d == 0 ? sign : 0);
            mesh.Normals.Add(d == 1 ? sign : 0);
            mesh.Normals.Add(d == 2 ? sign : 0);
            mesh.BlockIds.Add(block);
        }

        mesh.Indices.AddRange([start, start + 1, start + 2, start, start + 2, start + 3]);
    }
}
