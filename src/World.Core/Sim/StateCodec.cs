using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using World.Core.Voxel;

namespace World.Core.Sim;

/// <summary>Serialization of <see cref="SimState"/> and the state hash used to prove "identical after restart".</summary>
public static class StateCodec
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    public static string Serialize(SimState s) => JsonSerializer.Serialize(s, Options);

    public static SimState Deserialize(string json) =>
        JsonSerializer.Deserialize<SimState>(json, Options) ?? throw new InvalidDataException("Empty sim state.");

    /// <summary>
    /// SHA-256 over everything that is persisted: sim document, inventories, command journal, events
    /// and the blocks of every modified chunk. Two worlds with the same hash are the same game state.
    /// </summary>
    public static string Hash(GameWorld w)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Text(string s) => sha.AppendData(Encoding.UTF8.GetBytes(s + "\n"));
        Text($"seed {w.Seed} gen {w.World.Generator.Revision}");
        Text(Serialize(w.Sim));
        foreach (var (actor, block, count) in w.Inventories.All()) if (count != 0) Text($"inv {actor} {block} {count}");
        foreach (var c in w.Commands.All()) Text($"cmd {c.Player} {c.Id} {c.Result.Applied} {(int)c.Result.Error}");
        foreach (var e in w.Events) Text($"evt {e}");
        foreach (var pos in w.World.Modified)
        {
            Text($"chunk {pos}");
            sha.AppendData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(w.World.GetChunk(pos)!.Blocks));
        }
        return Convert.ToHexString(sha.GetHashAndReset());
    }

    /// <summary>Restores a world from stored parts (used by the store; also handy for tests).</summary>
    public static GameWorld Restore(int seed, SimState sim, IEnumerable<Chunk> chunks,
        IEnumerable<(int Actor, ushort Block, int Count)> inventories, IEnumerable<CommandRecord> commands,
        IEnumerable<WorldEvent> events, int generatorVersion = ValleyGenerator.Version)
    {
        var world = new VoxelWorld(new ValleyGenerator(seed, generatorVersion));
        foreach (var c in chunks) world.Restore(c);
        var inv = new Inventories();
        foreach (var (a, b, n) in inventories) inv.Load(a, b, n);
        var log = new CommandLog();
        foreach (var c in commands) log.Load(c);
        return new GameWorld(world, sim, inv, log, events.OrderBy(e => e.Id).ToList());
    }
}
