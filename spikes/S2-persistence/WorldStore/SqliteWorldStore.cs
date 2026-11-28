using Microsoft.Data.Sqlite;
using VoxelCore;

namespace WorldStore;

/// <summary>
/// One SQLite file holds everything: world metadata, modified chunks and inventories.
/// One transaction per commit makes "block removed" and "item added" atomic, so a crash
/// can lose at most the last uncommitted tick, never half of a change.
/// Unmodified chunks are never stored; they are regenerated from the seed.
/// </summary>
public sealed class SqliteWorldStore : IDisposable
{
    private readonly SqliteConnection _db;

    /// <param name="durability">
    /// Normal: WAL with synchronous=NORMAL. Atomic on a process crash; a power loss can drop the
    /// last committed transactions (never corrupt them). Full: synchronous=FULL, also durable on
    /// power loss if the disk honours flushes. S2 tests only process crashes.
    /// </param>
    /// <param name="busyTimeoutSeconds">How long a second process waits for the lock before failing.</param>
    public SqliteWorldStore(string path, Durability durability = Durability.Normal, int busyTimeoutSeconds = 5)
    {
        _db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false, DefaultTimeout = busyTimeoutSeconds }.ToString());
        _db.Open();
        // Single writer: the host process keeps an exclusive lock for its lifetime. A second
        // server or tool on the same file fails here instead of interleaving writes.
        Exec("PRAGMA locking_mode=EXCLUSIVE;");
        Exec("PRAGMA journal_mode=WAL;");
        Exec(durability == Durability.Full ? "PRAGMA synchronous=FULL;" : "PRAGMA synchronous=NORMAL;");
        Exec("BEGIN IMMEDIATE; COMMIT;"); // take the lock now, not at the first commit
        Exec("""
            CREATE TABLE IF NOT EXISTS meta(key TEXT PRIMARY KEY, value INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS chunks(
                cx INTEGER NOT NULL, cy INTEGER NOT NULL, cz INTEGER NOT NULL,
                format INTEGER NOT NULL, data BLOB NOT NULL,
                PRIMARY KEY (cx, cy, cz)) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS commands(
                player INTEGER NOT NULL, id INTEGER NOT NULL, applied INTEGER NOT NULL,
                PRIMARY KEY (player, id)) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS inventory(
                player INTEGER NOT NULL, block INTEGER NOT NULL, count INTEGER NOT NULL CHECK (count >= 0),
                PRIMARY KEY (player, block)) WITHOUT ROWID;
            """);
    }

    public GameState LoadOrCreate(int seed)
    {
        var storedSeed = ReadMeta("seed");
        if (storedSeed == null)
        {
            using var tx = _db.BeginTransaction();
            WriteMeta("seed", seed, tx);
            WriteMeta("generator_version", TerrainGenerator.Version, tx);
            WriteMeta("tick", 0, tx);
            tx.Commit();
        }
        else
        {
            seed = (int)storedSeed.Value;
            if (ReadMeta("generator_version") != TerrainGenerator.Version)
                throw new InvalidOperationException("World was created with another generator version.");
        }

        // All reads in one transaction: one consistent snapshot of chunks, inventories, commands and tick.
        using var read = _db.BeginTransaction(deferred: true);
        var saved = new Dictionary<ChunkPos, Chunk>();
        using (var cmd = _db.CreateCommand())
        {
            cmd.Transaction = read;
            cmd.CommandText = "SELECT cx, cy, cz, format, data FROM chunks";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                if (r.GetInt32(3) != ChunkCodec.FormatVersion) throw new InvalidDataException("Unknown chunk format.");
                var pos = new ChunkPos(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2));
                saved[pos] = ChunkCodec.Decode(pos, (byte[])r[4]);
            }
        }

        var generator = new TerrainGenerator(seed);
        var world = new VoxelWorld();
        foreach (var pos in GameState.AreaChunks())
            world.AddChunk(saved.TryGetValue(pos, out var c) ? c : generator.Generate(pos));

        var inventories = new Dictionary<int, Dictionary<ushort, int>>();
        using (var cmd = _db.CreateCommand())
        {
            cmd.Transaction = read;
            cmd.CommandText = "SELECT player, block, count FROM inventory";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var player = r.GetInt32(0);
                if (!inventories.TryGetValue(player, out var inv)) inventories[player] = inv = new();
                inv[(ushort)r.GetInt32(1)] = r.GetInt32(2);
            }
        }

        var commands = new Dictionary<int, SortedDictionary<int, CommandResult>>();
        using (var cmd = _db.CreateCommand())
        {
            cmd.Transaction = read;
            cmd.CommandText = "SELECT player, id, applied FROM commands";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var player = r.GetInt32(0);
                if (!commands.TryGetValue(player, out var log)) commands[player] = log = new();
                log[r.GetInt32(1)] = new CommandResult(r.GetInt32(2) != 0, false);
            }
        }

        var tick = ReadMeta("tick", read) ?? 0;
        read.Commit();
        return new GameState(seed, world, inventories, tick, commands);
    }

    /// <summary>Test hook: runs inside the commit transaction after the chunks are written.</summary>
    public Action<SqliteConnection, SqliteTransaction>? FaultInjection { get; set; }

    /// <summary>
    /// Writes dirty chunks, inventories, processed commands and the tick in one transaction.
    /// On any exception the transaction is rolled back, the state stays dirty, and the same
    /// store can simply commit again. Returns the commands whose acks may now be sent.
    /// </summary>
    /// <param name="splitForNegativeTest">
    /// Only for the crash-test negative control: commits chunks and the rest in two
    /// transactions, to prove the test detects the resulting loss or duplication.
    /// </param>
    public IReadOnlyList<CommandRecord> Commit(GameState state, bool splitForNegativeTest = false)
    {
        if (splitForNegativeTest)
        {
            using (var first = _db.BeginTransaction()) { WriteChunks(state, first); first.Commit(); }
            Thread.Sleep(2); // models a second store (e.g. separate region files) written after the first
            using var second = _db.BeginTransaction();
            WriteRest(state, second);
            second.Commit();
            return state.ClearDirty();
        }

        using var tx = _db.BeginTransaction();
        try
        {
            WriteChunks(state, tx);
            FaultInjection?.Invoke(_db, tx);
            WriteRest(state, tx);
            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw; // nothing persisted, nothing cleared, no ack released
        }
        return state.ClearDirty();
    }

    private void WriteChunks(GameState state, SqliteTransaction tx)
    {
        using var cmd = _db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO chunks(cx, cy, cz, format, data) VALUES ($x, $y, $z, $f, $d) " +
                          "ON CONFLICT(cx, cy, cz) DO UPDATE SET format = excluded.format, data = excluded.data";
        var px = cmd.Parameters.Add("$x", SqliteType.Integer);
        var py = cmd.Parameters.Add("$y", SqliteType.Integer);
        var pz = cmd.Parameters.Add("$z", SqliteType.Integer);
        cmd.Parameters.AddWithValue("$f", ChunkCodec.FormatVersion);
        var pd = cmd.Parameters.Add("$d", SqliteType.Blob);
        foreach (var pos in state.DirtyChunks)
        {
            px.Value = pos.X; py.Value = pos.Y; pz.Value = pos.Z;
            pd.Value = ChunkCodec.Encode(state.World.GetChunk(pos)!);
            cmd.ExecuteNonQuery();
        }
    }

    private void WriteRest(GameState state, SqliteTransaction tx)
    {
        using (var cmd = _db.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT INTO inventory(player, block, count) VALUES ($p, $b, $c) " +
                              "ON CONFLICT(player, block) DO UPDATE SET count = excluded.count";
            var pp = cmd.Parameters.Add("$p", SqliteType.Integer);
            var pb = cmd.Parameters.Add("$b", SqliteType.Integer);
            var pc = cmd.Parameters.Add("$c", SqliteType.Integer);
            foreach (var player in state.DirtyPlayers)
            foreach (var (block, count) in state.Inventories[player])
            {
                pp.Value = player; pb.Value = block; pc.Value = count;
                cmd.ExecuteNonQuery();
            }
        }

        using (var cmd = _db.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT INTO commands(player, id, applied) VALUES ($p, $i, $a)";
            var pp = cmd.Parameters.Add("$p", SqliteType.Integer);
            var pi = cmd.Parameters.Add("$i", SqliteType.Integer);
            var pa = cmd.Parameters.Add("$a", SqliteType.Integer);
            foreach (var c in state.NewCommands)
            {
                pp.Value = c.Player; pi.Value = c.Id; pa.Value = c.Result.Applied ? 1 : 0;
                cmd.ExecuteNonQuery();
            }
        }

        using (var cmd = _db.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "DELETE FROM commands WHERE player = $p AND id <= $max - $w";
            var pp = cmd.Parameters.Add("$p", SqliteType.Integer);
            var pm = cmd.Parameters.Add("$max", SqliteType.Integer);
            cmd.Parameters.AddWithValue("$w", GameState.CommandLogWindow);
            foreach (var player in state.NewCommands.Select(c => c.Player).Distinct())
            {
                pp.Value = player; pm.Value = state.LastCommandId(player);
                cmd.ExecuteNonQuery();
            }
        }

        WriteMeta("tick", state.Tick, tx);
    }

    public string IntegrityCheck()
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "PRAGMA integrity_check";
        return (string)cmd.ExecuteScalar()!;
    }

    public long StoredChunkCount()
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*), COALESCE(SUM(LENGTH(data)), 0) FROM chunks";
        using var r = cmd.ExecuteReader();
        r.Read();
        return r.GetInt64(0);
    }

    public double AverageChunkBytes()
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT COALESCE(AVG(LENGTH(data)), 0) FROM chunks";
        return Convert.ToDouble(cmd.ExecuteScalar());
    }

    public void Dispose() => _db.Dispose();

    private long? ReadMeta(string key, SqliteTransaction? tx = null)
    {
        using var cmd = _db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT value FROM meta WHERE key = $k";
        cmd.Parameters.AddWithValue("$k", key);
        return cmd.ExecuteScalar() is long v ? v : null;
    }

    private void WriteMeta(string key, long value, SqliteTransaction tx)
    {
        using var cmd = _db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO meta(key, value) VALUES ($k, $v) ON CONFLICT(key) DO UPDATE SET value = excluded.value";
        cmd.Parameters.AddWithValue("$k", key);
        cmd.Parameters.AddWithValue("$v", value);
        cmd.ExecuteNonQuery();
    }

    private void Exec(string sql)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }
}

public enum Durability { Normal, Full }
