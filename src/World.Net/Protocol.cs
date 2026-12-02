using System.IO.Compression;
using System.Runtime.InteropServices;
using LiteNetLib.Utils;
using World.Core.Voxel;

namespace World.Net;

public enum Msg : byte
{
    // client -> server
    Position = 1,   // sequenced, control channel: float x, float z
    Edit = 2,       // reliable ordered: int id, byte kind, int x, short y, int z, ushort block
    Ask = 3,        // reliable ordered: int npc, string question
    // server -> client
    Welcome = 10,   // reliable ordered: int player, int lastCommandId, float x, float z, long tick
    ChunkData = 11, // world channel: pos, bytes
    ChunkUnload = 12,
    BlockDelta = 13, // world channel: long tick, ushort n, n × (int x, short y, int z, ushort block)
    Ack = 14,       // reliable unordered: int id, byte flags, byte error
    Entities = 15,  // sequenced: long tick, players and NPCs in view
    Names = 16,     // reliable ordered: ushort n, n × (int id, byte job, string name)
    Inventory = 17, // reliable ordered: ushort n, n × (ushort block, int count)
    Answer = 18,    // reliable ordered: int npc, string text
}

[Flags]
public enum AckFlags : byte { None = 0, Applied = 1, Duplicate = 2, Expired = 4, Invalid = 8 }

/// <summary>Channel 0: control. Channels 1..N: world data by chunk, so a chunk and its deltas share one ordered channel (S3).</summary>
public static class Channels
{
    public const byte Control = 0;
    public const int World = 8;
    public const byte Count = 1 + World;

    public static byte Of(ChunkPos p)
    {
        var h = (uint)(p.X * 73856093 ^ p.Y * 19349663 ^ p.Z * 83492791);
        return (byte)(1 + h % World);
    }
}

public static class Protocol
{
    public const string Key = "unwritten-realms-slice-1";
    public const int MaxNameLength = 32;
    public const int MaxTextLength = 400;

    // WebSocket entrance (R1). Same messages; these limits are part of the contract for R2.
    public const string WebSocketPath = "/";
    public const int MaxUpgradeHeaderBytes = 8 * 1024;
    /// <summary>Largest message a client may send over WebSocket: a question of 400 characters fits with room.</summary>
    public const int MaxClientMessageBytes = 4 * 1024;

    public static void Put(this NetDataWriter w, ChunkPos p) { w.Put((short)p.X); w.Put((short)p.Y); w.Put((short)p.Z); }
    public static ChunkPos GetChunkPos(this NetDataReader r) => new(r.GetShort(), r.GetShort(), r.GetShort());

    public static byte[] Encode(ReadOnlySpan<ushort> blocks)
    {
        var raw = MemoryMarshal.AsBytes(blocks);
        var buffer = new byte[BrotliEncoder.GetMaxCompressedLength(raw.Length)];
        if (!BrotliEncoder.TryCompress(raw, buffer, out var written, quality: 4, window: 22))
            throw new InvalidOperationException("Brotli compression failed");
        return buffer[..written];
    }

    public static ushort[] Decode(byte[] data)
    {
        var blocks = new ushort[Chunk.Volume];
        if (!BrotliDecoder.TryDecompress(data, MemoryMarshal.AsBytes(blocks.AsSpan()), out var written) || written != Chunk.Volume * 2)
            throw new InvalidDataException("Corrupt chunk data");
        return blocks;
    }

    public static int Index(int x, int y, int z) => ChunkPos.Local(x) + Chunk.Size * (ChunkPos.Local(z) + Chunk.Size * ChunkPos.Local(y));
}
