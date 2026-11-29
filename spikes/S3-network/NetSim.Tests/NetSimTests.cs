using LiteNetLib;
using LiteNetLib.Utils;
using NetSim;
using VoxelCore;
using Xunit;

public class CodecTests
{
    [Fact]
    public void Chunk_RoundTripsThroughBrotli_AndHashDetectsOneBlock()
    {
        var chunk = new TerrainGenerator(1).Generate(new ChunkPos(0, 1, 0));
        var blocks = ChunkCodec.ToArray(chunk);
        var decoded = ChunkCodec.Decode(ChunkCodec.Encode(blocks));
        Assert.Equal(blocks, decoded);
        Assert.Equal(ChunkCodec.Hash(blocks), ChunkCodec.Hash(decoded));
        decoded[WorldLayout.WorldIndex(-5, 40, 7)] ^= 1;
        Assert.NotEqual(ChunkCodec.Hash(blocks), ChunkCodec.Hash(decoded));
    }

    [Fact]
    public void WorldChannels_AreStablePerChunk_AndSpreadOverAll()
    {
        var used = new HashSet<byte>();
        for (var x = -8; x < 8; x++)
        for (var z = -8; z < 8; z++)
        for (var y = 0; y < 3; y++)
        {
            var p = new ChunkPos(x, y, z);
            var ch = Channels.World(p, 8);
            Assert.InRange(ch, (byte)1, (byte)8);
            Assert.Equal(ch, Channels.World(p, 8));
            used.Add(ch);
        }
        Assert.Equal(8, used.Count);
        Assert.Equal((byte)1, Channels.World(new ChunkPos(3, 1, -2), 1));
    }

    [Fact]
    public void Local_HandlesNegativeCoordinates()
    {
        Assert.Equal(31, WorldLayout.Local(-1));
        Assert.Equal(0, WorldLayout.Local(-32));
        Assert.Equal(5, WorldLayout.Local(37));
    }
}

public class ServerTests
{
    private static (GameServer Server, List<BotClient> Bots, bool Verified, Harness.ServerReport Report) Run(int port, int bots, double seconds, Action<BotClient>? setup = null)
    {
        var server = new GameServer(port, 1);
        using var cts = new CancellationTokenSource();
        Harness.ServerReport? report = null;
        var thread = new Thread(() => report = Harness.RunServer(server, cts.Token));
        thread.Start();
        var clients = Enumerable.Range(0, bots).Select(i => new BotClient("127.0.0.1", port, 10 + i) { EditsPerSecond = 10, DuplicateChance = 0.2 }).ToList();
        clients.ForEach(c => setup?.Invoke(c));
        var verified = Harness.RunBots(clients, seconds);
        cts.Cancel();
        thread.Join();
        return (server, clients, verified, report!);
    }

    [Fact]
    public void Bots_StayConsistent_AndResendsAreNotAppliedTwice()
    {
        var (server, bots, verified, _) = Run(9150, 4, 3);
        try
        {
            Assert.True(verified);
            Assert.All(bots, b => Assert.Equal(0, b.Verify!.Value.Mismatches));
            Assert.True(bots.Sum(b => b.Verify!.Value.Compared) > 0);
            Assert.True(bots.Sum(b => b.Duplicates) > 0);
            Assert.Equal(bots.Sum(b => b.Duplicates), server.EditsDuplicate);
            Assert.Equal(bots.Sum(b => b.Sent), server.EditsApplied + server.EditsRejected);
        }
        finally { bots.ForEach(b => b.Dispose()); server.Dispose(); }
    }

    [Fact]
    public void NegativeControl_BotIgnoringDeltas_IsDetected()
    {
        var (server, bots, verified, _) = Run(9160, 3, 3, b => b.DropDeltas = true);
        try
        {
            Assert.True(verified);
            Assert.True(server.EditsApplied > 0);
            Assert.True(bots.Sum(b => b.Verify!.Value.Mismatches) > 0);
        }
        finally { bots.ForEach(b => b.Dispose()); server.Dispose(); }
    }

    [Fact]
    public void Consistent_Under5PercentLossAndDelay()
    {
        var server = new GameServer(9170, 1);
        using var proxy = new LossyProxy(9171, 9170, 5, 20);
        using var cts = new CancellationTokenSource();
        var thread = new Thread(() => Harness.RunServer(server, cts.Token));
        thread.Start();
        var bots = Enumerable.Range(0, 3).Select(i => new BotClient("127.0.0.1", 9171, 30 + i) { EditsPerSecond = 10 }).ToList();
        try
        {
            Assert.True(Harness.RunBots(bots, 3));
            Assert.True(proxy.Dropped > 0);
            Assert.All(bots, b => Assert.Equal(0, b.Verify!.Value.Mismatches));
        }
        finally { cts.Cancel(); thread.Join(); bots.ForEach(b => b.Dispose()); server.Dispose(); }
    }
}

public class HardeningTests
{
    private static void Pump(GameServer server, IEnumerable<BotClient> bots, int ticks, Action<int>? each = null)
    {
        for (var t = 0; t < ticks; t++)
        {
            server.Tick();
            foreach (var b in bots) { b.Poll(); b.Tick(); }
            each?.Invoke(t);
            Thread.Sleep(5);
        }
    }

    [Fact]
    public void Reconnect_ReplaysUnackedEdits_WithoutApplyingAnyTwice()
    {
        using var server = new GameServer(9180, 1);
        using var bot = new BotClient("127.0.0.1", 9180, 7, playerId: 42) { EditsPerSecond = 20, DuplicateChance = 0 };
        Pump(server, [bot], 80);
        Assert.True(bot.Sent > 0);

        // Edits go out, then the connection drops before their acks arrive.
        for (var i = 0; i < 5; i++) bot.Tick();
        bot.Net.TriggerUpdate();
        Thread.Sleep(20);
        server.Tick();          // server applies them, acks are queued
        bot.Disconnect();       // ... but the bot never reads them
        Pump(server, [], 10);

        bot.Reconnect();
        Pump(server, [bot], 120);
        bot.Editing = false;
        Pump(server, [bot], 40);
        Assert.True(bot.Connected);
        Assert.True(bot.Replayed > 0);
        Assert.Equal(bot.Sent, server.EditsApplied + server.EditsRejected); // each edit decided exactly once
        Assert.Equal(bot.Replayed, server.EditsDuplicate);                  // all replays recognized

        bot.RequestVerify();
        Pump(server, [bot], 40);
        Assert.Equal(0, bot.Verify!.Value.Mismatches);
    }

    [Fact]
    public void SecondConnectionForOnlinePlayer_IsRefused()
    {
        using var server = new GameServer(9181, 1);
        using var a = new BotClient("127.0.0.1", 9181, 1, playerId: 5);
        using var b = new BotClient("127.0.0.1", 9181, 2, playerId: 5);
        Pump(server, [a], 40);
        Pump(server, [a, b], 60);
        Assert.True(a.Connected);
        Assert.False(b.Connected);
        Assert.Equal(1, server.ClientCount);
    }

    [Fact]
    public void ServerRejects_FarAwayEdits_UnknownBlocks_AndTeleports()
    {
        using var server = new GameServer(9182, 1);
        var listener = new EventBasedNetListener();
        var acks = new List<EditResult>();
        listener.NetworkReceiveEvent += (_, r, _, _) => { if ((Msg)r.GetByte() == Msg.Ack) { r.GetInt(); acks.Add((EditResult)r.GetByte()); } };
        var net = new NetManager(listener) { ChannelsCount = 1 + Channels.DefaultWorld };
        net.Start();
        var hello = new NetDataWriter(); hello.Put(GameServer.Key, 64); hello.Put(77);
        var peer = net.Connect("127.0.0.1", 9182, hello);
        void Send(Action<NetDataWriter> fill) { var w = new NetDataWriter(); fill(w); peer.Send(w, Channels.Control, DeliveryMethod.ReliableOrdered); }
        void Run(int ticks) { for (var i = 0; i < ticks; i++) { server.Tick(); net.PollEvents(); Thread.Sleep(5); } }
        Run(30);

        Send(w => { w.Put((byte)Msg.Position); w.Put(0f); w.Put(0f); });
        Run(5);
        Send(w => { w.Put((byte)Msg.Position); w.Put(200f); w.Put(200f); }); // teleport attempt
        Run(5);
        Assert.True(server.PositionsClamped > 0);

        // Many small reports in one tick share one step budget.
        var clampedBefore = server.PositionsClamped;
        for (var i = 1; i <= 10; i++) { var f = i * 0.9f; Send(w => { w.Put((byte)Msg.Position); w.Put(f); w.Put(0f); }); }
        net.TriggerUpdate();
        Thread.Sleep(30);
        server.Tick(); // all ten arrive in this single tick
        Assert.True(server.PositionsClamped > clampedBefore);

        int id = 0;
        void Edit(int x, int y, int z, ushort block) => Send(w => { w.Put((byte)Msg.Edit); w.Put(++id); w.Put(x); w.Put((short)y); w.Put(z); w.Put(block); });
        Edit(150, 50, 150, Block.Air);   // far away (the teleport did not count)
        Edit(1, 90, 1, Block.Dirt);      // above vertical reach
        Edit(1, 50, 1, 999);             // unknown block id
        Run(10);
        Assert.Equal(3, acks.Count);
        Assert.All(acks, a => Assert.Equal(EditResult.Rejected, a));
        Assert.Equal(0, server.EditsApplied);
        net.Stop();
    }

    [Fact]
    public void MalformedPackets_AreDropped_SenderDisconnected_ServerKeepsServing()
    {
        using var server = new GameServer(9183, 1);
        using var good = new BotClient("127.0.0.1", 9183, 3, playerId: 1) { EditsPerSecond = 10 };
        var net = new NetManager(new EventBasedNetListener()) { ChannelsCount = 1 + Channels.DefaultWorld };
        net.Start();
        var hello = new NetDataWriter(); hello.Put(GameServer.Key, 64); hello.Put(2);
        var evil = net.Connect("127.0.0.1", 9183, hello);
        var rng = new Random(1);
        Pump(server, [good], 40, _ => net.PollEvents());
        Pump(server, [good], 60, _ =>
        {
            net.PollEvents();
            if (evil.ConnectionState != ConnectionState.Connected) return;
            var junk = new byte[rng.Next(0, 6)];   // too short for any message, or wrong type
            rng.NextBytes(junk);
            evil.Send(junk, Channels.Control, DeliveryMethod.ReliableOrdered);
        });
        good.Editing = false;
        Pump(server, [good], 30, _ => net.PollEvents());
        good.RequestVerify();
        Pump(server, [good], 30, _ => net.PollEvents());

        Assert.True(server.BadPackets >= GameServer.MaxBadPackets);
        Assert.Equal(1, server.ClientCount);              // the sender of junk was disconnected
        Assert.True(good.Connected);
        Assert.Equal(0, good.Verify!.Value.Mismatches);
        net.Stop();
    }
}
