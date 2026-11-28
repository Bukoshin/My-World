using System.IO.Compression;
using LiteNetLib.Utils;
using VoxelCore;

namespace NetSim;

public enum Msg : byte
{
    // client -> server
    Position = 1,      // unreliable sequenced, every tick
    Edit = 2,          // reliable ordered: cmdId, x, y, z, block
    VerifyRequest = 3, // reliable ordered
    // server -> client (all reliable ordered except Players)
    Welcome = 10,
    ChunkData = 11,
    ChunkUnload = 12,
    BlockDelta = 13,
    Ack = 14,
    Players = 15,      // unreliable sequenced
    VerifyReply = 16,
}

public enum EditResult : byte { Applied, Duplicate, Rejected }

public readonly record struct BlockChange(int X, int Y, int Z, ushort Block);

/// <summary>World layout shared by server and clients.</summary>
public static class WorldLayout
{
    public const int SideChunks = 16;            // 512 x 512 m
    public const int HeightChunks = 3;           // 96 m
    public const int MinChunk = -SideChunks / 2; // chunk x/z from -8 to 7
    public const int MaxY = HeightChunks * Chunk.Size - 1;
    public const int HalfExtent = SideChunks * Chunk.Size / 2;

    public static bool InWorld(ChunkPos p) =>
        p.X >= MinChunk && p.X < MinChunk + SideChunks && p.Z >= MinChunk && p.Z < MinChunk + SideChunks && p.Y >= 0 && p.Y < HeightChunks;

    /// <summary>Local coordinate inside a chunk, also for negative world coordinates.</summary>
    public static int Local(int v) => ((v % Chunk.Size) + Chunk.Size) % Chunk.Size;

    /// <summary>Array index of a world position inside its chunk.</summary>
    public static int WorldIndex(int x, int y, int z) => Index(Local(x), Local(y), Local(z));

    public static int Index(int lx, int ly, int lz) => lx + lz * Chunk.Size + ly * Chunk.Size * Chunk.Size;
}

/// <summary>Brotli-compressed raw chunk blocks, plus a stable hash for consistency checks.</summary>
public static class ChunkCodec
{
    public static ushort[] ToArray(Chunk chunk)
    {
        var data = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
        for (var x = 0; x < Chunk.Size; x++)
            data[WorldLayout.Index(x, y, z)] = chunk.Get(x, y, z);
        return data;
    }

    public static byte[] Encode(ushort[] blocks)
    {
        var raw = System.Runtime.InteropServices.MemoryMarshal.AsBytes(blocks.AsSpan());
        var buffer = new byte[BrotliEncoder.GetMaxCompressedLength(raw.Length)];
        if (!BrotliEncoder.TryCompress(raw, buffer, out var written, quality: 4, window: 22))
            throw new InvalidOperationException("Brotli compression failed");
        return buffer[..written];
    }

    public static ushort[] Decode(byte[] data)
    {
        var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        var raw = System.Runtime.InteropServices.MemoryMarshal.AsBytes(blocks.AsSpan());
        if (!BrotliDecoder.TryDecompress(data, raw, out var written) || written != raw.Length)
            throw new InvalidDataException("Corrupt chunk data");
        return blocks;
    }

    /// <summary>FNV-1a 64 over the block ids.</summary>
    public static ulong Hash(ushort[] blocks)
    {
        var h = 14695981039346656037UL;
        foreach (var b in blocks) { h ^= b; h *= 1099511628211UL; }
        return h;
    }
}

public static class Wire
{
    public static void Put(this NetDataWriter w, ChunkPos p) { w.Put((short)p.X); w.Put((short)p.Y); w.Put((short)p.Z); }
    public static ChunkPos GetChunkPos(this NetDataReader r) => new(r.GetShort(), r.GetShort(), r.GetShort());
}

/// <summary>Channel 0: control (welcome, acks, player states). Channels 1..N: world data, by chunk.</summary>
public static class Channels
{
    public const byte Control = 0;
    public const int DefaultWorld = 8;

    public static byte World(ChunkPos p, int worldChannels)
    {
        var h = (uint)(p.X * 73856093 ^ p.Y * 19349663 ^ p.Z * 83492791);
        return (byte)(1 + h % (uint)worldChannels);
    }
}
