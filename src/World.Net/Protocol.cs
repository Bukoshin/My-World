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
    LeapRequest = 4, // reliable ordered: float directionX, float directionZ
    Ask = 3,        // reliable ordered: int npc, string question
    // server -> client
    Welcome = 10,   // reliable ordered: int player, int lastCommandId, float x, float z, short feetY, long tick, byte people, byte look
    ChunkData = 11, // world channel: pos, bytes
    ChunkUnload = 12,
    BlockDelta = 13, // world channel: long tick, ushort n, n × (int x, short y, int z, ushort block)
    Ack = 14,       // reliable unordered: int id, byte flags, byte error
    Entities = 15,  // sequenced: long tick, players and NPCs in view, then ushort n, n × (int id, byte species, short x, short z, int owner, byte bond, byte produce)
    Names = 16,     // reliable ordered: ushort n, n × (int id, byte job, string name, byte people, byte look)
    Inventory = 17, // reliable ordered: ushort n, n × (ushort block, int count)
    Answer = 18,    // reliable ordered: int npc, string text
    LeapStart = 20, // reliable ordered: bool accepted, then start and landing if accepted
    LeapEnd = 21, // reliable ordered: float x, short feetY, float z
    TreeFall = 19,  // after commit: long tick, short x/y/z, signed byte dx/dz, byte segment count, segment positions (short x/y/z)
}

public readonly record struct TreeFallView(long Tick, BlockPos Trunk, Point Direction, IReadOnlyList<BlockPos> Landing);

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

public enum PlayerPose : byte { Standing, Kneeling, Sliding }

public static class Protocol
{
    public const string Key = "unwritten-realms-slice-29-preview";
    public const int MaxNameLength = 32;
    public const int MaxTextLength = 400;
    /// <summary>Job byte in <see cref="Msg.Names"/> that marks a player instead of an NPC.</summary>
    public const byte PlayerJob = 255;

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
