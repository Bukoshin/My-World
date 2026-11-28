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
