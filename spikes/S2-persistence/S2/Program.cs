using System.Diagnostics;
using VoxelCore;
using WorldStore;

// S2: persistence spike. Test databases live only in fresh temp directories; no given path is ever deleted.
//   crashtest [runs] [--negative-control]
//                           starts the worker, kills it hard at a random moment, verifies, repeats.
//                           --negative-control splits each commit in two, so the test must find failures.
//   bench                   commit latency (synchronous NORMAL vs FULL) and storage size
//   worker <db> [--split]   internal: endless mining/placing by 4 players, one commit per tick
const int Seed = 7;
const int Players = 4;

return args.FirstOrDefault() switch
{
    "worker" => Worker(args[1], args.Contains("--split")),
    "crashtest" => CrashTest(args.Length > 1 && int.TryParse(args[1], out var n) ? n : 100, args.Contains("--negative-control")),
    "bench" => Bench(),
    _ => Usage(),
};

static int Usage()
{
    Console.WriteLine("usage: S2 crashtest [runs] [--negative-control] | S2 bench");
    return 2;
}

static int Worker(string db, bool split)
{
    using var store = new SqliteWorldStore(db);
    var state = store.LoadOrCreate(Seed);
    var rng = new Random(Environment.ProcessId);
    var nextId = Enumerable.Range(0, Players).Select(p => state.LastCommandId(p) + 1).ToArray();
    Console.WriteLine($"ready tick={state.Tick}");
    while (true)
    {
        for (var p = 0; p < Players; p++)
            for (var a = 0; a < 3; a++)
                if (RandomCommand(state, rng, p, nextId[p]) is { } c) { state.Apply(c); nextId[p]++; }
        state.Tick++;
        store.Commit(state, split);
        Console.WriteLine($"ack {state.Tick}"); // acks only after the commit returned
    }
}

static Command? RandomCommand(GameState state, Random rng, int player, int id)
{
    var size = GameState.SideChunks * Chunk.Size;
    int x = rng.Next(size), z = rng.Next(size);
    // Find the top solid block of this column inside the area.
    var y = GameState.HeightChunks * Chunk.Size - 1;
    while (y >= 0 && state.World.GetBlock(x, y, z) == Block.Air) y--;
    if (y < 0) return null;
    if (rng.Next(2) == 0) return new Command(player, id, CommandKind.Mine, x, y, z);
    var held = state.Inventories.GetValueOrDefault(player)?.FirstOrDefault(kv => kv.Value > 0).Key ?? Block.Air;
    if (held == Block.Air || y + 1 >= GameState.HeightChunks * Chunk.Size) return null;
    return new Command(player, id, CommandKind.Place, x, y + 1, z, held);
}

static void RandomActions(GameState state, Random rng, int[] nextId)
{
    for (var p = 0; p < Players; p++)
        for (var a = 0; a < 3; a++)
            if (RandomCommand(state, rng, p, nextId[p]) is { } c) { state.Apply(c); nextId[p]++; }
}

static int CrashTest(int runs, bool negativeControl)
{
    var dir = Directory.CreateTempSubdirectory("s2-crash-").FullName; // always fresh, never a user path
    var db = Path.Combine(dir, "world.db");
    Console.WriteLine($"Test database: {db}");

    Dictionary<ushort, long> expected;
    using (var store = new SqliteWorldStore(db))
        expected = store.LoadOrCreate(Seed).CountTotals();

    // Same executable again; under "dotnet S2.dll" the host is dotnet and needs the dll path.
    var host = Environment.ProcessPath!;
    var viaDotnet = Path.GetFileNameWithoutExtension(host) == "dotnet";
    var workerArgs = (viaDotnet ? $"\"{Path.Combine(AppContext.BaseDirectory, "S2.dll")}\" " : "") + $"worker \"{db}\"" + (negativeControl ? " --split" : "");
    var rng = new Random(1);
    long lastTick = 0;
    var failures = 0;
    var ticksPerRun = new List<long>();

    var lostAcks = 0;
    for (var run = 1; run <= runs; run++)
    {
        using var worker = Process.Start(new ProcessStartInfo(host, workerArgs) { RedirectStandardOutput = true })!;
        worker.StandardOutput.ReadLine(); // wait until loaded
        long acked = 0;
        var reader = new Thread(() =>
        {
            while (worker.StandardOutput.ReadLine() is { } line)
                if (line.StartsWith("ack ")) Interlocked.Exchange(ref acked, long.Parse(line[4..]));
        });
        reader.Start();
        Thread.Sleep(rng.Next(50, 600));
        worker.Kill(entireProcessTree: true); // SIGKILL: no cleanup, no flush
        worker.WaitForExit();
        reader.Join();

        using var store = new SqliteWorldStore(db);
        var integrity = store.IntegrityCheck();
        var state = store.LoadOrCreate(Seed);
        var totals = state.CountTotals();
        var mismatch = expected.Keys.Union(totals.Keys)
            .Where(k => expected.GetValueOrDefault(k) != totals.GetValueOrDefault(k))
            .Select(k => $"block {k}: expected {expected.GetValueOrDefault(k)}, got {totals.GetValueOrDefault(k)}")
            .ToList();
        var ackLost = state.Tick < Interlocked.Read(ref acked); // an acked tick must never be missing
        if (ackLost) lostAcks++;
        var ok = integrity == "ok" && mismatch.Count == 0 && state.Tick >= lastTick && !ackLost;
        if (!ok)
        {
            failures++;
            if (failures <= 3) Console.WriteLine($"run {run}: FAIL integrity={integrity} tick={state.Tick} (prev {lastTick}, acked {acked}) {string.Join("; ", mismatch)}");
        }
        ticksPerRun.Add(state.Tick - lastTick);
        lastTick = state.Tick;
    }

    Directory.Delete(dir, recursive: true);
    Console.WriteLine($"Runs: {runs}, failures: {failures} (acked but lost: {lostAcks}), committed ticks total: {lastTick}, " +
                      $"ticks per run min/median/max: {ticksPerRun.Min()}/{ticksPerRun.Order().ElementAt(ticksPerRun.Count / 2)}/{ticksPerRun.Max()}");
    if (negativeControl) Console.WriteLine(failures > 0 ? "Negative control: failures detected as expected." : "Negative control: NO failures detected, the test is not sensitive enough.");
    return negativeControl ? (failures > 0 ? 0 : 1) : (failures == 0 ? 0 : 1);
}

static int Bench()
{
    foreach (var durability in new[] { Durability.Normal, Durability.Full })
    {
        var dir = Directory.CreateTempSubdirectory("s2-bench-").FullName;
        try { BenchOne(Path.Combine(dir, "world.db"), durability); }
        finally { Directory.Delete(dir, recursive: true); }
    }
    return 0;
}

static void BenchOne(string db, Durability durability)
{
    Console.WriteLine($"\n== synchronous={durability.ToString().ToUpperInvariant()} ==");
    var store = new SqliteWorldStore(db, durability);
    var state = store.LoadOrCreate(Seed);
    var rng = new Random(3);
    var nextId = new int[Players].Select(_ => 1).ToArray();

    // Commit latency for typical ticks (up to 12 actions over 4 players).
    var ms = new List<double>();
    for (var i = 0; i < 2000; i++)
    {
        RandomActions(state, rng, nextId);
        state.Tick++;
        var sw = Stopwatch.StartNew();
        store.Commit(state);
        ms.Add(sw.Elapsed.TotalMilliseconds);
    }

    // Worst case: every chunk of the area dirty in one commit (mine one block per chunk).
    var all = GameState.AreaChunks().ToList();
    foreach (var c in all)
        for (var y = Chunk.Size - 1; y >= 0; y--)
            if (state.Mine(0, c.X * Chunk.Size + 5, c.Y * Chunk.Size + y, c.Z * Chunk.Size + 5)) break;
    var swAll = Stopwatch.StartNew();
    store.Commit(state);
    var allMs = swAll.Elapsed.TotalMilliseconds;

    var sorted = ms.Order().ToArray();
    double P(double p) => sorted[Math.Max((int)Math.Ceiling(p / 100 * sorted.Length), 1) - 1];
    var dbBytes = new FileInfo(db).Length + (File.Exists(db + "-wal") ? new FileInfo(db + "-wal").Length : 0);
    Console.WriteLine($"Commit pro Tick (bis 12 Aktionen): p50 {P(50):F2} ms, p95 {P(95):F2} ms, max {sorted[^1]:F2} ms");
    Console.WriteLine($"Commit mit allen nicht leeren Chunks geändert: {allMs:F1} ms");
    Console.WriteLine($"Gespeicherte Chunks: {store.StoredChunkCount()}, Ø {store.AverageChunkBytes() / 1024:F1} KB pro Chunk (unkomprimiert 64 KB)");
    Console.WriteLine($"Dateigröße inkl. WAL: {dbBytes / 1024.0 / 1024.0:F2} MB");
    store.Dispose();
}
