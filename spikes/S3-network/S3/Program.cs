using System.Runtime.InteropServices;
using NetSim;

// S3 spike: authoritative server with 20 bot clients over LiteNetLib (UDP).
// S3 run [bots=20] [seconds=60] [editsPerSecond=2] [lossPercent=0] [oneWayDelayMs=0] [worldChannels=8]
//                                                   server and bots in one process; loss/delay via a UDP relay
// S3 server [port=9050] [seconds=120]                server only, e.g. on the PC
// S3 bots <host> [port=9050] [bots=20] [seconds=60]  bots only, e.g. on a second machine in the LAN
var mode = args.Length > 0 ? args[0] : "run";
Console.WriteLine($"Machine: {Environment.ProcessorCount} logical CPUs, {RuntimeInformation.OSArchitecture}, {RuntimeInformation.OSDescription}, {RuntimeInformation.FrameworkDescription}");

switch (mode)
{
    case "run":
    {
        int bots = Arg(1, 20), seconds = Arg(2, 60);
        double eps = args.Length > 3 ? double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : 2;
        int loss = Arg(4, 0), delay = Arg(5, 0), channels = Arg(6, Channels.DefaultWorld);
        using var server = new GameServer(9050, 1, worldChannels: channels);
        Console.WriteLine($"World channels: {channels} (1 = everything on one ordered channel, as before)");
        using var proxy = loss > 0 || delay > 0 ? new LossyProxy(9051, 9050, loss, delay) : null;
        var botPort = proxy == null ? 9050 : 9051;
        if (proxy != null) Console.WriteLine($"UDP relay: {loss} % loss and {delay} ms delay per direction");
        using var cts = new CancellationTokenSource();
        Harness.ServerReport? report = null;
        var serverThread = new Thread(() => report = Harness.RunServer(server, cts.Token, Console.WriteLine)) { Name = "server" };
        serverThread.Start();
        var clients = Enumerable.Range(0, bots).Select(i => new BotClient("127.0.0.1", botPort, 100 + i, channels) { EditsPerSecond = eps }).ToList();
        var verified = Harness.RunBots(clients, seconds, Console.WriteLine);
        cts.Cancel();
        serverThread.Join();
        PrintServer(server, report!);
        if (proxy != null) Console.WriteLine($"relay: forwarded {proxy.Forwarded} datagrams, dropped {proxy.Dropped} ({100.0 * proxy.Dropped / Math.Max(1, proxy.Forwarded + proxy.Dropped):F1} %)");
        var ok = PrintBots(clients, verified) & CheckServer(report!, bots);
        clients.ForEach(c => c.Dispose());
        Console.WriteLine(ok ? "RESULT: PASS" : "RESULT: FAIL");
        return ok ? 0 : 1;
    }
    case "server":
    {
        using var server = new GameServer(Arg(1, 9050), 1);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(Arg(2, 120)));
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
        Console.WriteLine($"Server on UDP {Arg(1, 9050)}, 20 Hz");
        var report = Harness.RunServer(server, cts.Token, Console.WriteLine);
        PrintServer(server, report);
        return 0;
    }
    case "bots":
    {
        if (args.Length < 2) { Console.Error.WriteLine("S3 bots <host> [port] [bots] [seconds]"); return 2; }
        var clients = Enumerable.Range(0, Arg(3, 20)).Select(i => new BotClient(args[1], Arg(2, 9050), 100 + i)).ToList();
        var ok = PrintBots(clients, Harness.RunBots(clients, Arg(4, 60), Console.WriteLine));
        clients.ForEach(c => c.Dispose());
        Console.WriteLine(ok ? "RESULT: PASS" : "RESULT: FAIL");
        return ok ? 0 : 1;
    }
    default:
        Console.Error.WriteLine($"Unknown mode {mode}");
        return 2;
}

int Arg(int i, int fallback) => args.Length > i ? int.Parse(args[i]) : fallback;

static void PrintServer(GameServer server, Harness.ServerReport r)
{
    Console.WriteLine($"\n== server: {r.PeakClients} clients, {server.TickCount} ticks at {Harness.TickHz} Hz ==");
    Console.WriteLine($"tick work: {Harness.Stats(r.TickWorkMs, "ms")}");
    Console.WriteLine($"tick start late: {Harness.Stats(r.TickLateMs, "ms")}; ticks over budget (work > 50 ms): {r.TickWorkMs.Count(v => v > 50)}; verification ticks excluded: {r.VerifyTicks}");
    Console.WriteLine($"edits: applied {server.EditsApplied}, duplicate {server.EditsDuplicate}, rejected {server.EditsRejected}");
    Console.WriteLine($"chunks encoded {server.ChunksEncoded}, average {(server.ChunksEncoded == 0 ? 0 : server.EncodedBytes / server.ChunksEncoded)} bytes (Brotli, 64 KiB raw)");
    Console.WriteLine($"upload per client while joining (first 15 s): {Harness.Stats(r.JoinKbitPerClient, "kbit/s", "F0")}");
    Console.WriteLine($"upload per client afterwards: {Harness.Stats(r.SteadyKbitPerClient, "kbit/s", "F0")}");
    Console.WriteLine($"server upload total: {Harness.Stats(r.TotalMbit, "Mbit/s")}");
}

static bool CheckServer(Harness.ServerReport r, int bots)
{
    var sorted = r.TickWorkMs.OrderBy(v => v).ToList();
    var p95 = sorted[(int)(0.95 * sorted.Count)];
    var peakMbit = r.TotalMbit.Count > 0 ? r.TotalMbit.Max() : 0;
    var ok = r.PeakClients == bots && p95 < 25 && peakMbit <= 50; // half the tick as headroom, lower bound of the 50-100 Mbit/s budget
    Console.WriteLine($"server check (all connected, tick p95 < 25 ms, peak upload <= 50 Mbit/s): {(ok ? "PASS" : "FAIL")}");
    return ok;
}

static bool PrintBots(List<BotClient> bots, bool verified)
{
    long sent = bots.Sum(b => b.Sent), dup = bots.Sum(b => b.Duplicates), applied = bots.Sum(b => b.Applied),
        ackDup = bots.Sum(b => b.AckDuplicate), rejected = bots.Sum(b => b.Rejected);
    var compared = bots.Sum(b => b.Verify?.Compared ?? 0);
    var mismatches = bots.Sum(b => b.Verify?.Mismatches ?? 0);
    Console.WriteLine($"\n== bots: {bots.Count} ==");
    Console.WriteLine($"edits sent {sent} (+{dup} deliberate resends), acks: applied {applied}, rejected {rejected}, duplicate {ackDup}");
    Console.WriteLine($"edit round trip (send -> ack), first 15 s: {Harness.Stats(bots.SelectMany(b => b.AckMs).ToList(), "ms")}");
    Console.WriteLine($"edit visible (send -> own delta applied), first 15 s: {Harness.Stats(bots.SelectMany(b => b.VisibleMs).ToList(), "ms")}");
    Console.WriteLine($"edit round trip, afterwards: {Harness.Stats(bots.SelectMany(b => b.SteadyAckMs).ToList(), "ms")}");
    Console.WriteLine($"edit visible, afterwards: {Harness.Stats(bots.SelectMany(b => b.SteadyVisibleMs).ToList(), "ms")}");
    Console.WriteLine($"chunks received {bots.Sum(b => b.ChunksReceived)}, block deltas received {bots.Sum(b => b.DeltasReceived)}, RTT {Harness.Stats(bots.Select(b => (double)(b.Net.FirstPeer?.RoundTripTime ?? -1)).ToList(), "ms", "F0")}");
    Console.WriteLine($"verify: {compared} chunks compared, {mismatches} mismatches, replies {(verified ? "complete" : "MISSING")}");
    var ok = verified && mismatches == 0 && compared > 0 && ackDup == dup && applied + rejected == sent;
    Console.WriteLine($"consistency (every bot equals the server, every resend detected): {(ok ? "PASS" : "FAIL")}");
    return ok;
}
