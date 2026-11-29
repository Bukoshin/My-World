using System;

namespace VoxelCore;

/// <summary>A cube of Size³ voxels, 1 m each. Plain array storage; compression is a persistence concern (S2).</summary>
public sealed class Chunk
{
    public const int Size = 32;
    private const int Volume = Size * Size * Size;

    private readonly ushort[] _blocks = new ushort[Volume];

    public Chunk(ChunkPos position) => Position = position;

    public ChunkPos Position { get; }

    /// <summary>Incremented on every change, so callers can detect stale meshes.</summary>
    public int Version { get; private set; }

    public ushort Get(int x, int y, int z) => _blocks[Index(x, y, z)];

    public void Set(int x, int y, int z, ushort block)
    {
        var i = Index(x, y, z);
        if (_blocks[i] == block) return;
        _blocks[i] = block;
        Version++;
    }

    /// <summary>Fills during generation without counting as a change.</summary>
    internal void SetRaw(int x, int y, int z, ushort block) => _blocks[Index(x, y, z)] = block;

    /// <summary>Copy of all blocks, for persistence.</summary>
    public ushort[] Snapshot() => (ushort[])_blocks.Clone();

    /// <summary>Restores a chunk from <see cref="Snapshot"/> data.</summary>
    public static Chunk FromSnapshot(ChunkPos position, ReadOnlySpan<ushort> blocks)
    {
        if (blocks.Length != Volume) throw new ArgumentException($"Expected {Volume} blocks.", nameof(blocks));
        var chunk = new Chunk(position);
        blocks.CopyTo(chunk._blocks);
        return chunk;
    }

    public static bool InBounds(int x, int y, int z) =>
        (uint)x < Size && (uint)y < Size && (uint)z < Size;

    private static int Index(int x, int y, int z) => x + Size * (z + Size * y);
}

public readonly record struct ChunkPos(int X, int Y, int Z)
{
    public static ChunkPos FromWorld(int wx, int wy, int wz) =>
        new(FloorDiv(wx), FloorDiv(wy), FloorDiv(wz));

    internal static int FloorDiv(int v) => v >= 0 ? v / Chunk.Size : (v - Chunk.Size + 1) / Chunk.Size;

    internal static int Mod(int v) => v - FloorDiv(v) * Chunk.Size;
}
