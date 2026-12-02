using World.Core.Scenarios;
using World.Core.Sim;
using World.Core.Voxel;
using World.Net;
using World.Persistence;
using Xunit;

namespace World.Tests;

/// <summary>Server and clients in one process over loopback UDP.</summary>
public sealed class NetFixture : IDisposable
{
    public NetFixture(int stepEvery = 10, string? db = null)
    {
        Dir = db == null ? new TempDir() : null;
        DbPath = db ?? Dir!.Db;
        Store = new SqliteWorldStore(DbPath);
        Server = new GameServer(Store, 42, stepEvery: stepEvery);
    }

    public TempDir? Dir { get; }
    public string DbPath { get; }
    public SqliteWorldStore Store { get; private set; }
    public GameServer Server { get; private set; }
    public List<ClientSession> Clients { get; } = new();

    public ClientSession Join(int id, string name, People people = People.Human, byte look = 0)
    {
        var c = new ClientSession("127.0.0.1", Server.Port, id, name, people, look);
        Clients.Add(c);
        Run(until: () => c.Connected);
        return c;
    }

    /// <summary>Ticks the server and polls all clients (with a little real time for UDP) until the condition holds.</summary>
    public void Run(Func<bool>? until = null, int maxTicks = 400, int ticks = 0)
    {
        for (var i = 0; i < Math.Max(ticks, maxTicks); i++)
        {
            Server.Tick();
            Thread.Sleep(1);
            foreach (var c in Clients) c.Poll();
            if (ticks > 0 ? i + 1 >= ticks : until?.Invoke() == true) return;
        }
        if (until != null && ticks == 0) Assert.Fail("condition not reached");
    }

    /// <summary>Hard crash: network gone, store closed, nothing after the last commit is written.</summary>
    public void CrashAndRestart(int stepEvery = 10)
    {
        var port = Server.Port;
        Server.Dispose();
        Store.Dispose();
        Store = new SqliteWorldStore(DbPath);
        Server = new GameServer(Store, 42, port, stepEvery); // same port, so clients find it again
    }

    /// <summary>Every chunk a client holds equals the server's chunk.</summary>
    public void AssertConsistent(ClientSession c)
    {
        Assert.NotEmpty(c.Chunks);
        foreach (var (pos, blocks) in c.Chunks)
            Assert.True(Server.World.World.GetChunk(pos)!.Blocks.SequenceEqual(blocks), $"chunk {pos} differs for {c.Name}");
    }

    public void Dispose()
    {
        foreach (var c in Clients) c.Dispose();
        Server.Dispose();
        Store.Dispose();
        Dir?.Dispose();
    }
}

public class NetworkTests
{
    [Fact]
    public void FordStationIsReachableAndSharedWithLanGuests()
    {
        using var f = new NetFixture(stepEvery: 1_000_000);
        var w = f.Server.World;
        var station = Assert.IsType<Point>(w.Sim.FordStation);
        var grove = w.Sim.FordGrove.ToArray();
        Assert.NotEmpty(grove);
        Assert.All(grove, root => Assert.Equal(Block.Log, w.World.GetBlock(root.X, w.World.Generator.SurfaceHeight(root.X, root.Z) + 1, root.Z)));
        Assert.True(w.Nav.IsWalkable(station));
        Assert.NotEmpty(w.Paths.Find(ValleySetup.StartingPoint(w), station)!);
        Assert.True(station.Z < ValleyGenerator.FordZ);

        var a = f.Join(1, "Alex");
        var b = f.Join(2, "Bea");
        f.Run(until: () => a.FordStation == station && b.FordStation == station);
        f.CrashAndRestart(stepEvery: 1_000_000);
        Assert.Equal(station, f.Server.World.Sim.FordStation);
        Assert.Equal(grove, f.Server.World.Sim.FordGrove.ToArray());
    }

    [Fact]
    public void BridgeDayDeliveryStocksTheVillageOnceAndPersists()
    {
        using var f = new NetFixture(stepEvery: 1_000_000);
        var a = f.Join(1, "Alex");
        var w = f.Server.World;
        var fisher = w.Npc(ValleySetup.FisherId)!;
        Assert.StartsWith("Fischer", fisher.Name);
        var far = a.DeliverBridgeDay(fisher.Id);
        f.Run(until: () => a.Acks.ContainsKey(far));
        Assert.Equal(EditError.OutOfReach, a.Acks[far].Error);
        var player = w.Player(1)!;
        (fisher.X, fisher.Z) = (player.X, player.Z);
        a.Ask(fisher.Id, "Was ist der Brückentag?");
        f.Run(until: () => a.Answers.Count == 1);
        Assert.Contains("vier Bretter", a.Answers[0].Text);
        var prior = w.Inventories.Count(GameWorld.Stockpile, Block.Planks);
        w.Inventories.Add(1, Block.Planks, 4);

        var id = a.DeliverBridgeDay(fisher.Id);
        f.Run(until: () => a.Acks.ContainsKey(id));
        Assert.True(a.Acks[id].Flags.HasFlag(AckFlags.Applied));
        Assert.True(w.Apply(new Command(1, id, CommandKind.BridgeDayDelivery, fisher.Id, 0, 0)).Duplicate);
        Assert.Equal(prior + 4, w.Inventories.Count(GameWorld.Stockpile, Block.Planks));
        Assert.Equal(1, w.Inventories.Count(1, Block.Bandage));
        f.CrashAndRestart(stepEvery: 1_000_000);
        Assert.True(f.Server.World.Player(1)!.BridgeDayCompleted);
        Assert.Equal(prior + 4, f.Server.World.Inventories.Count(GameWorld.Stockpile, Block.Planks));
    }

    [Fact]
    public void MixedVillageSharesResidentAppearanceAndTraditions()
    {
        using var f = new NetFixture(stepEvery: 1_000_000);
        var a = f.Join(1, "Alex");
        var b = f.Join(2, "Bea");
        var w = f.Server.World;
        var npc = w.Sim.Npcs.First(n => Peoples.OfResident(n) == People.Catfolk);
        var p = w.Player(1)!;
        (npc.X, npc.Z) = (p.X, p.Z);
        f.Run(until: () => a.Looks.ContainsKey(npc.Id) && b.Looks.ContainsKey(npc.Id));
        Assert.Equal(People.Catfolk, a.Looks[npc.Id].People);
        Assert.Equal(a.Looks[npc.Id], b.Looks[npc.Id]);
        a.Ask(npc.Id, "Was sind deine Traditionen?");
        f.Run(until: () => a.Answers.Count != 0);
        Assert.Equal(Peoples.Culture(People.Catfolk), a.Answers[^1].Text);
    }

    [Fact]
    public void LanMovementRequiresLowPoseToEnterOneBlockPassage()
    {
        using var f = new NetFixture(stepEvery: 1_000_000);
        var a = f.Join(1, "Alex");
        var w = f.Server.World;
        var p = w.Player(1)!;
        var feet = w.PlayerHeight(p);
        var x = p.X;
        var z = p.Z;
        w.World.SetBlock(x + 1, feet - 1, z, Block.Stone);
        w.World.SetBlock(x + 1, feet, z, Block.Air);
        w.World.SetBlock(x + 1, feet + 1, z, Block.Stone);

        a.Move(x + 1.25f, z + 0.5f);
        f.Run(ticks: 10);
        Assert.Equal(x, p.X);

        a.Move(x + 1.25f, z + 0.5f, PlayerPose.Kneeling);
        f.Run(until: () => p.X == x + 1);
        Assert.Equal(feet, w.PlayerHeight(p));
        Assert.False(w.TryStepPlayer(1, new Point(x + 1, z)));

        a.Move(x + 0.5f, z + 0.5f, PlayerPose.Sliding);
        f.Run(until: () => p.X == x);
        Assert.True(w.TryStepPlayer(1, new Point(x, z)));
    }

    [Fact]
    public void LanPeersSeePoseAndJumpWithoutChangingGroundHeight()
    {
        using var f = new NetFixture(stepEvery: 1_000_000);
        var a = f.Join(1, "Alex");
        var b = f.Join(2, "Bea");
        var w = f.Server.World;
        var p = w.Player(1)!;
        var feet = w.PlayerHeight(p);
        var x = a.X;
        var z = a.Z;

        a.Move(x, z, PlayerPose.Kneeling, 85);
        f.Run(until: () => b.Players.TryGetValue(1, out var view) && view.Pose == PlayerPose.Kneeling);
        Assert.Equal(0, b.Players[1].JumpCm);

        a.Move(x, z, PlayerPose.Sliding);
        f.Run(until: () => b.Players[1].Pose == PlayerPose.Sliding);

        w.World.SetBlock(p.X, feet + 2, p.Z, Block.Stone);
        a.Move(x, z, PlayerPose.Standing, byte.MaxValue);
        f.Run(until: () => b.Players[1].Pose == PlayerPose.Standing && b.Players[1].JumpCm > 0);
        Assert.Equal(25, b.Players[1].JumpCm);
        Assert.Equal(feet, w.PlayerHeight(p));
        Assert.Equal(feet, b.Players[1].FeetY);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void LanLeapCrossesTrenchAndCanLandBelowLaunch(int drop)
    {
        using var f = new NetFixture(stepEvery: 1_000_000);
        var a = f.Join(1, "Alex");
        var b = f.Join(2, "Bea");
        var w = f.Server.World;
        var p = w.Player(1)!;
        var feet = w.PlayerHeight(p);
        var x = p.X;
        var z = p.Z;
        for (var offset = 0; offset <= 4; offset++)
        {
            var floor = offset == 0 ? feet - 1 : offset == 1 ? feet - 4 : feet - 1 - drop;
            for (var y = feet - 4; y <= feet + 3; y++)
                w.World.SetBlock(x + offset, y, z, y == floor ? Block.Stone : Block.Air);
        }
        var started = false;
        var landed = false;
        a.LeapStarted += leap => started = leap.HasValue;
        a.LeapEnded += (_, _, _) => landed = true;
        a.RequestLeap(1, 0);
        f.Run(until: () => started && b.Players.TryGetValue(1, out var view) && view.JumpCm > 0);
        f.Run(until: () => landed);
        Assert.True(p.X >= x + 2);
        Assert.Equal(feet - drop, w.PlayerHeight(p));
        Assert.Equal(feet - drop, a.FeetY);
    }

    private static Point BridgeWest(GameWorld w) => new(w.World.Generator.BridgeMinX + 2, ValleyGenerator.BridgeZ);

    /// <summary>Walks a client in small steps (within the speed limit) until the server has it there.</summary>
    internal static void Walk(NetFixture f, ClientSession c, Point to)
    {
        f.Run(until: () =>
        {
            var p = f.Server.World.Player(c.PlayerId)!;
            if (p.X == to.X && p.Z == to.Z) return true;
            float dx = to.X + 0.5f - c.X, dz = to.Z + 0.5f - c.Z, d = MathF.Sqrt(dx * dx + dz * dz);
            if (d < 0.01f) { c.Move(to.X + 0.5f, to.Z + 0.5f); return false; }
            var step = Math.Min(d, 0.3f); // 6 m/s at 20 Hz
            c.Move(c.X + dx / d * step, c.Z + dz / d * step);
            return false;
        }, maxTicks: 2000);
    }

    [Fact]
    public void FourPlayers_GetTheirView_AndStayConsistentWithEdits()
    {
        using var f = new NetFixture();
        var clients = Enumerable.Range(1, 4).Select(i => f.Join(i, $"P{i}")).ToList();
        f.Run(until: () => clients.All(c => c.Chunks.Count == 98)); // 7 × 7 columns × 2 layers
        var w = f.Server.World;
        var p = w.Player(1)!;
        var y = w.StandHeight(new Point(p.X, p.Z));
        var target = new BlockPos(p.X + 2, y - 2, p.Z);
        var before = w.World.GetBlock(target);
        var id = clients[0].Edit(CommandKind.Mine, target);
        f.Run(until: () => clients[0].Acks.ContainsKey(id) && clients.All(c => c.GetBlock(target.X, target.Y, target.Z) == Block.Air));
        Assert.True(clients[0].Acks[id].Flags.HasFlag(AckFlags.Applied));
        Assert.Equal(1, clients[0].Inventory.GetValueOrDefault(before));
        f.Run(ticks: 20);
        foreach (var c in clients) f.AssertConsistent(c);
        Assert.All(clients, c => Assert.Equal(3, c.Players.Count));
        Assert.All(clients, c => Assert.NotEmpty(c.Npcs));
    }

    [Fact]
    public void Movement_IsSpeedLimited_AndCannotEnterTheRiver()
    {
        using var f = new NetFixture();
        var c = f.Join(1, "Alex");
        var start = f.Server.World.Player(1)!;
        var (sx, sz) = (start.X, start.Z);
        c.Move(sx + 100, sz); // teleport attempt
        f.Run(until: () => f.Server.PositionsClamped > 0);
        Assert.True(f.Server.World.Player(1)!.X - sx <= 2, "moved too far in one go");
        Assert.True(f.Server.PositionsClamped > 0);

        var g = f.Server.World.World.Generator;
        Walk(f, c, new Point(g.RiverX(560) - 6, 560));
        var water = new Point(g.RiverX(560), 560);
        for (var i = 0; i < 20; i++) { c.Move(c.X + 0.3f, c.Z); f.Run(ticks: 1); }
        Assert.True(f.Server.World.Player(1)!.X < water.X - 4, "walked into the river");
    }

    [Fact]
    public void AcksAndDeltas_OnlyAfterCommit()
    {
        using var f = new NetFixture();
        var a = f.Join(1, "Alex");
        var b = f.Join(2, "Bea");
        f.Run(until: () => b.Chunks.Count == 98);
        var w = f.Server.World;
        var p = w.Player(1)!;
        var target = new BlockPos(p.X + 2, w.StandHeight(new Point(p.X, p.Z)) - 2, p.Z);
        f.Server.CommitFault = () => throw new IOException("disk full");
        var id = a.Edit(CommandKind.Mine, target);
        f.Run(ticks: 30);
        Assert.True(f.Server.CommitFailures > 0);
        Assert.False(a.Acks.ContainsKey(id));                                   // no ack before the commit
        Assert.NotEqual(Block.Air, b.GetBlock(target.X, target.Y, target.Z));   // no delta before the commit
        f.Server.CommitFault = null;
        f.Run(until: () => a.Acks.ContainsKey(id) && b.GetBlock(target.X, target.Y, target.Z) == Block.Air);
        Assert.True(a.Acks[id].Flags.HasFlag(AckFlags.Applied));
    }

    [Fact]
    public void Reconnect_ResendsUnacked_WithoutDoubleEffect()
    {
        using var f = new NetFixture();
        var a = f.Join(1, "Alex");
        var w = f.Server.World;
        var p = w.Player(1)!;
        var y = w.StandHeight(new Point(p.X, p.Z));
        var targets = Enumerable.Range(2, 3).Select(dx => new BlockPos(p.X + dx, y - 2, p.Z)).ToList();
        foreach (var t in targets) a.Edit(CommandKind.Mine, t);
        a.Poll();
        a.Disconnect(); // acks may or may not have arrived
        f.Run(ticks: 5);
        a.Connect();
        f.Run(until: () => a.Connected && a.UnackedCount == 0);
        Assert.Equal(3, w.Inventories.Of(1).Values.Sum());
        Assert.Equal(3, a.Inventory.Values.Sum());

        var second = new ClientSession("127.0.0.1", f.Server.Port, 1, "Alex"); // same player twice: refused
        f.Clients.Add(second);
        f.Run(ticks: 40);
        Assert.False(second.Connected);
    }

    [Fact]
    public void MalformedPackets_DisconnectThePeer_ServerKeepsTicking()
    {
        using var f = new NetFixture();
        var a = f.Join(1, "Alex");
        var b = f.Join(2, "Bea");
        for (var i = 0; i < GameServer.MaxBadPackets; i++) a.SendRaw([(byte)Msg.Edit, 1, 2]);
        f.Run(until: () => !a.Connected);
        Assert.True(f.Server.BadPackets >= GameServer.MaxBadPackets);
        Assert.True(b.Connected);
    }

    [Fact]
    public void ServerCrash_ClientsReconnect_AndAckedEditsSurvive()
    {
        var dir = new TempDir();
        try
        {
            using var f = new NetFixture(db: dir.Db);
            var a = f.Join(1, "Alex");
            var w = f.Server.World;
            var p = w.Player(1)!;
            var y = w.StandHeight(new Point(p.X, p.Z));
            var t1 = new BlockPos(p.X + 2, y - 2, p.Z);
            var id = a.Edit(CommandKind.Mine, t1);
            f.Run(until: () => a.Acks.ContainsKey(id));
            Assert.True(a.Acks[id].Flags.HasFlag(AckFlags.Applied));
            var tick = f.Server.World.Tick;

            f.CrashAndRestart();
            Assert.Equal(Block.Air, f.Server.World.World.GetBlock(t1)); // acked means durable
            Assert.True(f.Server.World.Tick >= tick);
            a.Reconnect(); // a real client notices the lost server by timeout
            f.Run(until: () => a.Connected && a.Chunks.Count == 98, maxTicks: 1000);
            var id2 = a.Edit(CommandKind.Mine, t1 with { X = t1.X + 1 });
            f.Run(until: () => a.Acks.ContainsKey(id2));
            Assert.True(id2 > id); // ids continue after the restart
            Assert.Equal(2, f.Server.World.Inventories.Of(1).Values.Sum());
            f.Run(ticks: 10);
            f.AssertConsistent(a);
        }
        finally { dir.Dispose(); }
    }

    /// <summary>The gate scenario over the network: Alex breaks the bridge with real commands, Bea watches, the village repairs, Bea asks the fisher.</summary>
    [Fact]
    public void Gate_OverTheNetwork()
    {
        using var f = new NetFixture(stepEvery: 1); // one simulation step per tick, so the test does not take minutes
        var alex = f.Join(1, "Alex");
        var bea = f.Join(2, "Bea");
        var w = f.Server.World;
        var g = w.World.Generator;
        Walk(f, alex, BridgeWest(w));
        var fisher = w.Sim.Npcs.Single(n => n.Name.StartsWith("Fischer"));
        Walk(f, bea, fisher.Home);

        foreach (var t in BridgeGate.Targets(g))
            f.Run(until: () =>
            {
                if (w.World.GetBlock(t) != Block.Planks) return true;
                if (alex.UnackedCount == 0) alex.Edit(CommandKind.Mine, t); // an NPC standing on it means "Occupied": try again
                return false;
            });
        f.Run(until: () => alex.Inventory.GetValueOrDefault(Block.Planks) == 6 && BridgeGate.Targets(g).All(t => bea.GetBlock(t.X, t.Y, t.Z) == Block.Air));
        Assert.Contains(fisher.Memories, m => m.Kind == MemoryKind.WitnessedDamage && m.Culprit == 1);

        f.Run(until: () => !w.StructureStateOf(GameWorld.BridgeId).Damaged, maxTicks: 3000);
        f.Run(until: () => BridgeGate.Targets(g).All(t => bea.GetBlock(t.X, t.Y, t.Z) == Block.Planks));
        var asked = 0;
        f.Run(until: () =>
        {
            // The fisher strolls around: follow him and ask once close enough (the server ignores questions from afar).
            var me = w.Player(2)!;
            float dx = fisher.X + 0.5f - bea.X, dz = fisher.Z + 0.5f - bea.Z, d = MathF.Sqrt(dx * dx + dz * dz);
            if (d > 2) bea.Move(bea.X + dx / d * 0.3f, bea.Z + dz / d * 0.3f);
            if (fisher.Pos.Chebyshev(new Point(me.X, me.Z)) <= 6 && asked++ % 20 == 0) bea.Ask(fisher.Id, "Was ist mit der Brücke passiert?");
            return bea.Answers.Count > 0;
        }, maxTicks: 2000);
        Assert.Contains("Alex", bea.Answers[0].Text);
        f.Run(ticks: 10);
        f.AssertConsistent(alex);
        f.AssertConsistent(bea);
    }
}
