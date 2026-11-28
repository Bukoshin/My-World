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

    public SqliteWorldStore(string path)
    {
        _db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        _db.Open();
        Exec("PRAGMA journal_mode=WAL;");
        // NORMAL in WAL mode keeps commits atomic on a process crash. Only a power loss can drop
        // the last transactions, which S2 cannot test in a container.
        Exec("PRAGMA synchronous=NORMAL;");
        Exec("""
            CREATE TABLE IF NOT EXISTS meta(key TEXT PRIMARY KEY, value INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS chunks(
                cx INTEGER NOT NULL, cy INTEGER NOT NULL, cz INTEGER NOT NULL,
                format INTEGER NOT NULL, data BLOB NOT NULL,
                PRIMARY KEY (cx, cy, cz)) WITHOUT ROWID;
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

        var saved = new Dictionary<ChunkPos, Chunk>();
        using (var cmd = _db.CreateCommand())
        {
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
            cmd.CommandText = "SELECT player, block, count FROM inventory";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var player = r.GetInt32(0);
                if (!inventories.TryGetValue(player, out var inv)) inventories[player] = inv = new();
                inv[(ushort)r.GetInt32(1)] = r.GetInt32(2);
            }
        }

        return new GameState(seed, world, inventories, ReadMeta("tick") ?? 0);
    }

    /// <summary>Writes all dirty chunks and inventories plus the tick in one transaction.</summary>
    /// <param name="splitForNegativeTest">
    /// Only for the crash-test negative control: commits chunks and inventories in two
    /// transactions, to prove the test detects the resulting loss or duplication.
    /// </param>
    public void Commit(GameState state, bool splitForNegativeTest = false)
    {
        var tx = _db.BeginTransaction();

        using (var cmd = _db.CreateCommand())
        {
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

        if (splitForNegativeTest)
        {
            tx.Commit();
            tx.Dispose();
            // Models a second store (e.g. separate region files) written after the first.
            Thread.Sleep(2);
            tx = _db.BeginTransaction();
        }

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

        WriteMeta("tick", state.Tick, tx);
        tx.Commit();
        tx.Dispose();
        state.ClearDirty();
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

    private long? ReadMeta(string key)
    {
        using var cmd = _db.CreateCommand();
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
