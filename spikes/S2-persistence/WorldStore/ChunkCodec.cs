using System.IO.Compression;
using System.Runtime.InteropServices;
using VoxelCore;

namespace WorldStore;

/// <summary>Chunk blocks ↔ compressed bytes (Brotli). Format version is stored with each blob.</summary>
public static class ChunkCodec
{
    public const int FormatVersion = 1;

    public static byte[] Encode(Chunk chunk)
    {
        var raw = MemoryMarshal.AsBytes(chunk.Snapshot().AsSpan());
        using var output = new MemoryStream();
        using (var brotli = new BrotliStream(output, CompressionLevel.Fastest, leaveOpen: true))
            brotli.Write(raw);
        return output.ToArray();
    }

    public static Chunk Decode(ChunkPos pos, byte[] data)
    {
        var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        var target = MemoryMarshal.AsBytes(blocks.AsSpan());
        using var brotli = new BrotliStream(new MemoryStream(data), CompressionMode.Decompress);
        var read = 0;
        while (read < target.Length)
        {
            var n = brotli.Read(target[read..]);
            if (n == 0) throw new InvalidDataException($"Chunk {pos} is truncated.");
            read += n;
        }
        return Chunk.FromSnapshot(pos, blocks);
    }
}
