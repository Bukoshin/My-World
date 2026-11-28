using System.Diagnostics;
using System.Runtime.InteropServices;
using NpcSim;
using VoxelCore;

// S4 spike: NPC tiers on one record list.
// Usage: S4 bench [npcs=10000] [active=100] | S4 scale | S4 tiers [ticks=5000] | S4 fair [ticks=1000] | S4 bridge | S4 all
var mode = args.Length > 0 ? args[0] : "all";
Console.WriteLine($"Machine: {Environment.ProcessorCount} logical CPUs, {RuntimeInformation.OSArchitecture}, {RuntimeInformation.OSDescription}, {RuntimeInformation.FrameworkDescription}");

var ok = true;
switch (mode)
{
    case "bench": Bench(Arg(1, 10_000), Arg(2, 100)); break;
    case "scale": Scale(); break;
    case "tiers": ok = Tiers(Arg(1, 5_000)); break;
    case "bridge": ok = Bridge(); break;
    case "fair": ok = Fair(Arg(1, 1_000)); break;
    case "all":
        Bench(10_000, 100);
        Scale();
        ok = Tiers(5_000) & Fair(1_000) & Bridge();
        break;
    default: Console.Error.WriteLine($"Unknown mode {mode}"); return 2;
}
Console.WriteLine(ok ? "RESULT: PASS" : "RESULT: FAIL");
return ok ? 0 : 1;

int Arg(int i, int fallback) => args.Length > i ? int.Parse(args[i]) : fallback;

// 10,000 NPCs on generated 512 m terrain; abstract tick for all, active tick (movement + A*) for some.
void Bench(int npcCount, int activeCount)
{
    Console.WriteLine($"\n== bench: {npcCount} NPCs, {activeCount} active, 512 x 512 m generated terrain ==");
    var sw = Stopwatch.StartNew();
    var world = Worlds.Generated(512, 1);
    var worldMs = sw.Elapsed.TotalMilliseconds;
    sw.Restart();
    var grid = new NavGrid(world, -256, -256, 512, 95);
    Console.WriteLine($"world {worldMs:F0} ms, nav grid {sw.Elapsed.TotalMilliseconds:F0} ms");

    var npcs = Population.Create(npcCount, grid, 7);
    var sim = new Simulation(grid, npcs, 3);
    foreach (var npc in npcs.Take(activeCount)) npc.Tier = Tier.Active; // bench only: no tier manager

    for (var i = 0; i < 20; i++) { sim.EconomyTick(); sim.ActiveTick(10); } // JIT warm-up

    var abstractMs = new List<double>();
    for (var i = 0; i < 200; i++)
    {
        sw.Restart();
        sim.EconomyTick();
        abstractMs.Add(sw.Elapsed.TotalMilliseconds);
    }

    // Search budget 10 per tick: at 100 active NPCs every NPC can replan within 10 ticks.
    var activeMs = new List<double>();
    var searchMs = new List<double>();
    for (var i = 0; i < 600; i++)
    {
        sw.Restart();
        var searches = sim.ActiveTick(10);
        var ms = sw.Elapsed.TotalMilliseconds;
        activeMs.Add(ms);
        if (searches > 0) searchMs.Add(ms / searches);
    }
    Report($"economy tick ({npcCount} NPCs, all tiers)", abstractMs);
    Report($"active tick ({activeCount} NPCs, <= 10 A* per tick)", activeMs);
    Report("per A* search (tick time / searches, upper bound)", searchMs);
}

// Abstract tick alone at 10k / 100k / 1M NPCs: shows linear scaling and the headroom.
void Scale()
{
    Console.WriteLine("\n== scale: economy tick only ==");
    var grid = new NavGrid(Worlds.Bridges(), 0, 0, 128, 31);
    foreach (var count in new[] { 10_000, 100_000, 1_000_000 })
    {
        var npcs = Population.Create(count, grid, 7);
        var sim = new Simulation(grid, npcs, 3);
        for (var i = 0; i < 5; i++) sim.EconomyTick();
        var ms = new List<double>();
        for (var i = 0; i < 50; i++)
        {
            var sw = Stopwatch.StartNew();
            sim.EconomyTick();
            ms.Add(sw.Elapsed.TotalMilliseconds);
        }
        Report($"{count,9:N0} NPCs", ms);
    }
}

// Players walk across the map for many ticks; NPCs switch tiers constantly.
// Invariant: same count, same ids, same gold, memories only grow by witnessed events.
bool Tiers(int ticks)
{
    Console.WriteLine($"\n== tiers: 10,000 NPCs, 4 wandering players, {ticks} ticks ==");
    var world = Worlds.Generated(512, 1);
    var grid = new NavGrid(world, -256, -256, 512, 95);
    var npcs = Population.Create(10_000, grid, 11);
    var sim = new Simulation(grid, npcs, 5);
    var rng = new Random(99);
    for (var p = 0; p < 4; p++) sim.Players.Add((rng.Next(-200, 200), rng.Next(-200, 200)));

    var before = Population.Fingerprint(npcs);
    long promoted = 0, demoted = 0, witnessed = 0;
    int peakActive = 0;
    var tierMs = new List<double>();
    var switchCount = new int[npcs.Count];
    var lastTier = npcs.Select(n => n.Tier).ToArray();

    int gc0 = GC.CollectionCount(0), gc2 = GC.CollectionCount(2);
    for (var t = 0; t < ticks; t++)
    {
        for (var p = 0; p < sim.Players.Count; p++)
        {
            var (x, z) = sim.Players[p];
            sim.Players[p] = (Math.Clamp(x + rng.Next(-3, 4), -250, 250), Math.Clamp(z + rng.Next(-3, 4), -250, 250));
        }
        var sw = Stopwatch.StartNew();
        var (pr, de) = sim.UpdateTiers();
        tierMs.Add(sw.Elapsed.TotalMilliseconds);
        promoted += pr; demoted += de;
        sim.ActiveTick(10);
        if (t % 20 == 0) sim.EconomyTick();
        if (t % 50 == 0)
        {
            var (px, pz) = sim.Players[t / 50 % sim.Players.Count];
            witnessed += sim.Witness("player_mined", px, pz, -1 - t / 50 % sim.Players.Count, 3);
        }
        peakActive = Math.Max(peakActive, sim.ActiveCount);
        for (var i = 0; i < npcs.Count; i++)
        {
            if (npcs[i].Tier == lastTier[i]) continue;
            lastTier[i] = npcs[i].Tier;
            switchCount[i]++;
        }
    }

    var after = Population.Fingerprint(npcs);
    var expectedMemories = before.Memories + witnessed;
    var pass = peakActive <= sim.MaxActive && after.Count == before.Count && after.DistinctIds == before.Count && after.Gold == before.Gold && after.Memories == expectedMemories;
    Console.WriteLine($"promoted {promoted}, demoted {demoted}, peak active {peakActive} (cap {sim.MaxActive}), witnessed memories {witnessed}");
    Console.WriteLine($"max tier switches of one NPC: {switchCount.Max()} in {ticks} ticks (hysteresis 64/80 m)");
    Report("UpdateTiers (10,000 NPCs, 4 players)", tierMs);
    Console.WriteLine($"UpdateTiers samples over 2 ms: {tierMs.Count(v => v > 2)}; GC during run: gen0 {GC.CollectionCount(0) - gc0}, gen2 {GC.CollectionCount(2) - gc2}");
    Console.WriteLine($"before: count {before.Count}, ids {before.DistinctIds}, gold {before.Gold}, memories {before.Memories}");
    Console.WriteLine($"after:  count {after.Count}, ids {after.DistinctIds}, gold {after.Gold}, memories {after.Memories} (expected {expectedMemories})");
    Console.WriteLine($"tiers invariant: {(pass ? "PASS" : "FAIL")}");
    return pass;
}

// 20 players spread over the map, NPCs dense around a few of them. With the global cap of 100,
// every player must get min(fair share 5, NPCs in range) active NPCs, every tick.
bool Fair(int ticks)
{
    Console.WriteLine($"\n== fair: 10,000 NPCs, 20 wandering players, cap 100, {ticks} ticks ==");
    var grid = new NavGrid(Worlds.Generated(512, 1), -256, -256, 512, 95);
    var npcs = Population.Create(7_000, grid, 21);
    // Crowd: 3,000 NPCs in the town around (0,0), where 3 of the 20 players start.
    var rng = new Random(5);
    var crowd = Population.Create(3_000, grid, 22);
    foreach (var n in crowd) { n.X = rng.Next(-40, 41); n.Z = rng.Next(-40, 41); }
    npcs.AddRange(crowd.Select((n, i) => new NpcRecord { Id = 7_000 + i, Name = n.Name, Job = n.Job, Home = n.Home, X = n.X, Z = n.Z, Gold = n.Gold }));
    var sim = new Simulation(grid, npcs, 6);
    for (var p = 0; p < 20; p++) sim.Players.Add(p < 3 ? (rng.Next(-20, 21), rng.Next(-20, 21)) : (rng.Next(-230, 231), rng.Next(-230, 231)));
    var quota = sim.MaxActive / sim.Players.Count;

    long underServed = 0, samples = 0;
    var tierMs = new List<double>();
    for (var t = 0; t < ticks; t++)
    {
        for (var p = 0; p < sim.Players.Count; p++)
        {
            var (x, z) = sim.Players[p];
            sim.Players[p] = (Math.Clamp(x + rng.Next(-2, 3), -250, 250), Math.Clamp(z + rng.Next(-2, 3), -250, 250));
        }
        var sw = Stopwatch.StartNew();
        sim.UpdateTiers();
        tierMs.Add(sw.Elapsed.TotalMilliseconds);

        // measured right after the tier decision, before NPCs move again
        var served = new int[sim.Players.Count];
        var inRange = new int[sim.Players.Count];
        foreach (var n in npcs)
        {
            int best = int.MaxValue, bp = 0;
            for (var p = 0; p < sim.Players.Count; p++)
            {
                var d = Math.Max(Math.Abs(sim.Players[p].X - n.X), Math.Abs(sim.Players[p].Z - n.Z));
                if (d < best) { best = d; bp = p; }
            }
            if (best <= sim.PromoteRadius) inRange[bp]++;
            if (n.Tier == Tier.Active) served[bp]++;
        }
        for (var p = 0; p < sim.Players.Count; p++, samples++)
            if (served[p] < Math.Min(quota, inRange[p])) underServed++;
        sim.ActiveTick(10);
    }
    var pass = underServed == 0 && sim.ActiveCount <= sim.MaxActive;
    Report("UpdateTiers (10,000 NPCs, 20 players)", tierMs);
    Console.WriteLine($"player-ticks below fair share (min({quota}, NPCs in range)): {underServed} of {samples}");
    Console.WriteLine($"fairness: {(pass ? "PASS" : "FAIL")}");
    return pass;
}

// An NPC walks over the near bridge; the player destroys it. The NPC must take the far bridge,
// replanned within one second, and remember who destroyed it across a demote/promote cycle.
bool Bridge()
{
    Console.WriteLine("\n== bridge: destroy the bridge in front of a walking NPC ==");
    var world = Worlds.Bridges();
    var grid = new NavGrid(world, 0, 0, 128, 31);
    var npc = new NpcRecord { Id = 1, Name = "Bauer", Job = Job.Farmer, Home = 0, X = 30, Z = Worlds.NearBridgeZ, Tier = Tier.Active };
    var sim = new Simulation(grid, [npc], 1) { PerceptionRadius = 40 };
    sim.Players.Add((61, Worlds.NearBridgeZ + 2)); // player stands at the bridge
    const int playerId = -1;
    const double tickMs = 50; // 20 Hz simulation

    npc.Destination = (90, Worlds.NearBridgeZ);
    sim.ActiveTick();
    var firstLength = npc.Path?.Count ?? 0;
    var usesNear = npc.Path?.Any(p => p.X == Worlds.TrenchMinX && p.Z == Worlds.NearBridgeZ) ?? false;
    for (var t = 0; t < 100 && npc.X < 50; t++) sim.ActiveTick();
    if (npc.X < 50) { Console.WriteLine($"NPC did not reach x=50 within 100 ticks (at {npc.X},{npc.Z})"); Console.WriteLine("bridge scenario: FAIL"); return false; }
    Console.WriteLine($"initial path: {firstLength} steps, over near bridge: {usesNear}; NPC now at ({npc.X},{npc.Z})");

    var sw = Stopwatch.StartNew();
    var invalidated = sim.TerrainChanged(Worlds.DestroyNearBridge(world));
    sim.Witness("bridge_destroyed", 61, Worlds.NearBridgeZ, playerId, 8);
    var ticksToReplan = 0;
    while (npc.Path == null && ticksToReplan < 20) { sim.ActiveTick(); ticksToReplan++; } // 20 ticks = 1 s at 20 Hz
    var computeMs = sw.Elapsed.TotalMilliseconds;
    if (npc.Path == null) { Console.WriteLine("no detour within 1 s"); Console.WriteLine("bridge scenario: FAIL"); return false; }
    var replanMs = (ticksToReplan - 1) * tickMs + computeMs; // the first tick runs immediately here
    var usesFar = npc.Path.Any(p => p.X == Worlds.TrenchMinX && p.Z == Worlds.FarBridgeZ);
    Console.WriteLine($"invalidated paths: {invalidated}, replan after {ticksToReplan} tick(s), compute {computeMs:F2} ms, worst case at 20 Hz {replanMs:F0} ms");
    Console.WriteLine($"detour: {npc.Path.Count} steps, over far bridge: {usesFar}");

    var arrived = false;
    for (var t = 0; t < 1000 && !arrived; t++) { sim.ActiveTick(); arrived = (npc.X, npc.Z) == (90, Worlds.NearBridgeZ); }

    var errandDone = npc.Destination == null;
    sim.Players[0] = (1000, 1000); sim.UpdateTiers();
    var demotedOk = npc.Tier == Tier.Abstract;
    sim.Players[0] = (90, Worlds.NearBridgeZ); sim.UpdateTiers();
    var promotedOk = npc.Tier == Tier.Active;
    var remembers = npc.Memories.Any(m => m.Kind == "bridge_destroyed" && m.SubjectId == playerId);
    Console.WriteLine($"arrived: {arrived}, demoted+promoted: {demotedOk && promotedOk}, remembers destroyer: {remembers}");

    // Durable destination survives a demote/promote cycle mid-way.
    npc.Destination = (30, Worlds.NearBridgeZ);
    for (var t = 0; t < 10; t++) sim.ActiveTick();
    sim.Players[0] = (1000, 1000); sim.UpdateTiers();
    var keptDestination = npc.Destination == (30, Worlds.NearBridgeZ);
    sim.Players[0] = (npc.X, npc.Z); sim.UpdateTiers();
    var back = false;
    for (var t = 0; t < 1000 && !back; t++) { sim.ActiveTick(); back = (npc.X, npc.Z) == (30, Worlds.NearBridgeZ); }
    Console.WriteLine($"errand done on arrival: {errandDone}, destination kept across demotion: {keptDestination}, walked back: {back}");

    var pass = usesNear && invalidated == 1 && usesFar && replanMs < 1000 && arrived && errandDone && demotedOk && promotedOk && remembers && keptDestination && back;
    Console.WriteLine($"bridge scenario: {(pass ? "PASS" : "FAIL")}");
    return pass;
}

static void Report(string label, List<double> ms)
{
    if (ms.Count == 0) { Console.WriteLine($"{label}: no samples"); return; }
    var s = ms.OrderBy(v => v).ToList();
    double P(double q) => s[Math.Min(s.Count - 1, (int)(q * s.Count))];
    Console.WriteLine($"{label}: p50 {P(0.5):F3} ms, p95 {P(0.95):F3} ms, max {s[^1]:F3} ms ({s.Count} samples)");
}
