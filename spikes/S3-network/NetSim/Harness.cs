using System.Diagnostics;

namespace NetSim;

/// <summary>Runs server and bots at a fixed rate and collects the S3 measurements.</summary>
public static class Harness
{
    public const int TickHz = 20;
    public static readonly TimeSpan TickLength = TimeSpan.FromSeconds(1.0 / TickHz);

    public sealed class ServerReport
    {
        public List<double> TickWorkMs { get; } = new();
        public List<double> TickLateMs { get; } = new();
        public List<double> JoinKbitPerClient { get; } = new();   // per client and second, first 15 s
        public List<double> SteadyKbitPerClient { get; } = new(); // per client and second, afterwards
        public List<double> TotalMbit { get; } = new();           // all clients, per second
        public int PeakClients { get; set; }
        public int VerifyTicks { get; set; }
    }

    /// <summary>Ticks the server at 20 Hz until <paramref name="stop"/> is cancelled.</summary>
    public static ServerReport RunServer(GameServer server, CancellationToken stop, Action<string>? log = null)
    {
        var report = new ServerReport();
        var clock = Stopwatch.StartNew();
        var lastBytes = new Dictionary<int, (long Bytes, long Tick)>();
        long lastTotal = server.BytesSent;
        var nextSecond = TimeSpan.FromSeconds(1);
        for (long n = 0; !stop.IsCancellationRequested; n++)
        {
            var due = TickLength * n;
            WaitUntil(clock, due);
            report.TickLateMs.Add((clock.Elapsed - due).TotalMilliseconds);
            var start = clock.Elapsed;
            server.Tick();
            var work = (clock.Elapsed - start).TotalMilliseconds;
            if (server.LastTickVerified) report.VerifyTicks++; // hashing for the test, not gameplay
            else report.TickWorkMs.Add(work);
            if (work > 20 && !server.LastTickVerified) log?.Invoke($"[server] slow tick {n}: {work:F1} ms, clients {server.ClientCount}, gen0 GCs so far {GC.CollectionCount(0)}");
            report.PeakClients = Math.Max(report.PeakClients, server.ClientCount);

            if (clock.Elapsed < nextSecond) continue;
            nextSecond += TimeSpan.FromSeconds(1);
            foreach (var c in server.Clients)
            {
                var bytes = c.Peer.Statistics.BytesSent; // starts at 0 for a new peer, so the first second counts too
                var last = lastBytes.GetValueOrDefault(c.Peer.Id);
                var kbit = (bytes - last.Bytes) * 8 / 1000.0;
                var joining = server.TickCount - c.ConnectedAtTick <= 15 * TickHz;
                (joining ? report.JoinKbitPerClient : report.SteadyKbitPerClient).Add(kbit);
                lastBytes[c.Peer.Id] = (bytes, server.TickCount);
            }
            var total = server.BytesSent;
            report.TotalMbit.Add((total - lastTotal) * 8 / 1_000_000.0);
            lastTotal = total;
            if (report.TotalMbit.Count % 10 == 0)
                log?.Invoke($"[server] t={report.TotalMbit.Count}s clients {server.ClientCount}, upload {report.TotalMbit[^1]:F2} Mbit/s, edits applied {server.EditsApplied}");
        }
        return report;
    }

    /// <summary>
    /// Runs bots for <paramref name="editSeconds"/>, then stops editing, lets traffic settle
    /// and asks the server for chunk hashes. Returns false if a bot did not get its reply.
    /// </summary>
    public static bool RunBots(IReadOnlyList<BotClient> bots, double editSeconds, Action<string>? log = null)
    {
        var clock = Stopwatch.StartNew();
        var connectDeadline = TimeSpan.FromSeconds(10);
        long n = 0;
        void Step()
        {
            foreach (var b in bots) b.Poll();
            if (clock.Elapsed < TickLength * n) { Thread.Sleep(1); return; }
            foreach (var b in bots) b.Tick();
            n++;
        }

        while (bots.Any(b => !b.Connected))
        {
            if (clock.Elapsed > connectDeadline) { log?.Invoke($"[bots] only {bots.Count(b => b.Connected)} of {bots.Count} connected"); return false; }
            Step();
        }
        log?.Invoke($"[bots] {bots.Count} connected after {clock.Elapsed.TotalMilliseconds:F0} ms");

        var editEnd = clock.Elapsed + TimeSpan.FromSeconds(editSeconds);
        var steadyAt = clock.Elapsed + TimeSpan.FromSeconds(15); // same join window as the server report
        while (clock.Elapsed < editEnd)
        {
            if (clock.Elapsed >= steadyAt) foreach (var b in bots) b.Steady = true;
            Step();
        }

        foreach (var b in bots) b.Editing = false;
        var settle = clock.Elapsed + TimeSpan.FromSeconds(2);
        while (clock.Elapsed < settle) Step();

        foreach (var b in bots) b.RequestVerify();
        var verifyEnd = clock.Elapsed + TimeSpan.FromSeconds(10);
        while (clock.Elapsed < verifyEnd && bots.Any(b => b.Verify == null)) Step();
        return bots.All(b => b.Verify != null);
    }

    private static void WaitUntil(Stopwatch clock, TimeSpan due)
    {
        while (true)
        {
            var left = due - clock.Elapsed;
            if (left <= TimeSpan.Zero) return;
            Thread.Sleep(left > TimeSpan.FromMilliseconds(2) ? left - TimeSpan.FromMilliseconds(1) : TimeSpan.Zero);
        }
    }

    public static string Stats(IReadOnlyCollection<double> values, string unit, string format = "F2")
    {
        if (values.Count == 0) return "no samples";
        var s = values.OrderBy(v => v).ToList();
        double P(double q) => s[Math.Min(s.Count - 1, (int)(q * s.Count))];
        return $"p50 {P(0.5).ToString(format)} {unit}, p95 {P(0.95).ToString(format)} {unit}, max {s[^1].ToString(format)} {unit}, mean {s.Average().ToString(format)} {unit} ({s.Count} samples)";
    }
}
