using Microsoft.Data.Sqlite;
using VoxelCore;
using WorldStore;
using Xunit;

public sealed class StoreTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("s2").FullName;
    private string Db => Path.Combine(_dir, "world.db");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void CodecRoundTripsAChunk()
    {
        var chunk = new TerrainGenerator(1).Generate(new ChunkPos(0, 1, 0));
        var back = ChunkCodec.Decode(chunk.Position, ChunkCodec.Encode(chunk));
        Assert.Equal(chunk.Snapshot(), back.Snapshot());
    }

    [Fact]
    public void UnmodifiedWorldStoresNoChunks()
    {
        using var store = new SqliteWorldStore(Db);
        var state = store.LoadOrCreate(5);
        store.Commit(state);
        Assert.Equal(0, store.StoredChunkCount());
    }

    [Fact]
    public void ChangesAndInventorySurviveReopen()
    {
        int x = 10, z = 10, y;
        using (var store = new SqliteWorldStore(Db))
        {
            var state = store.LoadOrCreate(5);
            y = state.Generator.SurfaceHeight(x, z);
            Assert.True(state.Mine(player: 1, x, y, z));
            state.Tick = 42;
            store.Commit(state);
        }

        using (var store = new SqliteWorldStore(Db))
        {
            var state = store.LoadOrCreate(seed: 999); // stored seed wins
            Assert.Equal(5, state.Seed);
            Assert.Equal(42, state.Tick);
            Assert.Equal(Block.Air, state.World.GetBlock(x, y, z));
            Assert.Equal(1, state.Inventories[1][Block.Grass]);
            Assert.Equal(1, store.StoredChunkCount());
        }
    }

    [Fact]
    public void MineAndPlaceKeepTotalsConstant()
    {
        using var store = new SqliteWorldStore(Db);
        var state = store.LoadOrCreate(5);
        var before = state.CountTotals();
        var y = state.Generator.SurfaceHeight(3, 3);
        state.Mine(0, 3, y, 3);
        state.Place(0, 3, y + 1, 3, Block.Grass);
        Assert.False(state.Place(0, 4, 90, 4, Block.Grass)); // inventory empty now
        Assert.Equal(before, state.CountTotals());
    }

    [Fact]
    public void UncommittedChangesAreNotVisibleAfterReopen()
    {
        using (var store = new SqliteWorldStore(Db))
        {
            var state = store.LoadOrCreate(5);
            state.Mine(0, 3, state.Generator.SurfaceHeight(3, 3), 3); // never committed
        }

        using (var store = new SqliteWorldStore(Db))
            Assert.Empty(store.LoadOrCreate(5).Inventories);
    }

    [Fact]
    public void FailedCommit_RollsBack_KeepsDirty_AndRetriesOnSameConnection()
    {
        int x = 10, z = 10, y;
        using (var store = new SqliteWorldStore(Db))
        {
            var state = store.LoadOrCreate(5);
            y = state.Generator.SurfaceHeight(x, z);
            Assert.True(state.Apply(new Command(1, 1, CommandKind.Mine, x, y, z)).Applied);
            state.Tick = 7;

            // Real SQL error inside the transaction, after the chunks were written: CHECK (count >= 0).
            store.FaultInjection = (db, tx) =>
            {
                using var cmd = db.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "INSERT INTO inventory(player, block, count) VALUES (9, 1, -1)";
                cmd.ExecuteNonQuery();
            };
            Assert.Throws<SqliteException>(() => store.Commit(state));
            Assert.NotEmpty(state.DirtyChunks);      // nothing cleared
            Assert.Single(state.NewCommands);        // no ack released
            Assert.Equal(0, store.StoredChunkCount()); // chunk write rolled back

            store.FaultInjection = null;
            var acks = store.Commit(state);          // same connection, same state
            Assert.Equal([new CommandRecord(1, 1, new CommandResult(true, false))], acks);
            Assert.Empty(state.DirtyChunks);
        }

        using (var store = new SqliteWorldStore(Db))
        {
            var state = store.LoadOrCreate(5);
            Assert.Equal(7, state.Tick);
            Assert.Equal(Block.Air, state.World.GetBlock(x, y, z));
            Assert.Equal(1, state.Inventories[1][Block.Grass]);
        }
    }

    [Fact]
    public void ReplayAfterRestart_AppliesOnlyUnackedCommands()
    {
        var cmds = new List<Command>();
        Dictionary<ushort, long> before;
        using (var store = new SqliteWorldStore(Db))
        {
            var state = store.LoadOrCreate(5);
            before = state.CountTotals();
            for (var i = 0; i < 8; i++)
            {
                var x = 2 + i;
                cmds.Add(new Command(1, i + 1, CommandKind.Mine, x, state.Generator.SurfaceHeight(x, 4), 4));
            }
            foreach (var c in cmds.Take(5)) state.Apply(c);
            var acks = store.Commit(state);
            Assert.Equal(5, acks.Count);              // client got acks for 1..5
            foreach (var c in cmds.Skip(5)) state.Apply(c); // 6..8 applied in memory, then the server dies
        }

        using (var store = new SqliteWorldStore(Db))
        {
            var state = store.LoadOrCreate(5);
            Assert.Equal(5, state.LastCommandId(1));
            // Client reconnects and resends everything from 4 on (4 and 5 were acked, ack of 5 maybe lost).
            var results = cmds.Skip(3).Select(state.Apply).ToList();
            Assert.True(results[0].Duplicate && results[0].Applied); // stored original result
            Assert.True(results[1].Duplicate);
            Assert.All(results.Skip(2), r => Assert.True(r.Applied && !r.Duplicate));
            store.Commit(state);
            Assert.Equal(8, state.Inventories[1].Values.Sum()); // each block mined exactly once
            Assert.Equal(before, state.CountTotals());
        }
    }

    [Fact]
    public void SecondWriterOnSameFile_IsRejected()
    {
        using var first = new SqliteWorldStore(Db);
        first.LoadOrCreate(5);
        Assert.Throws<SqliteException>(() => new SqliteWorldStore(Db, busyTimeoutSeconds: 1));
    }

    [Fact]
    public void InvalidIds_AreRejectedWithoutCrash_AndDuplicatesWaitForCommit()
    {
        using var store = new SqliteWorldStore(Db);
        var state = store.LoadOrCreate(5);
        Assert.True(state.Apply(new Command(99, 0, CommandKind.Mine, 1, 1, 1)).Invalid);   // unknown player, id 0
        Assert.True(state.Apply(new Command(99, -3, CommandKind.Mine, 1, 1, 1)).Invalid);  // negative id
        Assert.Equal(0, state.LastCommandId(99));

        var y = state.Generator.SurfaceHeight(6, 6);
        var mine = new Command(1, 1, CommandKind.Mine, 6, y, 6);
        Assert.True(state.Apply(mine).Applied);
        Assert.True(state.Apply(mine).Duplicate); // resend before the commit: same result for logic ...
        var acks = store.Commit(state);           // ... but both acks only now
        Assert.Equal(4, acks.Count);
        Assert.Equal(2, acks.Count(a => a.Id == 1 && a.Player == 1));
        Assert.Equal(1, state.Inventories[1].Values.Sum()); // applied once
    }
}
