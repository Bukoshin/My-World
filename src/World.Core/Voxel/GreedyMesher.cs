namespace World.Core.Voxel;

/// <summary>Mesh output in chunk-local coordinates. Triangles are clockwise seen from the front (Godot convention).</summary>
public sealed class MeshData
{
    public List<float> Positions { get; } = new();
    public List<float> Normals { get; } = new();
    /// <summary>Block id per vertex, for colour or texture lookup.</summary>
    public List<ushort> BlockIds { get; } = new();
    public List<int> Indices { get; } = new();

    public int QuadCount => Indices.Count / 6;
}

/// <summary>
/// Greedy meshing (from S1): merges coplanar faces of the same block into large quads. Neighbour
/// chunks are read through the reader, so there are no faces between solid blocks at chunk borders.
/// Water gets its own mesh (transparent material); solid faces under water stay visible.
/// A cut height hides everything at or above it, producing closed caps for the underground view.
/// </summary>
public static class GreedyMesher
{
    public const int NoCut = int.MaxValue;

    private const int S = Chunk.Size;
    private const int P = S + 2;

    public static (MeshData Opaque, MeshData Water) Build(IBlockReader world, ChunkPos pos, int cutY = NoCut, bool smoothGround = false)
    {
        var padded = Pad(world, pos, cutY);
        var opaque = new MeshData();
        var water = new MeshData();
        var mask = new ushort[S * S];
        var smoothing = smoothGround && cutY == NoCut ? new SurfaceSmoothing(world, pos) : null;
        for (var d = 0; d < 3; d++)
        {
            int u = (d + 1) % 3, v = (d + 2) % 3;
            foreach (var sign in stackalloc[] { 1, -1 })
                for (var slice = 0; slice < S; slice++)
                {
                    FillMask(padded, mask, d, u, v, slice, sign, opaque, smoothing);
                    EmitQuads(opaque, water, mask, d, u, v, slice, sign, deformLeaves: smoothing != null);
                }
        }
        Span<float> low = stackalloc float[3];
        Span<float> high = stackalloc float[3];
        for (var y = 0; y < S; y++)
        for (var z = 0; z < S; z++)
        for (var x = 0; x < S; x++)
        {
            var block = padded[PIndex(x, y, z)];
            if (!Block.IsHalfTimber(block)) continue;
            low[0] = block == Block.RailX ? x : x + 0.25f;
            low[1] = y;
            low[2] = block == Block.RailZ ? z : z + 0.25f;
            high[0] = block == Block.RailX ? x + 1f : x + 0.75f;
            high[1] = y + 0.5f;
            high[2] = block == Block.RailZ ? z + 1f : z + 0.75f;
            for (var d = 0; d < 3; d++)
            {
                int u = (d + 1) % 3, v = (d + 2) % 3;
                AddQuad(opaque, d, u, v, low[d], low[u], low[v], high[u] - low[u], high[v] - low[v], -1, block);
                AddQuad(opaque, d, u, v, high[d], low[u], low[v], high[u] - low[u], high[v] - low[v], 1, block);
            }
        }
        return (opaque, water);
    }

    private static ushort[] Pad(IBlockReader world, ChunkPos pos, int cutY)
    {
        var padded = new ushort[P * P * P];
        int ox = pos.X * S, oy = pos.Y * S, oz = pos.Z * S;
        for (var y = -1; y <= S; y++)
        {
            if (oy + y >= cutY) continue;
            for (var z = -1; z <= S; z++)
            for (var x = -1; x <= S; x++)
                padded[PIndex(x, y, z)] = world.GetBlock(ox + x, oy + y, oz + z);
        }
        return padded;
    }

    private static int PIndex(int x, int y, int z) => (x + 1) + P * ((z + 1) + P * (y + 1));

    /// <summary>A face is visible if the neighbour differs and does not hide it.</summary>
    internal static bool FaceVisible(ushort block, ushort neighbour) =>
        block != Block.Air && !Block.IsHalfTimber(block) && neighbour != block && !(Block.IsOpaque(neighbour) && !Block.IsHalfTimber(neighbour) && block != Block.Water) && !(block == Block.Water && neighbour != Block.Air);

    private static void FillMask(ushort[] padded, ushort[] mask, int d, int u, int v, int slice, int sign, MeshData opaque, SurfaceSmoothing? smoothing)
    {
        Span<int> a = stackalloc int[3];
        for (var j = 0; j < S; j++)
        for (var i = 0; i < S; i++)
        {
            a[d] = slice; a[u] = i; a[v] = j;
            var block = padded[PIndex(a[0], a[1], a[2])];
            a[d] = slice + sign;
            var neighbour = padded[PIndex(a[0], a[1], a[2])];
            mask[i + j * S] = FaceVisible(block, neighbour) &&
                smoothing?.TryEmit(opaque, d, u, v, slice, i, j, sign, block) != true ? block : Block.Air;
        }
    }

    private static void EmitQuads(MeshData opaque, MeshData water, ushort[] mask, int d, int u, int v, int slice, int sign, bool deformLeaves)
    {
        for (var j = 0; j < S; j++)
            for (var i = 0; i < S;)
            {
                var block = mask[i + j * S];
                if (block == Block.Air) { i++; continue; }
                if (deformLeaves && block == Block.Leaves)
                {
                    var plane = slice + (sign > 0 ? 1 : 0);
                    // Extra vertices let the foliage shader change the silhouette with matching edges.
                    for (var row = 0; row < 2; row++)
                    for (var column = 0; column < 2; column++)
                        AddQuad(opaque, d, u, v, plane, i + column * 0.5f, j + row * 0.5f, 0.5f, 0.5f, sign, block);
                    i++;
                    continue;
                }
                var w = 1;
                while (i + w < S && mask[i + w + j * S] == block) w++;
                var h = 1;
                while (j + h < S && RowMatches(mask, i, j + h, w, block)) h++;
                AddQuad(block == Block.Water ? water : opaque, d, u, v, slice + (sign > 0 ? 1 : 0), i, j, w, h, sign, block);
                for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                    mask[i + x + (j + y) * S] = Block.Air;
                i += w;
            }
    }

    private static bool RowMatches(ushort[] mask, int i, int j, int w, ushort block)
    {
        for (var x = 0; x < w; x++)
            if (mask[i + x + j * S] != block) return false;
        return true;
    }

    private static void AddQuad(MeshData mesh, int d, int u, int v, float plane, float i, float j, float w, float h, int sign, ushort block)
    {
        // e_u × e_v = e_d for the cyclic axis order; clockwise front faces need the corner order to flip with the face direction.
        ReadOnlySpan<(float du, float dv)> corners = sign > 0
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
