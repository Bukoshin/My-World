using System.Collections.Generic;

namespace VoxelCore;

/// <summary>Holds loaded chunks and turns world coordinates into chunk access.</summary>
public sealed class VoxelWorld
{
    private readonly Dictionary<ChunkPos, Chunk> _chunks = new();

    public IReadOnlyCollection<Chunk> Chunks => _chunks.Values;

    public Chunk? GetChunk(ChunkPos pos) => _chunks.GetValueOrDefault(pos);

    public void AddChunk(Chunk chunk) => _chunks[chunk.Position] = chunk;

    /// <summary>Unloaded space reads as air.</summary>
    public ushort GetBlock(int wx, int wy, int wz)
    {
        var chunk = GetChunk(ChunkPos.FromWorld(wx, wy, wz));
        return chunk?.Get(ChunkPos.Mod(wx), ChunkPos.Mod(wy), ChunkPos.Mod(wz)) ?? Block.Air;
    }

    /// <summary>
    /// Sets a block and returns every chunk whose mesh is now stale: the owning chunk,
    /// plus neighbours when the block lies on a chunk face (their border faces change).
    /// Returns an empty list if the chunk is not loaded or nothing changed.
    /// </summary>
    public IReadOnlyList<ChunkPos> SetBlock(int wx, int wy, int wz, ushort block)
    {
        var pos = ChunkPos.FromWorld(wx, wy, wz);
        var chunk = GetChunk(pos);
        if (chunk == null) return [];

        int lx = ChunkPos.Mod(wx), ly = ChunkPos.Mod(wy), lz = ChunkPos.Mod(wz);
        if (chunk.Get(lx, ly, lz) == block) return [];
        chunk.Set(lx, ly, lz, block);

        var dirty = new List<ChunkPos> { pos };
        const int last = Chunk.Size - 1;
        AddIfLoaded(dirty, lx == 0, pos with { X = pos.X - 1 });
        AddIfLoaded(dirty, lx == last, pos with { X = pos.X + 1 });
        AddIfLoaded(dirty, ly == 0, pos with { Y = pos.Y - 1 });
        AddIfLoaded(dirty, ly == last, pos with { Y = pos.Y + 1 });
        AddIfLoaded(dirty, lz == 0, pos with { Z = pos.Z - 1 });
        AddIfLoaded(dirty, lz == last, pos with { Z = pos.Z + 1 });
        return dirty;
    }

    private void AddIfLoaded(List<ChunkPos> list, bool condition, ChunkPos pos)
    {
        if (condition && _chunks.ContainsKey(pos)) list.Add(pos);
    }
}
