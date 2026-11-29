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
    private readonly Dictionary<int, ClientState> _clients = new();         // by transport peer id, per connection
    private readonly Dictionary<int, PlayerState> _players = new();         // by stable player id, survives reconnects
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
        listener.ConnectionRequestEvent += OnConnectionRequest;
        listener.PeerConnectedEvent += OnConnected;
        listener.PeerDisconnectedEvent += (peer, _) => _clients.Remove(peer.Id); // PlayerState stays for a reconnect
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

    public const float MaxSpeed = 8f;   // m/s, bots walk at 5
    public const int MaxBadPackets = 10;
    public const int ReachHorizontal = 8, ReachVertical = 6;
    private static readonly ushort[] Placeable = [Block.Stone, Block.Dirt, Block.Grass, Block.Wood];

    public long BadPackets { get; private set; }
    public long PositionsClamped { get; private set; }

    /// <summary>
    /// Handshake: key plus a stable player id. In the game the id comes from the account/session
    /// login; in the spike the client states it. A second connection for an online player is refused.
    /// </summary>
    private void OnConnectionRequest(ConnectionRequest request)
    {
        try
        {
            var key = request.Data.GetString(64);
            var playerId = request.Data.GetInt();
            if (key != Key || playerId <= 0 || _clients.Values.Any(c => c.Player.Id == playerId)) { request.Reject(); return; }
            request.Accept().Tag = playerId; // the peer carries its player id into OnConnected
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or IndexOutOfRangeException)
        {
            request.Reject();
        }
    }

    private void OnConnected(NetPeer peer)
    {
        // Checked again here: two requests for the same player can both pass the handshake in one poll.
        if (peer.Tag is not int playerId || _clients.Values.Any(o => o.Player.Id == playerId)) { peer.Disconnect(); return; }
        if (!_players.TryGetValue(playerId, out var player)) _players[playerId] = player = new PlayerState(playerId);
        var c = new ClientState(peer, player) { ConnectedAtTick = TickCount };
        _clients[peer.Id] = c;
        _w.Reset(); _w.Put((byte)Msg.Welcome); _w.Put(playerId); _w.Put(player.LastCommandId);
        peer.Send(_w, Channels.Control, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>
    /// Every field is length-checked before it is read. Malformed packets are dropped and counted;
    /// a peer that keeps sending them is disconnected, so it cannot stall the single-threaded tick.
    /// </summary>
    private void OnReceive(NetPeer peer, NetPacketReader r, DeliveryMethod _)
    {
        if (!_clients.TryGetValue(peer.Id, out var c)) return;
        if (!TryHandle(c, r))
        {
            BadPackets++;
            if (++c.BadPackets >= MaxBadPackets) peer.Disconnect();
        }
    }

    private bool TryHandle(ClientState c, NetDataReader r)
    {
        if (r.AvailableBytes < 1) return false;
        switch ((Msg)r.GetByte())
        {
            case Msg.Position when r.AvailableBytes == 8:
                float x = r.GetFloat(), z = r.GetFloat();
                if (!float.IsFinite(x) || !float.IsFinite(z)) return false;
                MoveTo(c.Player, x, z);
                return true;
            case Msg.Edit when r.AvailableBytes == 4 + 4 + 2 + 4 + 2:
                var cmdId = r.GetInt();
                _pendingEdits.Add((c, cmdId, new BlockChange(r.GetInt(), r.GetShort(), r.GetInt(), r.GetUShort())));
                return true;
            case Msg.VerifyRequest when r.AvailableBytes == 0:
                c.VerifyRequested = true;
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Server-side movement: the reported position is accepted only within the speed limit. The
    /// budget is measured from where the player stood at the start of this tick, so several
    /// reports in one tick share one step instead of each getting a new one.
    /// </summary>
    private void MoveTo(PlayerState p, float x, float z)
    {
        x = Math.Clamp(x, -WorldLayout.HalfExtent, WorldLayout.HalfExtent - 1);
        z = Math.Clamp(z, -WorldLayout.HalfExtent, WorldLayout.HalfExtent - 1);
        if (!p.HasPosition) // first report = spawn (the game will choose it)
        {
            (p.X, p.Z, p.AnchorX, p.AnchorZ, p.AnchorTick, p.AllowedTicks, p.HasPosition) = (x, z, x, z, TickCount, 1, true);
            return;
        }
        if (p.AnchorTick != TickCount)
        {
            p.AllowedTicks = (int)Math.Clamp(TickCount - p.AnchorTick, 1, Harness.TickHz); // at most 1 s of catch-up
            (p.AnchorX, p.AnchorZ, p.AnchorTick) = (p.X, p.Z, TickCount);
        }
        var maxStep = MaxSpeed * p.AllowedTicks / Harness.TickHz + 0.5f;
        float dx = x - p.AnchorX, dz = z - p.AnchorZ, d = MathF.Sqrt(dx * dx + dz * dz);
        if (d > maxStep) { x = p.AnchorX + dx / d * maxStep; z = p.AnchorZ + dz / d * maxStep; PositionsClamped++; }
        (p.X, p.Z) = (x, z);
    }

    /// <summary>
    /// Commands are idempotent per player (not per connection): each carries an increasing id,
    /// delivered in order. An id at or below the last processed one is a resend, also after a
    /// reconnect; it gets the stored result and is not applied again. Surviving a server restart
    /// needs the ids in the save (S2 commits them with their effect); the slice combines both.
    /// </summary>
    private List<BlockChange> ApplyEdits()
    {
        var changes = new List<BlockChange>();
        foreach (var (c, cmdId, e) in _pendingEdits)
        {
            EditResult result;
            var p = c.Player;
            if (cmdId <= p.LastCommandId) { result = EditResult.Duplicate; EditsDuplicate++; }
            else
            {
                p.LastCommandId = cmdId;
                if (TryApply(p, e)) { result = EditResult.Applied; EditsApplied++; changes.Add(e); }
                else { result = EditResult.Rejected; EditsRejected++; }
            }
            _w.Reset(); _w.Put((byte)Msg.Ack); _w.Put(cmdId); _w.Put((byte)result);
            c.Peer.Send(_w, Channels.Control, DeliveryMethod.ReliableUnordered); // acks are independent: never wait behind anything
        }
        _pendingEdits.Clear();
        return changes;
    }

    /// <summary>
    /// Server-side checks: reach in all three axes from where the server has the player, valid
    /// block ids only. Not in the spike: inventory (S2 has it), tools, permissions, line of sight.
    /// </summary>
    private bool TryApply(PlayerState p, BlockChange e)
    {
        if (e.Block != Block.Air && !Placeable.Contains(e.Block)) return false;
        if (e.Y < 1 || e.Y > WorldLayout.MaxY || !p.HasPosition) return false;
        if (Math.Abs(e.X - p.X) > ReachHorizontal || Math.Abs(e.Z - p.Z) > ReachHorizontal) return false;
        var feet = StandHeight((int)MathF.Floor(p.X), (int)MathF.Floor(p.Z));
        if (Math.Abs(e.Y - feet) > ReachVertical) return false;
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

    /// <summary>Height the player stands on (top solid block + 1) in a column; spike: no physics, no caves.</summary>
    private int StandHeight(int x, int z)
    {
        for (var y = WorldLayout.MaxY; y >= 0; y--)
            if (_chunks.TryGetValue(ChunkPos.FromWorld(x, y, z), out var b) && b[WorldLayout.WorldIndex(x, y, z)] != Block.Air)
                return y + 1;
        return 0;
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
        var center = ChunkPos.FromWorld((int)MathF.Floor(c.Player.X), 0, (int)MathF.Floor(c.Player.Z));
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
        var me = c.Player;
        var others = _clients.Values.Select(o => o.Player).Where(o => o != me && Math.Abs(o.X - me.X) <= 128 && Math.Abs(o.Z - me.Z) <= 128).ToList();
        _w.Put((byte)others.Count);
        foreach (var o in others) { _w.Put(o.Id); _w.Put(o.X); _w.Put(o.Z); }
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

/// <summary>Per player, kept across reconnects (in the game: part of the save).</summary>
public sealed class PlayerState(int id)
{
    public int Id { get; } = id;
    public float X { get; set; }
    public float Z { get; set; }
    public bool HasPosition { get; set; }
    // Movement budget: position at the start of the current tick and how many ticks it covers.
    public float AnchorX { get; set; }
    public float AnchorZ { get; set; }
    public long AnchorTick { get; set; }
    public int AllowedTicks { get; set; }
    public int LastCommandId { get; set; }
}

/// <summary>Per connection: what this client has received.</summary>
public sealed class ClientState(NetPeer peer, PlayerState player)
{
    public NetPeer Peer { get; } = peer;
    public PlayerState Player { get; } = player;
    public int BadPackets { get; set; }
    public HashSet<ChunkPos> Sent { get; } = new();
    public long ChunksSent { get; set; }
    public long ConnectedAtTick { get; init; }
    public bool VerifyRequested { get; set; }
}
