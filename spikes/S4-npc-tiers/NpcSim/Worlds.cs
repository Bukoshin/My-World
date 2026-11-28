using VoxelCore;

namespace NpcSim;

/// <summary>Test and benchmark worlds shared by the S4 program and the unit tests.</summary>
public static class Worlds
{
    public const int GroundTop = 9;   // top solid block, NPCs stand at y = 10
    public const int TrenchMinX = 60; // trench spans x 60..63 across the whole map
    public const int TrenchMaxX = 63;
    public const int NearBridgeZ = 20;
    public const int FarBridgeZ = 100;

    /// <summary>Generated S1 terrain, chunks y 0..2 (heights 24..72 m), centred on the origin.</summary>
    public static VoxelWorld Generated(int sizeMeters, int seed)
    {
        var generator = new TerrainGenerator(seed);
        var world = new VoxelWorld();
        var side = sizeMeters / Chunk.Size;
        for (var x = 0; x < side; x++)
        for (var z = 0; z < side; z++)
        for (var y = 0; y < 3; y++)
            world.AddChunk(generator.Generate(new ChunkPos(x - side / 2, y, z - side / 2)));
        return world;
    }

    /// <summary>
    /// 128 x 128 m flat ground with a trench (no ground at all) at x 60..63 and two one-block-wide
    /// bridges at z = 20 and z = 100. Covers x/z 0..127.
    /// </summary>
    public static VoxelWorld Bridges()
    {
        var world = new VoxelWorld();
        for (var cx = 0; cx < 4; cx++)
        for (var cz = 0; cz < 4; cz++)
            world.AddChunk(new Chunk(new ChunkPos(cx, 0, cz)));
        for (var x = 0; x < 128; x++)
        for (var z = 0; z < 128; z++)
        {
            var trench = x is >= TrenchMinX and <= TrenchMaxX;
            var bridge = z is NearBridgeZ or FarBridgeZ;
            if (trench && !bridge) continue;
            for (var y = trench ? GroundTop : 0; y <= GroundTop; y++) world.SetBlock(x, y, z, Block.Stone);
        }
        return world;
    }

    /// <summary>Removes the near bridge and returns the changed columns.</summary>
    public static List<(int X, int Z)> DestroyNearBridge(VoxelWorld world)
    {
        var columns = new List<(int X, int Z)>();
        for (var x = TrenchMinX; x <= TrenchMaxX; x++)
        {
            world.SetBlock(x, GroundTop, NearBridgeZ, Block.Air);
            columns.Add((x, NearBridgeZ));
        }
        return columns;
    }
}
