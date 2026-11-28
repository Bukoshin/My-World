using System.Diagnostics;
using VoxelCore;
using WorldStore;

// S2: persistence spike.
//   worker <db>             endless mining/placing by 4 players, one commit per tick
//   crashtest <db> [runs] [--negative-control]
//                           starts the worker, kills it hard at a random moment, verifies, repeats.
//                           --negative-control splits each commit in two, so the test must find failures.
//   bench <db>              commit latency and storage size
const int Seed = 7;
const int Players = 4;

return args.FirstOrDefault() switch
{
    "worker" => Worker(args[1], args.Contains("--split")),
    "crashtest" => CrashTest(args[1], args.Length > 2 && int.TryParse(args[2], out var n) ? n : 100, args.Contains("--negative-control")),
    "bench" => Bench(args[1]),
    _ => Usage(),
};

static int Usage()
{
    Console.WriteLine("usage: S2 worker|crashtest|bench <db> [runs]");
    return 2;
}

static int Worker(string db, bool split)
{
    using var store = new SqliteWorldStore(db);
    var state = store.LoadOrCreate(Seed);
    var rng = new Random(Environment.ProcessId);
    Console.WriteLine($"ready tick={state.Tick}");
    while (true)
    {
        for (var p = 0; p < Players; p++)
            for (var a = 0; a < 3; a++) RandomAction(state, rng, p);
        state.Tick++;
        store.Commit(state, split);
    }
}

static void RandomAction(GameState state, Random rng, int player)
{
    var size = GameState.SideChunks * Chunk.Size;
    int x = rng.Next(size), z = rng.Next(size);
    // Find the top solid block of this column inside the area.
    var y = GameState.HeightChunks * Chunk.Size - 1;
    while (y >= 0 && state.World.GetBlock(x, y, z) == Block.Air) y--;
    if (y < 0) return;

    if (rng.Next(2) == 0)
    {
        state.Mine(player, x, y, z);
    }
    else
    {
        var held = state.Inventories.GetValueOrDefault(player)?.FirstOrDefault(kv => kv.Value > 0).Key ?? Block.Air;
        if (held != Block.Air && y + 1 < GameState.HeightChunks * Chunk.Size) state.Place(player, x, y + 1, z, held);
    }
}

static int CrashTest(string db, int runs, bool negativeControl)
{
    foreach (var f in new[] { db, db + "-wal", db + "-shm" }) File.Delete(f);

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

    for (var run = 1; run <= runs; run++)
    {
        using var worker = Process.Start(new ProcessStartInfo(host, workerArgs) { RedirectStandardOutput = true })!;
        worker.StandardOutput.ReadLine(); // wait until loaded
        Thread.Sleep(rng.Next(50, 600));
        worker.Kill(entireProcessTree: true); // SIGKILL: no cleanup, no flush
        worker.WaitForExit();

        using var store = new SqliteWorldStore(db);
        var integrity = store.IntegrityCheck();
        var state = store.LoadOrCreate(Seed);
        var totals = state.CountTotals();
        var mismatch = expected.Keys.Union(totals.Keys)
            .Where(k => expected.GetValueOrDefault(k) != totals.GetValueOrDefault(k))
            .Select(k => $"block {k}: expected {expected.GetValueOrDefault(k)}, got {totals.GetValueOrDefault(k)}")
            .ToList();
        var ok = integrity == "ok" && mismatch.Count == 0 && state.Tick >= lastTick;
        if (!ok)
        {
            failures++;
            if (failures <= 3) Console.WriteLine($"run {run}: FAIL integrity={integrity} tick={state.Tick} (prev {lastTick}) {string.Join("; ", mismatch)}");
        }
        ticksPerRun.Add(state.Tick - lastTick);
        lastTick = state.Tick;
    }

    Console.WriteLine($"Runs: {runs}, failures: {failures}, committed ticks total: {lastTick}, " +
                      $"ticks per run min/median/max: {ticksPerRun.Min()}/{ticksPerRun.Order().ElementAt(ticksPerRun.Count / 2)}/{ticksPerRun.Max()}");
    if (negativeControl) Console.WriteLine(failures > 0 ? "Negative control: failures detected as expected." : "Negative control: NO failures detected, the test is not sensitive enough.");
    return negativeControl ? (failures > 0 ? 0 : 1) : (failures == 0 ? 0 : 1);
}

static int Bench(string db)
{
    foreach (var f in new[] { db, db + "-wal", db + "-shm" }) File.Delete(f);
    using var store = new SqliteWorldStore(db);
    var state = store.LoadOrCreate(Seed);
    var rng = new Random(3);

    // Commit latency for typical ticks (12 actions over 4 players).
    var ms = new List<double>();
    for (var i = 0; i < 2000; i++)
    {
        for (var p = 0; p < Players; p++)
            for (var a = 0; a < 3; a++) RandomAction(state, rng, p);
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
    Console.WriteLine($"Commit pro Tick (12 Aktionen): p50 {P(50):F2} ms, p95 {P(95):F2} ms, max {sorted[^1]:F2} ms");
    Console.WriteLine($"Commit mit allen nicht leeren Chunks geändert: {allMs:F1} ms");
    Console.WriteLine($"Gespeicherte Chunks: {store.StoredChunkCount()}, Ø {store.AverageChunkBytes() / 1024:F1} KB pro Chunk (unkomprimiert 64 KB)");
    Console.WriteLine($"Dateigröße inkl. WAL: {dbBytes / 1024.0 / 1024.0:F2} MB");
    return 0;
}
