using System.IO.Compression;
using System.Runtime.InteropServices;
using Microsoft.Data.Sqlite;
using World.Core.Sim;
using World.Core.Voxel;

namespace World.Persistence;

/// <summary>
/// One SQLite file per world (design and crash tests from S2): metadata, modified chunks, inventories,
/// the command journal, the event log and the simulation document. One transaction per commit, so a
/// crash loses at most the ticks after the last commit, never half of one. Unmodified chunks are not
/// stored, they are regenerated from the seed. The host process holds an exclusive lock (single writer).
/// </summary>
public sealed class SqliteWorldStore : IDisposable
{
    public const int ChunkFormat = 1;
    public const int SchemaVersion = 1;

    private readonly SqliteConnection _db;

    public SqliteWorldStore(string path, bool fullSync = false, int busyTimeoutSeconds = 5)
    {
        _db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false, DefaultTimeout = busyTimeoutSeconds }.ToString());
        _db.Open();
        Exec("PRAGMA locking_mode=EXCLUSIVE;");
        Exec("PRAGMA journal_mode=WAL;");
        Exec(fullSync ? "PRAGMA synchronous=FULL;" : "PRAGMA synchronous=NORMAL;");
        Exec("BEGIN IMMEDIATE; COMMIT;"); // take the lock now, a second server fails here
        Exec("""
            CREATE TABLE IF NOT EXISTS meta(key TEXT PRIMARY KEY, value INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS chunks(cx INTEGER NOT NULL, cy INTEGER NOT NULL, cz INTEGER NOT NULL,
                format INTEGER NOT NULL, data BLOB NOT NULL, PRIMARY KEY (cx, cy, cz)) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS inventory(actor INTEGER NOT NULL, block INTEGER NOT NULL,
                count INTEGER NOT NULL CHECK (count >= 0), PRIMARY KEY (actor, block)) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS commands(player INTEGER NOT NULL, id INTEGER NOT NULL, applied INTEGER NOT NULL,
                error INTEGER NOT NULL, PRIMARY KEY (player, id)) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS events(id INTEGER PRIMARY KEY, tick INTEGER NOT NULL, kind INTEGER NOT NULL,
                actor INTEGER NOT NULL, structure INTEGER NOT NULL, x INTEGER NOT NULL, y INTEGER NOT NULL, z INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS sim(id INTEGER PRIMARY KEY CHECK (id = 1), json TEXT NOT NULL);
            """);
    }

    /// <summary>Test hook: runs inside the commit transaction, after chunks are written.</summary>
    public Action? FaultInjection { get; set; }

    /// <summary>Loads the stored world, or creates and stores a new one with the given seed.</summary>
    public GameWorld LoadOrCreate(int seed)
    {
        var storedSeed = ReadMeta("seed");
        if (storedSeed == null)
        {
            var fresh = GameWorld.CreateNew(seed);
            using var tx = _db.BeginTransaction();
            WriteMeta("seed", seed, tx);
            WriteMeta("generator_version", fresh.World.Generator.Revision, tx);
            WriteMeta("schema_version", SchemaVersion, tx);
            WriteAll(fresh, tx, allInventories: true);
            tx.Commit();
            fresh.MarkCommitted();
            return fresh;
        }

        var generatorVersion = ReadMeta("generator_version");
        if (generatorVersion is not (ValleyGenerator.LegacyVersion or ValleyGenerator.Version))
            throw new InvalidOperationException("World was created with an unsupported generator version.");
        if (ReadMeta("schema_version") != SchemaVersion) throw new InvalidOperationException("Unknown schema version.");
        seed = (int)storedSeed.Value;

        using var read = _db.BeginTransaction(deferred: true); // one consistent snapshot
        var chunks = Query(read, "SELECT cx, cy, cz, format, data FROM chunks", r =>
        {
            if (r.GetInt32(3) != ChunkFormat) throw new InvalidDataException("Unknown chunk format.");
            return Decode(new ChunkPos(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2)), (byte[])r[4]);
        });
        var inventories = Query(read, "SELECT actor, block, count FROM inventory", r => (r.GetInt32(0), (ushort)r.GetInt32(1), r.GetInt32(2)));
        var commands = Query(read, "SELECT player, id, applied, error FROM commands",
            r => new CommandRecord(r.GetInt32(0), r.GetInt32(1), new CommandResult(r.GetInt32(2) != 0, false, Error: (EditError)r.GetInt32(3))));
        var events = Query(read, "SELECT id, tick, kind, actor, structure, x, y, z FROM events ORDER BY id",
            r => new WorldEvent(r.GetInt64(0), r.GetInt64(1), (EventKind)r.GetInt32(2), r.GetInt32(3), r.GetInt32(4), r.GetInt32(5), r.GetInt32(6), r.GetInt32(7)));
        var json = Query(read, "SELECT json FROM sim WHERE id = 1", r => r.GetString(0)).Single();
        read.Commit();
        var world = StateCodec.Restore(seed, StateCodec.Deserialize(json), chunks, inventories, commands, events,
            (int)generatorVersion.Value);
        world.MarkCommitted();
        var addedVillage = VillageBuildings.Seed(world);
        var checkedStation = VillageBuildings.SeedFordStation(world);
        var checkedPen = AnimalPen.Seed(world);
        var checkedShelter = AnimalPen.SeedShelter(world);
        var checkedCave = CrawlerCave.Seed(world);
        var startedEncounter = CrawlerCave.SeedCreature(world);
        var seededBoss = RootStag.Seed(world);
        var seededFieldWildlife = Creatures.SeedFieldWildlife(world);
        if (addedVillage || checkedStation || checkedPen || checkedShelter || checkedCave || startedEncounter || seededBoss || seededFieldWildlife) Commit(world);
        return world;
    }

    /// <summary>
    /// Writes everything changed since the last commit in one transaction. On failure the transaction
    /// is rolled back, nothing is cleared and nothing acked; the caller may simply commit again.
    /// Returns the player commands whose acks may now be sent.
    /// </summary>
    public IReadOnlyList<CommandRecord> Commit(GameWorld w)
    {
        using var tx = _db.BeginTransaction();
        try
        {
            WriteAll(w, tx, allInventories: false);
            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }
        return w.MarkCommitted();
    }

    private void WriteAll(GameWorld w, SqliteTransaction tx, bool allInventories)
    {
        using (var cmd = Command(tx, "INSERT INTO chunks(cx, cy, cz, format, data) VALUES ($x, $y, $z, $f, $d) " +
                                     "ON CONFLICT(cx, cy, cz) DO UPDATE SET format = excluded.format, data = excluded.data"))
        {
            foreach (var pos in w.World.Dirty.Order())
                Run(cmd, ("$x", pos.X), ("$y", pos.Y), ("$z", pos.Z), ("$f", ChunkFormat), ("$d", Encode(w.World.GetChunk(pos)!)));
        }
        FaultInjection?.Invoke();

        using (var cmd = Command(tx, "INSERT INTO inventory(actor, block, count) VALUES ($a, $b, $c) " +
                                     "ON CONFLICT(actor, block) DO UPDATE SET count = excluded.count"))
        {
            var actors = allInventories ? w.Inventories.All().Select(i => i.Actor).Distinct() : w.Inventories.Dirty;
            foreach (var actor in actors.ToList())
            foreach (var (block, count) in w.Inventories.Of(actor))
                Run(cmd, ("$a", actor), ("$b", (int)block), ("$c", count));
        }

        using (var cmd = Command(tx, "INSERT INTO commands(player, id, applied, error) VALUES ($p, $i, $a, $e)"))
            foreach (var c in w.Commands.New)
                Run(cmd, ("$p", c.Player), ("$i", c.Id), ("$a", c.Result.Applied ? 1 : 0), ("$e", (int)c.Result.Error));

        using (var cmd = Command(tx, """
            DELETE FROM commands WHERE player = $p AND id < (
                SELECT id FROM commands WHERE player = $p ORDER BY id DESC LIMIT 1 OFFSET $offset
            )
            """))
            foreach (var player in w.Commands.New.Select(c => c.Player).Distinct())
                Run(cmd, ("$p", player), ("$offset", CommandLog.Window - 1));

        using (var cmd = Command(tx, "INSERT INTO events(id, tick, kind, actor, structure, x, y, z) VALUES ($i, $t, $k, $a, $s, $x, $y, $z)"))
            foreach (var e in w.NewEvents)
                Run(cmd, ("$i", e.Id), ("$t", e.Tick), ("$k", (int)e.Kind), ("$a", e.Actor), ("$s", e.Structure), ("$x", e.X), ("$y", e.Y), ("$z", e.Z));

        using (var cmd = Command(tx, "INSERT INTO sim(id, json) VALUES (1, $j) ON CONFLICT(id) DO UPDATE SET json = excluded.json"))
            Run(cmd, ("$j", StateCodec.Serialize(w.Sim)));
    }

    public string IntegrityCheck()
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "PRAGMA integrity_check";
        return (string)cmd.ExecuteScalar()!;
    }

    public void Dispose() => _db.Dispose();

    // ---- Chunk codec: raw blocks, Brotli. ----

    private static byte[] Encode(Chunk chunk)
    {
        using var output = new MemoryStream();
        using (var brotli = new BrotliStream(output, CompressionLevel.Fastest, leaveOpen: true))
            brotli.Write(MemoryMarshal.AsBytes(chunk.Blocks));
        return output.ToArray();
    }

    private static Chunk Decode(ChunkPos pos, byte[] data)
    {
        var blocks = new ushort[Chunk.Volume];
        var target = MemoryMarshal.AsBytes(blocks.AsSpan());
        using var brotli = new BrotliStream(new MemoryStream(data), CompressionMode.Decompress);
        var read = 0;
        while (read < target.Length)
        {
            var n = brotli.Read(target[read..]);
            if (n == 0) throw new InvalidDataException($"Chunk {pos} is truncated.");
            read += n;
        }
        return Chunk.FromBlocks(pos, blocks);
    }

    // ---- SQL helpers. ----

    private SqliteCommand Command(SqliteTransaction tx, string sql)
    {
        var cmd = _db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        return cmd;
    }

    private static void Run(SqliteCommand cmd, params (string Name, object Value)[] args)
    {
        cmd.Parameters.Clear();
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
        cmd.ExecuteNonQuery();
    }

    private List<T> Query<T>(SqliteTransaction tx, string sql, Func<SqliteDataReader, T> map)
    {
        using var cmd = Command(tx, sql);
        using var r = cmd.ExecuteReader();
        var list = new List<T>();
        while (r.Read()) list.Add(map(r));
        return list;
    }

    private long? ReadMeta(string key)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT value FROM meta WHERE key = $k";
        cmd.Parameters.AddWithValue("$k", key);
        return cmd.ExecuteScalar() is long v ? v : null;
    }

    private void WriteMeta(string key, long value, SqliteTransaction tx)
    {
        using var cmd = Command(tx, "INSERT INTO meta(key, value) VALUES ($k, $v) ON CONFLICT(key) DO UPDATE SET value = excluded.value");
        Run(cmd, ("$k", key), ("$v", value));
    }

    private void Exec(string sql)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }
}
