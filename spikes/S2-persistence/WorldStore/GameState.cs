using VoxelCore;

namespace WorldStore;

/// <summary>
/// Minimal authoritative game state for S2: a voxel area plus player inventories.
/// Mining moves a block into an inventory, placing moves it back, so per block type
/// "blocks in world + items in inventories" is constant. That invariant detects loss and duplication.
/// </summary>
public sealed class GameState
{
    public const int SideChunks = 4;
    public const int HeightChunks = 3;

    private readonly HashSet<ChunkPos> _dirtyChunks = new();
    private readonly HashSet<int> _dirtyPlayers = new();

    public GameState(int seed, VoxelWorld world, Dictionary<int, Dictionary<ushort, int>> inventories, long tick)
    {
        Seed = seed;
        World = world;
        Inventories = inventories;
        Tick = tick;
        Generator = new TerrainGenerator(seed);
    }

    public int Seed { get; }
    public TerrainGenerator Generator { get; }
    public VoxelWorld World { get; }
    public Dictionary<int, Dictionary<ushort, int>> Inventories { get; }
    public long Tick { get; set; }

    public IReadOnlyCollection<ChunkPos> DirtyChunks => _dirtyChunks;
    public IReadOnlyCollection<int> DirtyPlayers => _dirtyPlayers;

    public static IEnumerable<ChunkPos> AreaChunks()
    {
        for (var x = 0; x < SideChunks; x++)
        for (var z = 0; z < SideChunks; z++)
        for (var y = 0; y < HeightChunks; y++)
            yield return new ChunkPos(x, y, z);
    }

    public bool Mine(int player, int x, int y, int z)
    {
        var block = World.GetBlock(x, y, z);
        if (block == Block.Air || World.GetChunk(ChunkPos.FromWorld(x, y, z)) == null) return false;
        World.SetBlock(x, y, z, Block.Air);
        var inv = Inventory(player);
        inv[block] = inv.GetValueOrDefault(block) + 1;
        _dirtyChunks.Add(ChunkPos.FromWorld(x, y, z));
        _dirtyPlayers.Add(player);
        return true;
    }

    public bool Place(int player, int x, int y, int z, ushort block)
    {
        var inv = Inventory(player);
        if (inv.GetValueOrDefault(block) <= 0) return false;
        if (World.GetChunk(ChunkPos.FromWorld(x, y, z)) == null || World.GetBlock(x, y, z) != Block.Air) return false;
        World.SetBlock(x, y, z, block);
        inv[block]--;
        _dirtyChunks.Add(ChunkPos.FromWorld(x, y, z));
        _dirtyPlayers.Add(player);
        return true;
    }

    public void ClearDirty()
    {
        _dirtyChunks.Clear();
        _dirtyPlayers.Clear();
    }

    /// <summary>Per block type: blocks in the area plus items held by players.</summary>
    public Dictionary<ushort, long> CountTotals()
    {
        var totals = new Dictionary<ushort, long>();
        foreach (var chunk in World.Chunks)
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var b = chunk.Get(x, y, z);
                if (b != Block.Air) totals[b] = totals.GetValueOrDefault(b) + 1;
            }

        foreach (var inv in Inventories.Values)
            foreach (var (b, n) in inv)
                totals[b] = totals.GetValueOrDefault(b) + n;
        return totals;
    }

    private Dictionary<ushort, int> Inventory(int player)
    {
        if (!Inventories.TryGetValue(player, out var inv)) Inventories[player] = inv = new Dictionary<ushort, int>();
        return inv;
    }
}
