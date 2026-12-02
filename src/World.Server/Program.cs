using System.Diagnostics;
using World.Core.Dialog;
using World.Core.Scenarios;
using World.Core.Sim;
using World.Core.Voxel;
using World.Persistence;
using World.Net;

// Options (--name=value) may stand anywhere; the rest are positional arguments as before.
var options = args.Where(a => a.StartsWith("--")).ToList();
args = args.Where(a => !a.StartsWith("--")).ToArray();
var mode = args.Length > 0 ? args[0] : "gate";
switch (mode)
{
    case "gate": Gate(args.Length > 1 ? int.Parse(args[1]) : 4000); break;
    case "paths": Bench.Paths(); break;
    case "run-db": Crash.RunDb(args[1], int.Parse(args[2]), args.Length > 3 ? int.Parse(args[3]) : null); break;
    case "crashtest": Crash.Test(args.Length > 1 ? int.Parse(args[1]) : 20); break;
    case "serve": Host.Serve(args.Length > 1 ? args[1] : "world.db", args.Length > 2 ? int.Parse(args[2]) : 7777, Host.WebSocket(options)); break;
    case "netbench": NetBench.Run(args.Skip(1).ToArray()); break;
    case "lan": Host.Lan(args.Length > 1 ? int.Parse(args[1]) : 4, args.Length > 2 ? int.Parse(args[2]) : 60); break;
    default:
        Console.WriteLine("usage: World.Server serve [db] [port] [--ws=PORT] [--ws-bind=ADDRESS] [--ws-origin=URL ...] | lan [players] [seconds] | " +
                          "netbench [host udpPort wsPort] [samples] | gate [ticks] | paths | crashtest [runs] | run-db <db> <ticks>");
        break;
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

static class Host
{
    /// <summary>Dedicated server: 20 Hz until Ctrl+C, then a final commit.</summary>
    public static void Serve(string db, int port, WebSocketOptions? ws)
    {
        using var store = new SqliteWorldStore(db);
        using var server = new GameServer(store, 42, port, webSocket: ws);
        var stop = false;
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop = true; };
        Console.WriteLine($"Das Tal: port {server.Port}, world {db}, tick {server.World.Tick}. Ctrl+C beendet.");
        if (ws != null)
        {
            Console.WriteLine($"WebSocket: ws://{ws.Address}:{server.WebSocketPort}{Protocol.WebSocketPath}" +
                              (ws.AllowedOrigins.Count > 0 ? $", Browser-Seiten von {string.Join(", ", ws.AllowedOrigins)} und localhost" : ", Browser-Seiten nur von localhost"));
            if (!System.Net.IPAddress.IsLoopback(ws.Address))
                Console.WriteLine("Achtung: WebSocket ist im Netz erreichbar. Spieler-Ids werden nicht geprüft (LAN, D-014); nur im eigenen LAN verwenden.");
        }
        var clock = Stopwatch.StartNew();
        var next = 0.0;
        while (!stop)
        {
            server.Tick();
            if (server.TickCount % (GameServer.TickHz * 30) == 0)
                Console.WriteLine($"tick {server.TickCount}: {server.ClientCount} Spieler, Upload {server.BytesSent / clock.Elapsed.TotalSeconds * 8 / 1000:F0} kbit/s, Commit {server.LastCommitMs:F1} ms");
            next += 1000.0 / GameServer.TickHz;
            var wait = next - clock.Elapsed.TotalMilliseconds;
            if (wait > 0) Thread.Sleep(TimeSpan.FromMilliseconds(wait));
        }
        server.Shutdown();
        Console.WriteLine("Gespeichert.");
    }

    /// <summary>
    /// <c>--ws=PORT</c> opens the WebSocket entrance, on loopback unless <c>--ws-bind=ADDRESS</c> says
    /// otherwise; <c>--ws-origin=URL</c> allows a browser page from another host (repeatable).
    /// </summary>
    public static WebSocketOptions? WebSocket(List<string> options)
    {
        string? Value(string name) => options.LastOrDefault(o => o.StartsWith($"--{name}="))?[(name.Length + 3)..];
        if (Value("ws") is not { } port) return null;
        return new WebSocketOptions
        {
            Port = int.Parse(port),
            Address = Value("ws-bind") is { } bind ? System.Net.IPAddress.Parse(bind) : System.Net.IPAddress.Loopback,
            AllowedOrigins = options.Where(o => o.StartsWith("--ws-origin=")).Select(o => o["--ws-origin=".Length..]).ToList(),
        };
    }

    /// <summary>Server plus bot players in one process over loopback, in real time: tick budget, commit time, bandwidth.</summary>
    public static void Lan(int players, int seconds)
    {
        var dir = Path.Combine(Path.GetTempPath(), "slice-lan-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            using var store = new SqliteWorldStore(Path.Combine(dir, "world.db"));
            using var server = new GameServer(store, 42);
            var bots = Enumerable.Range(1, players).Select(i => new ClientSession("127.0.0.1", server.Port, i, $"Bot{i}")).ToList();
            var rng = new Random(1);
            var tickMs = new List<double>();
            var commitMs = new List<double>();
            var heading = bots.Select(_ => rng.NextDouble() * Math.PI * 2).ToArray();
            var clock = Stopwatch.StartNew();
            var next = 0.0;
            var edits = 0;
            for (var t = 0; t < seconds * GameServer.TickHz; t++)
            {
                for (var i = 0; i < bots.Count; i++)
                {
                    var b = bots[i];
                    b.Poll();
                    if (!b.Connected) continue;
                    if (rng.Next(40) == 0) heading[i] += rng.NextDouble() - 0.5;
                    b.Move(b.X + (float)Math.Cos(heading[i]) * 0.25f, b.Z + (float)Math.Sin(heading[i]) * 0.25f); // 5 m/s
                    if (t % 10 == i % 10 && b.UnackedCount < 4) // one edit per bot every 0.5 s
                    {
                        var x = (int)b.X + rng.Next(-3, 4);
                        var z = (int)b.Z + rng.Next(-3, 4);
                        var top = Enumerable.Range(0, 64).Reverse().FirstOrDefault(y => World.Core.Voxel.Block.IsSolid(b.GetBlock(x, y, z)));
                        b.Edit(rng.Next(2) == 0 || b.Inventory.Count == 0 ? CommandKind.Mine : CommandKind.Place,
                            new BlockPos(x, rng.Next(2) == 0 ? top : top + 1, z), b.Inventory.Keys.FirstOrDefault());
                        edits++;
                    }
                }
                var t0 = Stopwatch.GetTimestamp();
                var commitsBefore = server.LastCommitMs;
                server.Tick();
                tickMs.Add(Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
                commitMs.Add(server.LastCommitMs);
                next += 1000.0 / GameServer.TickHz;
                var wait = next - clock.Elapsed.TotalMilliseconds;
                if (wait > 0) Thread.Sleep(TimeSpan.FromMilliseconds(wait));
            }
            double P(List<double> v, double q) { var s = v.Order().ToList(); return s[(int)Math.Min(s.Count - 1, s.Count * q)]; }
            var secs = clock.Elapsed.TotalSeconds;
            Console.WriteLine($"{players} Spieler, {secs:F0} s, {edits} Edits, Server-Tick p50 {P(tickMs, 0.5):F2} ms, p99 {P(tickMs, 0.99):F2} ms, max {tickMs.Max():F1} ms (Budget 50 ms)");
            Console.WriteLine($"Commit p50 {P(commitMs, 0.5):F2} ms, max {commitMs.Max():F1} ms; Upload gesamt {server.BytesSent * 8 / secs / 1e6:F2} Mbit/s, pro Spieler {server.BytesSent * 8 / secs / 1e3 / players:F0} kbit/s; Clamps {server.PositionsClamped}, Commit-Fehler {server.CommitFailures}");
            var consistent = bots.All(b => b.Chunks.All(kv => server.World.World.GetChunk(kv.Key)!.Blocks.SequenceEqual(kv.Value)));
            Console.WriteLine($"Clients konsistent (ohne Ruhephase gemessen, kann um laufende Deltas abweichen): {consistent}");
            foreach (var b in bots) b.Dispose();
        }
        finally { Directory.Delete(dir, true); }
    }
}

/// <summary>
/// R1 measurement: round trip of a question to the nearest NPC (Ask → Answer, answered within the
/// server tick, no commit) over UDP and over WebSocket, alternating. Without a host, a server runs
/// in this process on loopback and ticks every millisecond, so the numbers show the transport, not
/// the 50 ms tick. Against a real server (<c>serve --ws=…</c>) they include the wait for its tick.
/// </summary>
static class NetBench
{
    public static void Run(string[] args)
    {
        var samples = args.Length is 1 or 4 ? int.Parse(args[^1]) : 200;
        if (args.Length >= 3) { Measure(args[0], int.Parse(args[1]), int.Parse(args[2]), samples, tick: null); return; }

        var dir = Directory.CreateTempSubdirectory("slice-netbench-");
        try
        {
            using var store = new SqliteWorldStore(Path.Combine(dir.FullName, "world.db"));
            using var server = new GameServer(store, 42, webSocket: new WebSocketOptions());
            Measure("127.0.0.1", server.Port, server.WebSocketPort!.Value, samples, server.Tick);
        }
        finally { dir.Delete(recursive: true); }
    }

    private static void Measure(string host, int udpPort, int wsPort, int samples, Action? tick)
    {
        using var udp = new ClientSession(host, udpPort, 901, "BenchUdp");
        using var ws = new ClientSession(new Uri($"ws://{host}:{wsPort}/"), 902, "BenchWs");
        var clients = new[] { (Name: "UDP", Session: udp), (Name: "WebSocket", Session: ws) };
        var results = clients.ToDictionary(c => c.Name, _ => new List<double>());
        void Pump() { tick?.Invoke(); foreach (var c in clients) c.Session.Poll(); Thread.Sleep(1); }
        bool Until(Func<bool> done, int ms) { var t = Stopwatch.StartNew(); while (!done()) { if (t.ElapsedMilliseconds > ms) return false; Pump(); } return true; }

        if (!Until(() => udp.Connected && ws.Connected && udp.Npcs.Count > 0 && ws.Npcs.Count > 0, 10_000))
        {
            Console.WriteLine($"netbench: keine Verbindung (UDP {udp.Connected}, WebSocket {ws.Connected}, {ws.LastDisconnect ?? udp.LastDisconnect})");
            Environment.ExitCode = 1;
            return;
        }
        var lost = 0;
        for (var i = 0; i < samples * 2; i++)
        {
            var (name, c) = clients[i % 2];
            var npc = c.Npcs.MinBy(n => Math.Max(Math.Abs(n.Value.X - c.X), Math.Abs(n.Value.Z - c.Z)));
            var before = c.Answers.Count;
            var t0 = Stopwatch.GetTimestamp();
            c.Ask(npc.Key, "Was ist passiert?");
            if (Until(() => c.Answers.Count > before, 2000)) results[name].Add(Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
            else lost++; // the NPC walked out of talking range (8 m)
        }
        foreach (var (name, list) in results)
        {
            list.Sort();
            double P(double q) => list.Count == 0 ? double.NaN : list[(int)Math.Min(list.Count - 1, q * list.Count)];
            Console.WriteLine($"{name,-9}: {list.Count} Antworten, p50 {P(0.5):F2} ms, p95 {P(0.95):F2} ms, p99 {P(0.99):F2} ms, max {list.LastOrDefault():F2} ms");
        }
        if (lost > 0) Console.WriteLine($"{lost} Fragen ohne Antwort (NPC außer Reichweite)");
    }
}
