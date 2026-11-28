using System.Diagnostics;
using LiteNetLib;
using LiteNetLib.Utils;
using VoxelCore;

namespace NetSim;

/// <summary>
/// Authoritative server: owns the world, validates edits, streams chunks by interest
/// and broadcasts block deltas once per tick. Single-threaded: everything runs in <see cref="Tick"/>.
/// </summary>
public sealed class GameServer : IDisposable
{
    public const string Key = "unwritten-realms-s3";

    private readonly NetManager _net;
    private readonly Dictionary<ChunkPos, ushort[]> _chunks = new();
    private readonly Dictionary<ChunkPos, byte[]> _encoded = new(); // cache, dropped on edit
    private readonly Dictionary<ChunkPos, ulong> _hashes = new();   // verification only, dropped on edit
    private readonly Dictionary<int, ClientState> _clients = new();
    private readonly List<(ClientState Client, int CmdId, BlockChange Change)> _pendingEdits = new();
    private readonly NetDataWriter _w = new();
    private readonly Stopwatch _encodeTime = new();

    public GameServer(int port, int seed, int viewChunks = 3, int chunkBudgetPerTick = 16, double encodeBudgetMs = 5,
        int worldChannels = Channels.DefaultWorld, int chunkBudgetPerTickTotal = 48)
    {
        ChunkBudgetPerTickTotal = chunkBudgetPerTickTotal;
        WorldChannels = worldChannels;
        EncodeBudgetMs = encodeBudgetMs;
        ViewChunks = viewChunks;
        ChunkBudgetPerTick = chunkBudgetPerTick;
        var generator = new TerrainGenerator(seed);
        for (var x = 0; x < WorldLayout.SideChunks; x++)
        for (var z = 0; z < WorldLayout.SideChunks; z++)
        for (var y = 0; y < WorldLayout.HeightChunks; y++)
        {
            var pos = new ChunkPos(WorldLayout.MinChunk + x, y, WorldLayout.MinChunk + z);
            _chunks[pos] = ChunkCodec.ToArray(generator.Generate(pos));
        }

        var listener = new EventBasedNetListener();
        listener.ConnectionRequestEvent += r => r.AcceptIfKey(Key);
        listener.PeerConnectedEvent += OnConnected;
        listener.PeerDisconnectedEvent += (peer, _) => _clients.Remove(peer.Id);
        listener.NetworkReceiveEvent += (peer, r, _, method) => OnReceive(peer, r, method);
        _net = new NetManager(listener) { EnableStatistics = true, AutoRecycle = true, DisconnectTimeout = 10_000, ChannelsCount = (byte)(1 + worldChannels) };
        if (!_net.Start(port)) throw new InvalidOperationException($"Port {port} not available");
    }

    public int ViewChunks { get; }
    /// <summary>Reliable ordered channels for world data. A lost packet only stalls its own channel.</summary>
    public int WorldChannels { get; }
    public int ChunkBudgetPerTick { get; }
    /// <summary>
    /// Chunks per tick for all clients together: caps the server upload during a mass join
    /// (48 x ~1.4 KB x 20 Hz = about 11 Mbit/s plus resends).
    /// </summary>
    public int ChunkBudgetPerTickTotal { get; }
    private int _chunkBudgetLeft;
    /// <summary>CPU time per tick for compressing chunks that are not cached yet, shared by all clients.</summary>
    public double EncodeBudgetMs { get; }
    public long ChunksEncoded { get; private set; }
    public long EncodedBytes { get; private set; }
    public long TickCount { get; private set; }
    public int ClientCount => _clients.Count;
    public long EditsApplied { get; private set; }
    public long EditsDuplicate { get; private set; }
    public long EditsRejected { get; private set; }
    public long BytesSent => _net.Statistics.BytesSent;
    public IEnumerable<ClientState> Clients => _clients.Values;

    public NetManager Net => _net;

    public ulong ChunkHash(ChunkPos pos)
    {
        if (!_hashes.TryGetValue(pos, out var h)) _hashes[pos] = h = ChunkCodec.Hash(_chunks[pos]);
        return h;
    }

    /// <summary>True if the last tick answered a verification request (test instrumentation, not gameplay).</summary>
    public bool LastTickVerified { get; private set; }

    /// <summary>One server tick: receive, apply edits, send deltas, stream chunks, send player states.</summary>
    public void Tick()
    {
        _net.PollEvents();
        var changes = ApplyEdits();
        _encodeTime.Restart();
        LastTickVerified = false;
        // Clients take turns being first for the shared chunk budget, so a mass join is spread fairly.
        var clients = _clients.Values.ToList();
        _chunkBudgetLeft = ChunkBudgetPerTickTotal;
        for (var k = 0; k < clients.Count; k++)
        {
            var c = clients[(int)((k + TickCount) % clients.Count)];
            SendDeltas(c, changes);
            StreamChunks(c);
            SendPlayers(c);
            if (c.VerifyRequested) { SendVerifyReply(c); LastTickVerified = true; }
        }
        TickCount++;
    }

    private void OnConnected(NetPeer peer)
    {
        var c = new ClientState(peer) { ConnectedAtTick = TickCount };
        _clients[peer.Id] = c;
        _w.Reset(); _w.Put((byte)Msg.Welcome); _w.Put(peer.Id);
        peer.Send(_w, Channels.Control, DeliveryMethod.ReliableOrdered);
    }

    private void OnReceive(NetPeer peer, NetPacketReader r, DeliveryMethod _)
    {
        if (!_clients.TryGetValue(peer.Id, out var c)) return;
        switch ((Msg)r.GetByte())
        {
            case Msg.Position:
                c.X = Math.Clamp(r.GetFloat(), -WorldLayout.HalfExtent, WorldLayout.HalfExtent - 1);
                c.Z = Math.Clamp(r.GetFloat(), -WorldLayout.HalfExtent, WorldLayout.HalfExtent - 1);
                break;
            case Msg.Edit:
                var cmdId = r.GetInt();
                _pendingEdits.Add((c, cmdId, new BlockChange(r.GetInt(), r.GetShort(), r.GetInt(), r.GetUShort())));
                break;
            case Msg.VerifyRequest:
                c.VerifyRequested = true;
                break;
        }
    }

    /// <summary>
    /// Commands are idempotent: each carries a per-client increasing id, delivered in order.
    /// An id at or below the last processed one is a resend and is acknowledged, not applied again.
    /// </summary>
    private List<BlockChange> ApplyEdits()
    {
        var changes = new List<BlockChange>();
        foreach (var (c, cmdId, e) in _pendingEdits)
        {
            EditResult result;
            if (cmdId <= c.LastCommandId) { result = EditResult.Duplicate; EditsDuplicate++; }
            else
            {
                c.LastCommandId = cmdId;
                if (TryApply(c, e)) { result = EditResult.Applied; EditsApplied++; changes.Add(e); }
                else { result = EditResult.Rejected; EditsRejected++; }
            }
            _w.Reset(); _w.Put((byte)Msg.Ack); _w.Put(cmdId); _w.Put((byte)result);
            c.Peer.Send(_w, Channels.Control, DeliveryMethod.ReliableUnordered); // acks are independent: never wait behind anything
        }
        _pendingEdits.Clear();
        return changes;
    }

    private bool TryApply(ClientState c, BlockChange e)
    {
        if (Math.Abs(e.X - c.X) > 8 || Math.Abs(e.Z - c.Z) > 8 || e.Y < 1 || e.Y > WorldLayout.MaxY) return false; // reach
        var pos = ChunkPos.FromWorld(e.X, e.Y, e.Z);
        if (!_chunks.TryGetValue(pos, out var blocks)) return false;
        var i = WorldLayout.WorldIndex(e.X, e.Y, e.Z);
        var current = blocks[i];
        var valid = e.Block == Block.Air ? current != Block.Air : current == Block.Air;
        if (!valid) return false; // e.g. two players placed into the same cell in one tick
        blocks[i] = e.Block;
        _encoded.Remove(pos);
        _hashes.Remove(pos);
        return true;
    }

    /// <summary>
    /// Deltas go on the channel of their chunk, the same channel that carried the chunk itself,
    /// so a delta can never overtake its chunk. Different chunks do not wait for each other.
    /// </summary>
    private void SendDeltas(ClientState c, List<BlockChange> changes)
    {
        foreach (var group in changes.Where(ch => c.Sent.Contains(ChunkPos.FromWorld(ch.X, ch.Y, ch.Z)))
                     .GroupBy(ch => Channels.World(ChunkPos.FromWorld(ch.X, ch.Y, ch.Z), WorldChannels)))
        {
            var list = group.ToList();
            _w.Reset(); _w.Put((byte)Msg.BlockDelta); _w.Put(TickCount); _w.Put((ushort)list.Count);
            foreach (var ch in list) { _w.Put(ch.X); _w.Put((short)ch.Y); _w.Put(ch.Z); _w.Put(ch.Block); }
            c.Peer.Send(_w, group.Key, DeliveryMethod.ReliableOrdered);
        }
    }

    /// <summary>Sends missing chunks inside the view, nearest first, bounded per tick; unloads far chunks.</summary>
    private void StreamChunks(ClientState c)
    {
        var center = ChunkPos.FromWorld((int)MathF.Floor(c.X), 0, (int)MathF.Floor(c.Z));
        foreach (var far in c.Sent.Where(p => Math.Max(Math.Abs(p.X - center.X), Math.Abs(p.Z - center.Z)) > ViewChunks + 1).ToList())
        {
            c.Sent.Remove(far);
            _w.Reset(); _w.Put((byte)Msg.ChunkUnload); _w.Put(far);
            c.Peer.Send(_w, Channels.World(far, WorldChannels), DeliveryMethod.ReliableOrdered);
        }

        var budget = Math.Min(ChunkBudgetPerTick, _chunkBudgetLeft);
        for (var ring = 0; ring <= ViewChunks && budget > 0; ring++)
        for (var dx = -ring; dx <= ring && budget > 0; dx++)
        for (var dz = -ring; dz <= ring && budget > 0; dz++)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != ring) continue;
            for (var y = 0; y < WorldLayout.HeightChunks && budget > 0; y++)
            {
                var pos = new ChunkPos(center.X + dx, y, center.Z + dz);
                if (!WorldLayout.InWorld(pos) || c.Sent.Contains(pos)) continue;
                if (!_encoded.TryGetValue(pos, out var data))
                {
                    if (_encodeTime.Elapsed.TotalMilliseconds > EncodeBudgetMs) continue; // next tick; cached chunks still go out
                    _encoded[pos] = data = ChunkCodec.Encode(_chunks[pos]);
                    ChunksEncoded++;
                    EncodedBytes += data.Length;
                }
                _w.Reset(); _w.Put((byte)Msg.ChunkData); _w.Put(pos); _w.PutBytesWithLength(data);
                c.Peer.Send(_w, Channels.World(pos, WorldChannels), DeliveryMethod.ReliableOrdered);
                c.Sent.Add(pos);
                c.ChunksSent++;
                budget--;
                _chunkBudgetLeft--;
            }
        }
    }

    private void SendPlayers(ClientState c)
    {
        _w.Reset(); _w.Put((byte)Msg.Players); _w.Put(TickCount);
        var others = _clients.Values.Where(o => o != c && Math.Abs(o.X - c.X) <= 128 && Math.Abs(o.Z - c.Z) <= 128).ToList();
        _w.Put((byte)others.Count);
        foreach (var o in others) { _w.Put(o.Peer.Id); _w.Put(o.X); _w.Put(o.Z); }
        c.Peer.Send(_w, Channels.Control, DeliveryMethod.Sequenced);
    }

    private void SendVerifyReply(ClientState c)
    {
        // One part per world channel, behind that channel's deltas: the client compares each part
        // when it arrives, so every chunk is checked against exactly the state it should have then.
        c.VerifyRequested = false;
        for (var ch = 0; ch < WorldChannels; ch++)
        {
            var channel = (byte)(1 + ch);
            var mine = c.Sent.Where(p => Channels.World(p, WorldChannels) == channel).ToList();
            _w.Reset(); _w.Put((byte)Msg.VerifyReply); _w.Put((byte)WorldChannels); _w.Put(mine.Count);
            foreach (var pos in mine) { _w.Put(pos); _w.Put(ChunkHash(pos)); }
            c.Peer.Send(_w, channel, DeliveryMethod.ReliableOrdered);
        }
    }

    public void Dispose() => _net.Stop();
}

public sealed class ClientState(NetPeer peer)
{
    public NetPeer Peer { get; } = peer;
    public float X { get; set; }
    public float Z { get; set; }
    public int LastCommandId { get; set; }
    public HashSet<ChunkPos> Sent { get; } = new();
    public long ChunksSent { get; set; }
    public long ConnectedAtTick { get; init; }
    public bool VerifyRequested { get; set; }
}
