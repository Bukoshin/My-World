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

    /// <summary>How many processed command results per player are kept for replies to resends.</summary>
    public const int CommandLogWindow = 256;

    private readonly HashSet<ChunkPos> _dirtyChunks = new();
    private readonly HashSet<int> _dirtyPlayers = new();
    private readonly List<CommandRecord> _newCommands = new();  // to be written by the next commit
    private readonly List<CommandRecord> _pendingAcks = new();  // released by the next successful commit
    private readonly Dictionary<int, SortedDictionary<int, CommandResult>> _commandLog;

    public GameState(int seed, VoxelWorld world, Dictionary<int, Dictionary<ushort, int>> inventories, long tick,
        Dictionary<int, SortedDictionary<int, CommandResult>>? commandLog = null)
    {
        _commandLog = commandLog ?? new();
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
    /// <summary>Commands processed since the last commit. Their acks may only be sent after that commit.</summary>
    public IReadOnlyList<CommandRecord> NewCommands => _newCommands;

    /// <summary>Highest processed command id of a player (0 if none).</summary>
    public int LastCommandId(int player) => _commandLog.TryGetValue(player, out var log) && log.Count > 0 ? log.Keys.Max() : 0;

    /// <summary>
    /// Idempotent entry point. Command ids increase per player. A resend (id already processed)
    /// returns the stored result and changes nothing, also after a restart, because ids and
    /// results are committed in the same transaction as their effects.
    /// </summary>
    /// <remarks>
    /// The return value is for game logic only. Acks, also for duplicates and invalid commands,
    /// come exclusively from the list that a successful commit returns, so nothing is confirmed
    /// that is not durable (a duplicate of a not yet committed command waits for that commit too).
    /// </remarks>
    public CommandResult Apply(Command c)
    {
        CommandResult result;
        if (c.Id <= 0 || c.Player < 0)
            result = new CommandResult(false, false, Invalid: true); // never logged, never changes state
        else if (c.Id <= LastCommandId(c.Player))
            result = _commandLog[c.Player].TryGetValue(c.Id, out var old)
                ? old with { Duplicate = true }
                : new CommandResult(false, true, Expired: true); // outside the log window: client must resync, no invented result
        else
        {
            var ok = c.Kind == CommandKind.Mine ? Mine(c.Player, c.X, c.Y, c.Z) : Place(c.Player, c.X, c.Y, c.Z, c.Block);
            result = new CommandResult(ok, false);
            if (!_commandLog.TryGetValue(c.Player, out var playerLog)) _commandLog[c.Player] = playerLog = new();
            playerLog[c.Id] = result;
            while (playerLog.Count > CommandLogWindow) playerLog.Remove(playerLog.Keys.First());
            _newCommands.Add(new CommandRecord(c.Player, c.Id, result));
        }
        _pendingAcks.Add(new CommandRecord(c.Player, c.Id, result));
        return result;
    }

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

    /// <summary>Called by the store only after a successful commit. Returns the commands that may now be acked.</summary>
    public IReadOnlyList<CommandRecord> ClearDirty()
    {
        _dirtyChunks.Clear();
        _dirtyPlayers.Clear();
        var acks = _pendingAcks.ToList();
        _pendingAcks.Clear();
        _newCommands.Clear();
        return acks;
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

public enum CommandKind { Mine, Place }

public readonly record struct Command(int Player, int Id, CommandKind Kind, int X, int Y, int Z, ushort Block = 0);

public readonly record struct CommandResult(bool Applied, bool Duplicate, bool Expired = false, bool Invalid = false);

public readonly record struct CommandRecord(int Player, int Id, CommandResult Result);
