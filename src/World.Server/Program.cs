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
    case "run-db": Crash.RunDb(args[1], int.Parse(args[2]), args.Length > 3 ? int.Parse(args[3]) : null); break;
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

/// <summary>Gate step 7 with a hard process termination during a database transaction.</summary>
static class Crash
{
    public const int Ticks = 1400;

    /// <summary>Child process: runs the gate scenario on a world file, committing after every step.</summary>
    public static void RunDb(string db, int ticks, int? pauseAfterCommit)
    {
        using var store = new SqliteWorldStore(db);
        var w = store.LoadOrCreate(42);
        if (w.Sim.Players.Count == 0) { BridgeGate.Setup(w); store.Commit(w); }
        if (pauseAfterCommit is int checkpoint)
        {
            store.FaultInjection = () =>
            {
                if (w.Tick != checkpoint + 1) return;
                Console.WriteLine($"PAUSED {w.Tick}");
                Console.Out.Flush();
                Thread.Sleep(Timeout.Infinite); // the parent terminates this process before the transaction commits
            };
        }
        while (w.Tick < ticks)
        {
            BridgeGate.Step(w);
            store.Commit(w);
            Console.WriteLine($"C {w.Tick} {StateCodec.Hash(w)}");
            Console.Out.Flush();
        }
    }

    public static void Test(int runs)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(runs);
        var reference = new List<string>();
        var r = GameWorld.CreateNew(42);
        BridgeGate.Setup(r);
        reference.Add(StateCodec.Hash(r));
        for (var t = 0; t < Ticks; t++) { BridgeGate.Step(r); reference.Add(StateCodec.Hash(r)); }

        var rng = new Random(1);
        int failures = 0, kills = 0, lostCommits = 0;
        var killedAt = new List<int>();
        for (var run = 0; run < runs; run++)
        {
            var checkpoint = rng.Next(1, Ticks);
            var dir = Directory.CreateTempSubdirectory("slice-crash-");
            var db = Path.Combine(dir.FullName, "world.db");
            try
            {
                KillDuringCommit(db, checkpoint, reference[checkpoint]);
                kills++;
                killedAt.Add(checkpoint);

                using var store = new SqliteWorldStore(db);
                var w = store.LoadOrCreate(42);
                if (w.Tick < checkpoint) lostCommits++;
                if (store.IntegrityCheck() != "ok" || w.Tick != checkpoint || StateCodec.Hash(w) != reference[checkpoint])
                    throw new InvalidDataException($"Expected intact checkpoint {checkpoint}, loaded tick {w.Tick}.");

                while (w.Tick < Ticks) BridgeGate.Step(w);
                if (StateCodec.Hash(w) != reference[Ticks])
                    throw new InvalidDataException("The resumed simulation diverged from the reference.");
                Console.WriteLine($"run {run + 1}: killed during tick {checkpoint + 1}, checkpoint {checkpoint} identical");
            }
            catch (Exception error)
            {
                failures++;
                Console.Error.WriteLine($"run {run + 1}: {error.Message}");
            }
            finally
            {
                dir.Delete(recursive: true);
            }
        }
        var range = killedAt.Count == 0 ? "none" : $"{killedAt.Min()}..{killedAt.Max()}";
        Console.WriteLine($"crashtest: {kills}/{runs} kills (checkpoint ticks {range}), {failures} failures, {lostCommits} runs with lost commits");
        if (failures > 0) Environment.ExitCode = 1;
    }

    private static void KillDuringCommit(string db, int checkpoint, string expectedHash)
    {
        var exe = Environment.ProcessPath!;
        var psi = new ProcessStartInfo(exe) { RedirectStandardOutput = true, UseShellExecute = false };
        if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            psi.ArgumentList.Add(typeof(Crash).Assembly.Location);
        foreach (var arg in new[] { "run-db", db, Ticks.ToString(), checkpoint.ToString() })
            psi.ArgumentList.Add(arg);

        using var child = Process.Start(psi)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            string? lastCommit = null;
            while (child.StandardOutput.ReadLineAsync(timeout.Token).AsTask().GetAwaiter().GetResult() is { } line)
            {
                if (line.StartsWith("C ", StringComparison.Ordinal)) lastCommit = line;
                if (line != $"PAUSED {checkpoint + 1}") continue;
                if (lastCommit != $"C {checkpoint} {expectedHash}")
                    throw new InvalidDataException($"Unexpected last confirmed commit: {lastCommit}.");
                child.Kill();
                child.WaitForExit();
                return;
            }
            child.WaitForExit();
            throw new InvalidOperationException($"Child exited ({child.ExitCode}) before the checkpoint was reached.");
        }
        finally
        {
            if (!child.HasExited) child.Kill();
            child.WaitForExit();
        }
    }
}
