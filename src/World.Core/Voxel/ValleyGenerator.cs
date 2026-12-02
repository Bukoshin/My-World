namespace World.Core.Voxel;

/// <summary>
/// "Das Tal": a 1 × 1 km valley with a river running north–south, a wooden bridge at the village,
/// a ford further south, a forest on the east bank, mountains, lakes and a southern coast.
/// Integer arithmetic only, so every platform (x86-64, ARM64) generates bit-identical terrain.
/// The version is stored per world; changing the output requires a new version.
/// </summary>
public sealed class ValleyGenerator
{
    public const int LegacyVersion = 1;
    public const int Version = 2;

    public const int WaterLevel = 22;      // top water block
    public const int BankTop = 23;          // top solid block of the flat river banks
    public const int RiverHalfWidth = 4;    // river columns: |x - RiverX(z)| <= 4
    public const int FloodPlain = 12;       // flat bank up to this distance from the river axis
    public const int BridgeZ = 500;         // bridge deck spans z 499..501
    public const int FordZ = 640;           // ford spans z 638..642
    public const int FordHalfWidth = 2;
    public const int TreeSpacing = 7;

    public ValleyGenerator(int seed, int revision = Version)
    {
        if (revision is not (LegacyVersion or Version))
            throw new ArgumentOutOfRangeException(nameof(revision));
        Seed = seed;
        Revision = revision;
        var bridge = BridgeSpan();
        BridgeMinX = bridge.MinX;
        BridgeMaxX = bridge.MaxX;
        var rx = RiverX(BridgeZ);
        Forest = (rx + 60, 420, rx + 140, 560);
    }

    public int Seed { get; }
    public int Revision { get; }
    public int BridgeMinX { get; }
    public int BridgeMaxX { get; }

    /// <summary>Forest rectangle on the east bank (min inclusive, max exclusive).</summary>
    public (int MinX, int MinZ, int MaxX, int MaxZ) Forest { get; }

    /// <summary>River axis: 520 ± 40 m, smooth meander from integer value noise.</summary>
    public int RiverX(int z) => 520 + (Noise1(z, 160, Seed ^ 0x51F3) - 512) * 40 / 512;

    public int DistanceToRiver(int x, int z) => Math.Abs(x - RiverX(z));

    public bool IsRiver(int x, int z) => DistanceToRiver(x, z) <= RiverHalfWidth;

    public bool IsFord(int x, int z) => IsRiver(x, z) && Math.Abs(z - FordZ) <= FordHalfWidth;

    /// <summary>Top solid block of the terrain column (without trees and bridge).</summary>
    public int SurfaceHeight(int x, int z) => TerrainColumn(x, z).Top;

    private (int Top, int Water) TerrainColumn(int x, int z)
    {
        var d = DistanceToRiver(x, z);
        var river = d <= RiverHalfWidth;
        var inland = d - FloodPlain;
        var original = river ? (Math.Abs(z - FordZ) <= FordHalfWidth ? WaterLevel : WaterLevel - 3)
            : inland <= 0 ? BankTop
            : Math.Min(58, BankTop + inland / 14 + Noise2(x, z, 64, Seed) * 6 / 1024 * Math.Min(inland, 24) / 24);
        if (Revision == LegacyVersion)
            return (original, river ? WaterLevel : -1);

        if (z >= 770)
        {
            var shore = 868 + (Noise1(x, 160, Seed ^ 0xC047) - 512) / 18;
            var coastalHeight = Math.Clamp(WaterLevel + (shore - z) / 6, 6, 39);
            var blend = Math.Clamp((z - 770) * 1024 / 100, 0, 1024);
            var top = original + (coastalHeight - original) * blend / 1024;
            return (river ? Math.Min(top, original) : top, WaterLevel);
        }

        if (inland <= 0) return (original, river ? WaterLevel : -1);
        var distanceFromStart = Math.Max(Math.Max(350 - x, x - 705), 330 - z);
        var outer = Math.Clamp(distanceFromStart * 1024 / 75, 0, 1024);
        if (outer == 0) return (original, -1);

        var west = Math.Max(Relief(x, z, 115, 145, 145, 165), Relief(x, z, 232, 90, 130, 120));
        var east = Math.Max(Relief(x, z, 892, 215, 138, 205), Relief(x, z, 952, 382, 124, 170));
        var foothills = 30 + Noise2(x, z, 90, Seed ^ 0xB179) * 7 / 1024;
        var highlands = Math.Min(60, foothills + Math.Max(west, east) * 28 / 1024);
        var land = original + (highlands - original) * outer / 1024;

        var lake = Math.Max(Relief(x, z, 205, 385, 110, 82), Relief(x, z, 857, 613, 98, 117));
        const int lakeLevel = 28;
        if (lake == 0) return (land, -1);
        var basin = lakeLevel + (520 - lake) / 36;
        return (Math.Min(land, basin), lakeLevel);
    }

    private static int Relief(int x, int z, int centerX, int centerZ, int radiusX, int radiusZ)
    {
        var dx = (x - centerX) * 32 / radiusX;
        var dz = (z - centerZ) * 32 / radiusZ;
        return Math.Max(0, 1024 - dx * dx - dz * dz);
    }

    /// <summary>The planned bridge: planks at y = BankTop across the river, three blocks wide.</summary>
    public IEnumerable<BlockPos> BridgeBlocks()
    {
        for (var z = BridgeZ - 1; z <= BridgeZ + 1; z++)
        for (var x = BridgeMinX; x <= BridgeMaxX; x++)
            yield return new BlockPos(x, BankTop, z);
    }

    /// <summary>Trunk positions of all trees, deterministic, ordered by z then x.</summary>
    public IEnumerable<Point> Trees()
    {
        var (minX, minZ, maxX, maxZ) = Forest;
        for (var cz = minZ / TreeSpacing; cz * TreeSpacing < maxZ; cz++)
        for (var cx = minX / TreeSpacing; cx * TreeSpacing < maxX; cx++)
            if (TreeInCell(cx, cz) is { } t && t.X >= minX && t.X < maxX && t.Z >= minZ && t.Z < maxZ)
                yield return t;
    }

    /// <summary>Blocks of the tree with the given trunk: 4 logs, a ring of leaves at the top log, a 3 × 3 crown above.</summary>
    public IEnumerable<(BlockPos Pos, ushort Block)> TreeBlocks(Point trunk, bool layered = false)
    {
        var top = SurfaceHeight(trunk.X, trunk.Z);
        if (layered)
        {
            for (var y = top + 1; y <= top + 5; y++) yield return (new BlockPos(trunk.X, y, trunk.Z), Block.Log);
            for (var layer = 0; layer < 4; layer++)
            {
                var radius = layer == 0 ? 1 : 3 - layer;
                for (var dz = -radius; dz <= radius; dz++)
                for (var dx = -radius; dx <= radius; dx++)
                {
                    if (Math.Abs(dx) + Math.Abs(dz) > radius + 1 || (layer < 2 && dx == 0 && dz == 0)) continue;
                    yield return (new BlockPos(trunk.X + dx, top + 4 + layer, trunk.Z + dz), Block.Leaves);
                }
            }
            yield break;
        }
        for (var y = top + 1; y <= top + 4; y++) yield return (new BlockPos(trunk.X, y, trunk.Z), Block.Log);
        for (var dz = -1; dz <= 1; dz++)
        for (var dx = -1; dx <= 1; dx++)
        {
            if (dx != 0 || dz != 0) yield return (new BlockPos(trunk.X + dx, top + 4, trunk.Z + dz), Block.Leaves);
            yield return (new BlockPos(trunk.X + dx, top + 5, trunk.Z + dz), Block.Leaves);
        }
    }

    public Chunk Generate(ChunkPos pos)
    {
        var chunk = new Chunk(pos);
        int ox = pos.X * Chunk.Size, oy = pos.Y * Chunk.Size, oz = pos.Z * Chunk.Size;

        for (var lz = 0; lz < Chunk.Size; lz++)
        for (var lx = 0; lx < Chunk.Size; lx++)
        {
            int x = ox + lx, z = oz + lz;
            var (top, water) = TerrainColumn(x, z);
            var d = DistanceToRiver(x, z);
            var river = d <= RiverHalfWidth;
            for (var ly = 0; ly < Chunk.Size; ly++)
            {
                var y = oy + ly;
                ushort b;
                if (y > top) b = y <= water ? Block.Water : Block.Air;
                else if (river) b = IsFord(x, z) && y == top ? Block.Gravel : y >= top - 1 ? Block.Sand : Block.Stone;
                else if (y == top) b = d <= RiverHalfWidth + 2 || top <= water + 1 ? Block.Sand
                    : Revision != LegacyVersion && top >= 52 ? Block.Stone : Block.Grass;
                else b = y >= top - 3 ? Block.Dirt : Block.Stone;
                if (b != Block.Air) chunk.SetRaw(lx, ly, lz, b);
            }
        }

        // Bridge deck.
        foreach (var p in BridgeBlocks()) SetIfInside(chunk, p, Block.Planks);

        // Trees whose crown can reach into this chunk.
        var (fMinX, fMinZ, fMaxX, fMaxZ) = Forest;
        if (ox + Chunk.Size + 1 >= fMinX && ox - 1 < fMaxX && oz + Chunk.Size + 1 >= fMinZ && oz - 1 < fMaxZ)
            foreach (var t in Trees())
            {
                if (t.X < ox - 1 || t.X > ox + Chunk.Size || t.Z < oz - 1 || t.Z > oz + Chunk.Size) continue;
                foreach (var (p, b) in TreeBlocks(t)) SetIfInside(chunk, p, b);
            }

        return chunk;
    }

    private Point? TreeInCell(int cx, int cz)
    {
        var h = Hash(cx, cz, Seed ^ 0x7EE5);
        if (h % 3 == 0) return null; // about two thirds of the cells hold a tree
        var x = cx * TreeSpacing + 1 + (int)(h >> 4 & 3);
        var z = cz * TreeSpacing + 1 + (int)(h >> 6 & 3);
        return DistanceToRiver(x, z) > FloodPlain ? new Point(x, z) : null;
    }

    private static void SetIfInside(Chunk chunk, BlockPos p, ushort b)
    {
        int lx = p.X - chunk.Position.X * Chunk.Size, ly = p.Y - chunk.Position.Y * Chunk.Size, lz = p.Z - chunk.Position.Z * Chunk.Size;
        if ((uint)lx < Chunk.Size && (uint)ly < Chunk.Size && (uint)lz < Chunk.Size) chunk.SetRaw(lx, ly, lz, b);
    }

    private (int MinX, int MaxX) BridgeSpan()
    {
        int min = int.MaxValue, max = int.MinValue;
        for (var z = BridgeZ - 1; z <= BridgeZ + 1; z++)
        {
            min = Math.Min(min, RiverX(z) - RiverHalfWidth - 1);
            max = Math.Max(max, RiverX(z) + RiverHalfWidth + 1);
        }
        return (min, max);
    }

    internal static uint Hash(int x, int z, int seed)
    {
        unchecked
        {
            var h = (uint)seed * 0x9E3779B1u ^ (uint)x * 0x85EBCA77u ^ (uint)z * 0xC2B2AE3Du;
            h ^= h >> 15; h *= 0x2C1B3C6Du;
            h ^= h >> 12; h *= 0x297A2D39u;
            h ^= h >> 15;
            return h;
        }
    }

    /// <summary>Smoothed value noise in 0..1023, fixed point.</summary>
    internal static int Noise2(int x, int z, int cell, int seed)
    {
        int cx = FloorDiv(x, cell), cz = FloorDiv(z, cell);
        int fx = Smooth((x - cx * cell) * 1024 / cell), fz = Smooth((z - cz * cell) * 1024 / cell);
        int a = Lattice(cx, cz, seed), b = Lattice(cx + 1, cz, seed);
        int c = Lattice(cx, cz + 1, seed), d = Lattice(cx + 1, cz + 1, seed);
        var ab = a + (b - a) * fx / 1024;
        var cd = c + (d - c) * fx / 1024;
        return ab + (cd - ab) * fz / 1024;
    }

    private static int Noise1(int v, int cell, int seed)
    {
        var c = FloorDiv(v, cell);
        var f = Smooth((v - c * cell) * 1024 / cell);
        int a = Lattice(c, 0, seed), b = Lattice(c + 1, 0, seed);
        return a + (b - a) * f / 1024;
    }

    private static int Lattice(int x, int z, int seed) => (int)(Hash(x, z, seed) & 1023);

    private static int Smooth(int f) => (int)((long)f * f * (3 * 1024 - 2 * f) / (1024L * 1024));

    private static int FloorDiv(int v, int d) => v >= 0 ? v / d : (v - d + 1) / d;
}
