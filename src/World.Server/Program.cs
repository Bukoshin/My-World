using System.Diagnostics;
using World.Core.Dialog;
using World.Core.Scenarios;
using World.Core.Sim;
using World.Core.Voxel;
using World.Persistence;

var mode = args.Length > 0 ? args[0] : "gate";
switch (mode)
{
    case "gate": Gate(args.Length > 1 ? int.Parse(args[1]) : 4000); break;
    case "paths": Bench.Paths(); break;
    case "run-db": Crash.RunDb(args[1], int.Parse(args[2])); break;
    case "crashtest": Crash.Test(args.Length > 1 ? int.Parse(args[1]) : 20); break;
    default: Console.WriteLine("usage: World.Server gate [ticks] | paths | crashtest [runs] | run-db <db> <ticks>"); break;
}

static void Gate(int ticks)
{
    var sw = Stopwatch.StartNew();
    var w = GameWorld.CreateNew(42);
    BridgeGate.Setup(w);
    Console.WriteLine($"create {sw.ElapsedMilliseconds} ms, river at bridge x={w.World.Generator.RiverX(500)}, bridge {w.World.Generator.BridgeMinX}..{w.World.Generator.BridgeMaxX}, trees {w.World.Generator.Trees().Count()}");
    var wood = BridgeGate.WoodUnits(w);
    long last = -1;
    var maxStep = 0.0;
    for (var t = 0; t < ticks; t++)
    {
        var t0 = Stopwatch.GetTimestamp();
        BridgeGate.Step(w);
        maxStep = Math.Max(maxStep, Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
        if (w.Events.Count != last)
        {
            foreach (var e in w.Events.Skip((int)Math.Max(0, last))) Console.WriteLine($"  tick {w.Tick}: {e.Kind} by {w.ActorName(e.Actor)}");
            last = w.Events.Count;
        }
        if (w.Tick % 250 == 0)
            Console.WriteLine($"tick {w.Tick}: tasks {w.Sim.RepairTasks.Count}, missing {w.MissingBlocks(1).Count}, stock planks {w.Village.Stock(Block.Planks)} logs {w.Village.Stock(Block.Log)}, demand {w.Village.PlankDemand()}, logsNeeded {w.Village.LogsNeeded()}, wood {BridgeGate.WoodUnits(w)}/{wood}, " +
                              string.Join(" ", w.Sim.Npcs.Where(n => n.Job is Job.Woodcutter or Job.Builder or Job.Sawyer).Select(n => $"{n.Name}:{n.Job}@{n.X},{n.Z}")));
    }
    Console.WriteLine($"done {sw.ElapsedMilliseconds} ms, max step {maxStep:F1} ms, searches {w.Village.SearchCount}, slowest search {w.Village.MaxSearchMs:F1} ms / {w.Village.MaxSearchNodes} nodes");
    var fisher = w.Sim.Npcs.First(n => n.Name.StartsWith("Fischer"));
    Console.WriteLine($"Alex: Was ist mit der Brücke passiert? {fisher.Name}: {FallbackDialog.Answer(w, fisher, "Was ist passiert?")}");
}

static class Bench
{
    public static void Paths()
    {
        var w = GameWorld.CreateNew(42);
        var g = w.World.Generator;
        foreach (var p in BridgeGate.Targets(g)) w.World.SetBlock(p.X, p.Y, p.Z, Block.Air);
        foreach (var p in BridgeGate.Targets(g)) w.Nav.UpdateColumn(p.Column);
        var farmer = w.Sim.Npcs.First(n => n.Job == Job.Farmer);
        for (var i = 0; i < 5; i++)
        {
            var t0 = Stopwatch.GetTimestamp();
            var path = w.Paths.Find(farmer.Home, farmer.Work);
            Console.WriteLine($"detour search {Stopwatch.GetElapsedTime(t0).TotalMilliseconds:F2} ms, {w.Paths.LastExpanded} nodes, length {path?.Count}");
        }
    }
}

/// <summary>Gate step 7 with real process kills (SIGKILL), like S2.</summary>
static class Crash
{
    public const int Ticks = 1400;

    /// <summary>Child process: runs the gate scenario on a world file, committing after every step.</summary>
    public static void RunDb(string db, int ticks)
    {
        using var store = new SqliteWorldStore(db);
        var w = store.LoadOrCreate(42);
        if (w.Sim.Players.Count == 0) { BridgeGate.Setup(w); store.Commit(w); }
        while (w.Tick < ticks)
        {
            BridgeGate.Step(w);
            store.Commit(w);
            Console.Out.WriteLine($"C {w.Tick} {StateCodec.Hash(w)}");
            Console.Out.Flush();
        }
    }

    public static void Test(int runs)
    {
        var reference = new List<string>();
        var r = GameWorld.CreateNew(42);
        BridgeGate.Setup(r);
        reference.Add(StateCodec.Hash(r));
        for (var t = 0; t < Ticks; t++) { BridgeGate.Step(r); reference.Add(StateCodec.Hash(r)); }

        var exe = Environment.ProcessPath!;
        var dll = typeof(Crash).Assembly.Location;
        var rng = new Random(1);
        int failures = 0, lostCommits = 0;
        var killedAt = new List<long>();
        for (var run = 0; run < runs; run++)
        {
            var dir = Path.Combine(Path.GetTempPath(), "slice-crash-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var db = Path.Combine(dir, "world.db");
            var psi = new ProcessStartInfo(exe) { RedirectStandardOutput = true, UseShellExecute = false };
            if (!exe.EndsWith("World.Server")) psi.ArgumentList.Add(dll);
            foreach (var a in new[] { "run-db", db, Ticks.ToString() }) psi.ArgumentList.Add(a);
            using var child = Process.Start(psi)!;
            long lastPrinted = 0;
            var lastHash = "";
            var reader = Task.Run(() =>
            {
                string? line;
                while ((line = child.StandardOutput.ReadLine()) != null)
                {
                    var parts = line.Split(' ');
                    if (parts[0] != "C") continue;
                    lastPrinted = long.Parse(parts[1]);
                    lastHash = parts[2];
                }
            });
            Thread.Sleep(rng.Next(300, 7000)); // covers destruction, repair chain and the time after
            child.Kill(); // SIGKILL on Linux: no flush, no dispose
            child.WaitForExit();
            reader.Wait();

            using var store = new SqliteWorldStore(db);
            var w = store.LoadOrCreate(42);
            if (w.Sim.Players.Count == 0) BridgeGate.Setup(w); // killed before the child's own setup commit, do what it would have done
            var ok = store.IntegrityCheck() == "ok"
                     && w.Tick >= lastPrinted                       // every printed (= acked) commit survived
                     && StateCodec.Hash(w) == reference[(int)w.Tick]; // and the state is exactly the reference state of that tick
            if (lastPrinted > 0 && w.Tick == lastPrinted && StateCodec.Hash(w) != lastHash) ok = false;
            while (ok && w.Tick < Ticks) BridgeGate.Step(w);
            ok &= StateCodec.Hash(w) == reference[Ticks];
            if (!ok) failures++;
            if (w.Tick < lastPrinted) lostCommits++;
            killedAt.Add(lastPrinted);
            Console.WriteLine($"run {run + 1}: killed after tick {lastPrinted}, {(ok ? "identical" : "MISMATCH")}");
            store.Dispose();
            Directory.Delete(dir, true);
        }
        Console.WriteLine($"crashtest: {runs} kills (ticks {killedAt.Min()}..{killedAt.Max()}), {failures} failures, {lostCommits} lost commits");
        if (failures > 0) Environment.ExitCode = 1;
    }
}
