using World.Core.Scenarios;
using World.Core.Sim;
using World.Core.Voxel;
using World.Persistence;
using Xunit;

namespace World.Tests;

public sealed class TempDir : IDisposable
{
    public TempDir() => Directory.CreateDirectory(Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "world-tests-" + Guid.NewGuid().ToString("N")));
    public string Path { get; }
    public string Db => System.IO.Path.Combine(Path, "world.db");
    public void Dispose() { try { Directory.Delete(Path, true); } catch (IOException) { } }
}

public class RestartTests
{
    /// <summary>Reference run without a store: the state hash after every step.</summary>
    private static List<string> ReferenceHashes(int ticks)
    {
        var w = GameWorld.CreateNew(42);
        BridgeGate.Setup(w);
        var hashes = new List<string> { StateCodec.Hash(w) };
        for (var t = 0; t < ticks; t++) { BridgeGate.Step(w); hashes.Add(StateCodec.Hash(w)); }
        return hashes;
    }

    [Theory]
    [InlineData(70)]   // right after the destruction
    [InlineData(400)]  // during the repair chain
    [InlineData(1200)] // after the repair
    public void Step7_HardRestart_RestoresIdenticalState_AndContinuesIdentically(int crashAt)
    {
        const int total = 1400;
        var reference = ReferenceHashes(total);
        using var dir = new TempDir();

        using (var store = new SqliteWorldStore(dir.Db))
        {
            var w = store.LoadOrCreate(42);
            BridgeGate.Setup(w);
            for (var t = 0; t < crashAt; t++) { BridgeGate.Step(w); store.Commit(w); }
            Assert.Equal(reference[crashAt], StateCodec.Hash(w));
            for (var t = 0; t < 5; t++) BridgeGate.Step(w); // uncommitted progress, lost in the crash
        } // the process "dies": nothing after the last commit is written

        using (var store = new SqliteWorldStore(dir.Db))
        {
            var w = store.LoadOrCreate(42);
            Assert.Equal("ok", store.IntegrityCheck());
            Assert.Equal(crashAt, w.Tick);
            Assert.Equal(reference[crashAt], StateCodec.Hash(w));
            for (var t = crashAt; t < total; t++) BridgeGate.Step(w);
            Assert.Equal(reference[total], StateCodec.Hash(w)); // the restarted server continues exactly like one that never crashed
        }
    }

    [Fact]
    public void SparseCommandIds_KeepTheSameResultsAndWindowAfterRestart()
    {
        using var dir = new TempDir();
        using var store = new SqliteWorldStore(dir.Db);
        var w = store.LoadOrCreate(42);
        BridgeGate.Setup(w);
        var p = BridgeGate.Targets(w.World.Generator).First();
        var first = new Command(1, 1, CommandKind.Mine, p.X, p.Y, p.Z);
        var later = first with { Id = 300 };
        Assert.True(w.Apply(first).Applied);
        Assert.Equal(EditError.NotMineable, w.Apply(later).Error);
        store.Commit(w);

        var loaded = store.LoadOrCreate(42);
        Assert.Equal(StateCodec.Hash(w), StateCodec.Hash(loaded));
        Assert.Equal(w.Apply(first), loaded.Apply(first));
        Assert.Equal(w.Apply(later), loaded.Apply(later));

        for (var i = 1; i < CommandLog.Window; i++)
            loaded.Apply(later with { Id = later.Id + i * 2 });
        store.Commit(loaded);

        var trimmed = store.LoadOrCreate(42);
        Assert.Equal(StateCodec.Hash(loaded), StateCodec.Hash(trimmed));
        Assert.Equal(CommandLog.Window, trimmed.Commands.All().Count());
        Assert.True(trimmed.Apply(first).Expired);
        Assert.Equal(EditError.NotMineable, trimmed.Apply(later).Error);
    }

    [Fact]
    public void StateHash_IncludesRejectedCommandErrors()
    {
        var first = GameWorld.CreateNew(42);
        var second = GameWorld.CreateNew(42);
        BridgeGate.Setup(first);
        BridgeGate.Setup(second);
        var p = BridgeGate.Targets(first.World.Generator).First();
        var command = new Command(1, 1, CommandKind.Mine, p.X, -1, p.Z);
        Assert.Equal(EditError.OutOfWorld, first.Apply(command).Error);
        Assert.Equal(EditError.NotMineable, second.Apply(command with { Y = p.Y + 1 }).Error);
        var hash = StateCodec.Hash(first);
        Assert.Equal(64, hash.Length);
        Assert.NotEqual(hash, StateCodec.Hash(second));
    }

    [Fact]
    public void EventIdsAndMemories_SurviveRestart()
    {
        using var dir = new TempDir();
        List<(int Npc, long EventId)> before;
        using (var store = new SqliteWorldStore(dir.Db))
        {
            var w = store.LoadOrCreate(42);
            BridgeGate.Setup(w);
            for (var t = 0; t < 200; t++) BridgeGate.Step(w);
            store.Commit(w);
            before = w.Sim.Npcs.SelectMany(n => n.Memories.Select(m => (n.Id, m.EventId))).ToList();
            Assert.NotEmpty(before);
        }
        using (var store = new SqliteWorldStore(dir.Db))
        {
            var w = store.LoadOrCreate(42);
            Assert.Equal(before, w.Sim.Npcs.SelectMany(n => n.Memories.Select(m => (n.Id, m.EventId))).ToList());
            Assert.All(before, b => Assert.Contains(w.Events, e => e.Id == b.EventId));
        }
    }

    [Fact]
    public void FailedCommit_ReleasesNoAcks_AndRetrySucceeds()
    {
        using var dir = new TempDir();
        using var store = new SqliteWorldStore(dir.Db);
        var w = store.LoadOrCreate(42);
        var g = w.World.Generator;
        var at = new Point(g.BridgeMinX - 20, 560);
        w.AddPlayer(1, "Alex", at);
        var y = w.StandHeight(at);
        var cmd = new Command(1, 1, CommandKind.Mine, at.X + 2, y - 1, at.Z);
        Assert.True(w.Apply(cmd).Applied);
        Assert.True(w.Apply(cmd).Duplicate); // duplicate of a not yet committed command: no ack yet either

        store.FaultInjection = () => throw new IOException("disk full");
        Assert.Throws<IOException>(() => store.Commit(w));
        store.FaultInjection = null;
        var acks = store.Commit(w);
        Assert.Equal(2, acks.Count);
        Assert.All(acks, a => Assert.True(a.Result.Applied));
    }

    [Fact]
    public void SecondServer_CannotOpenTheSameWorld()
    {
        using var dir = new TempDir();
        using var first = new SqliteWorldStore(dir.Db);
        first.LoadOrCreate(42);
        Assert.ThrowsAny<Exception>(() => new SqliteWorldStore(dir.Db, busyTimeoutSeconds: 1));
    }
}
