namespace World.Core.Voxel;

/// <summary>
/// The valley's voxels. Chunks are generated from the seed on first access, so a 1 × 1 km world
/// only holds what was touched. Chunks that were ever changed are tracked: only those are stored
/// (everything else is regenerated) and only those enter the state hash.
/// </summary>
public sealed class VoxelWorld : IBlockReader
{
    public const int SizeX = 1024;
    public const int SizeY = 64;
    public const int SizeZ = 1024;

    private readonly Dictionary<ChunkPos, Chunk> _chunks = new();
    private readonly HashSet<ChunkPos> _modified = new();
    private readonly HashSet<ChunkPos> _dirty = new();

    public VoxelWorld(ValleyGenerator generator) => Generator = generator;

    public ValleyGenerator Generator { get; }

    /// <summary>Chunks that differ (or once differed) from the generated state. Sorted for deterministic output.</summary>
    public IEnumerable<ChunkPos> Modified => _modified.Order();

    /// <summary>Chunks changed since the last successful commit.</summary>
    public IReadOnlyCollection<ChunkPos> Dirty => _dirty;

    public int LoadedChunks => _chunks.Count;

    public static bool InBounds(int x, int y, int z) =>
        (uint)x < SizeX && (uint)y < SizeY && (uint)z < SizeZ;

    public Chunk? GetChunk(ChunkPos pos)
    {
        if (!InBounds(pos.X * Chunk.Size, pos.Y * Chunk.Size, pos.Z * Chunk.Size)) return null;
        if (!_chunks.TryGetValue(pos, out var chunk)) _chunks[pos] = chunk = Generator.Generate(pos);
        return chunk;
    }

    /// <summary>Outside the world reads as air.</summary>
    public ushort GetBlock(int x, int y, int z) =>
        InBounds(x, y, z)
            ? GetChunk(ChunkPos.FromWorld(x, y, z))!.Get(ChunkPos.Local(x), ChunkPos.Local(y), ChunkPos.Local(z))
            : Block.Air;

    public ushort GetBlock(BlockPos p) => GetBlock(p.X, p.Y, p.Z);

    /// <summary>Returns false if outside the world or nothing changed.</summary>
    public bool SetBlock(int x, int y, int z, ushort block)
    {
        if (!InBounds(x, y, z)) return false;
        var pos = ChunkPos.FromWorld(x, y, z);
        var chunk = GetChunk(pos)!;
        int lx = ChunkPos.Local(x), ly = ChunkPos.Local(y), lz = ChunkPos.Local(z);
        if (chunk.Get(lx, ly, lz) == block) return false;
        chunk.Set(lx, ly, lz, block);
        _modified.Add(pos);
        _dirty.Add(pos);
        return true;
    }

    /// <summary>Loads a stored chunk (replaces the generated one).</summary>
    internal void Restore(Chunk chunk)
    {
        _chunks[chunk.Position] = chunk;
        _modified.Add(chunk.Position);
    }

    internal void ClearDirty() => _dirty.Clear();
}
