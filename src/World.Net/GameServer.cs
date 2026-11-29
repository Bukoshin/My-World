using LiteNetLib;
using LiteNetLib.Utils;
using World.Ai;
using World.Core.Dialog;
using World.Core.Nav;
using World.Core.Sim;
using World.Core.Voxel;
using World.Persistence;

namespace World.Net;

/// <summary>
/// Dedicated server (D-014): hosts one <see cref="GameWorld"/> with its store and talks LiteNetLib.
/// Single threaded, everything happens in <see cref="Tick"/>:
/// receive → apply commands → (every <see cref="StepEvery"/> ticks) simulate → commit → publish.
/// Nothing leaves the server before the commit that made it durable: acks, block deltas, chunk
/// snapshots and inventories are only sent after a successful commit (integration contract S2/S3).
/// </summary>
public sealed class GameServer : IDisposable
{
    public const int TickHz = 20;
    public const float MaxSpeed = 8f; // m/s
    public const int MaxBadPackets = 10;
    public const int ViewChunks = 3;  // 7 × 7 chunk columns, about 224 m: covers the 2.5D view (~128 m) with margin
    public const int EntityRadius = 96;
    public const int ChunkBudgetPerClient = 16;
    public const int ChunkBudgetTotal = 48;

    private readonly SqliteWorldStore _store;
    private readonly NetManager _net;
    private readonly NetDataWriter _w = new();
    private readonly Dictionary<int, Client> _clients = new();          // by peer id
    private readonly Dictionary<int, Motion> _motion = new();           // by player id, survives reconnects
    private readonly List<(Client Client, Command Cmd)> _edits = new();
    private readonly List<(BlockPos Pos, ushort Block)> _pendingDeltas = new();
    private readonly Dictionary<ChunkPos, (int Version, byte[] Data)> _encoded = new();
    private readonly DialogQueue? _dialogs;
    private readonly Dictionary<long, PendingAsk> _asks = new();
    private readonly List<double> _dialogMs = new();
    private long _nextTicket;
    private bool _stepped;

    /// <param name="dialogs">LLM dialog queue (owned by the server from now on); null answers from the template only.</param>
    public GameServer(SqliteWorldStore store, int seed, int port = 0, int stepEvery = 10, DialogQueue? dialogs = null)
    {
        _store = store;
        _dialogs = dialogs;
        StepEvery = stepEvery;
        World = store.LoadOrCreate(seed);
        World.BlockChanged += (_, pos, _, after) => _pendingDeltas.Add((pos, after));

        var listener = new EventBasedNetListener();
        listener.ConnectionRequestEvent += OnConnectionRequest;
        listener.PeerConnectedEvent += OnConnected;
        listener.PeerDisconnectedEvent += (peer, _) => _clients.Remove(peer.Id);
        listener.NetworkReceiveEvent += (peer, r, _, _) => OnReceive(peer, r);
        _net = new NetManager(listener) { AutoRecycle = true, EnableStatistics = true, DisconnectTimeout = 10_000, ChannelsCount = Channels.Count };
        if (!_net.Start(port)) throw new InvalidOperationException($"Port {port} not available.");
    }

    public GameWorld World { get; }
    public int Port => _net.LocalPort;
    /// <summary>Network ticks per simulation step: 10 at 20 Hz = 0.5 s game time per step.</summary>
    public int StepEvery { get; }
    public long TickCount { get; private set; }
    public int ClientCount => _clients.Count;
    public long BytesSent => _net.Statistics.BytesSent;
    public long BadPackets { get; private set; }
    public long PositionsClamped { get; private set; }
    public long CommitFailures { get; private set; }
    public double LastCommitMs { get; private set; }
    /// <summary>Answers sent, by source.</summary>
    public Dictionary<DialogSource, int> AnswersBySource { get; } = new();
    /// <summary>Server side dialog latency: question received until the validated answer is sent (I10), last 1000.</summary>
    public IReadOnlyList<double> DialogLatenciesMs => _dialogMs;

    /// <summary>Test hook, forwarded to the store.</summary>
    public Action? CommitFault { set => _store.FaultInjection = value; }

    public void Tick()
    {
        _net.PollEvents();
        DeliverAnswers();
        foreach (var (c, cmd) in _edits) World.Apply(cmd);
        var hadEdits = _edits.Count > 0;
        _edits.Clear();
        if (++TickCount % StepEvery == 0) { World.Step(); _stepped = true; }

        if (hadEdits || _stepped || World.Commands.New.Count > 0 || _pendingDeltas.Count > 0)
        {
            var dirtyInventories = World.Inventories.Dirty.ToList();
            IReadOnlyList<CommandRecord> acks;
            var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            try { acks = _store.Commit(World); }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                CommitFailures++; // state stays dirty; nothing is published; the next tick retries
                return;
            }
            LastCommitMs = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
            _stepped = false;
            Publish(acks, dirtyInventories);
        }

        var budget = ChunkBudgetTotal;
        var clients = _clients.Values.ToList();
        for (var k = 0; k < clients.Count; k++)
        {
            var c = clients[(int)((k + TickCount) % clients.Count)]; // fair share of the chunk budget
            StreamChunks(c, ref budget);
            SendEntities(c);
        }
    }

    private void Publish(IReadOnlyList<CommandRecord> acks, List<int> dirtyInventories)
    {
        foreach (var a in acks)
        {
            var c = _clients.Values.FirstOrDefault(x => x.Player == a.Player);
            if (c == null) continue; // offline: the client resends after reconnect and gets the stored result
            var flags = (a.Result.Applied ? AckFlags.Applied : 0) | (a.Result.Duplicate ? AckFlags.Duplicate : 0) |
                        (a.Result.Expired ? AckFlags.Expired : 0) | (a.Result.Invalid ? AckFlags.Invalid : 0);
            _w.Reset(); _w.Put((byte)Msg.Ack); _w.Put(a.Id); _w.Put((byte)flags); _w.Put((byte)a.Result.Error);
            c.Peer.Send(_w, Channels.Control, DeliveryMethod.ReliableUnordered);
        }

        foreach (var c in _clients.Values)
            foreach (var group in _pendingDeltas.Where(d => c.Sent.Contains(ChunkPos.FromWorld(d.Pos.X, d.Pos.Y, d.Pos.Z)))
                         .GroupBy(d => Channels.Of(ChunkPos.FromWorld(d.Pos.X, d.Pos.Y, d.Pos.Z))))
            {
                var list = group.ToList();
                _w.Reset(); _w.Put((byte)Msg.BlockDelta); _w.Put(World.Tick); _w.Put((ushort)list.Count);
                foreach (var (p, b) in list) { _w.Put(p.X); _w.Put((short)p.Y); _w.Put(p.Z); _w.Put(b); }
                c.Peer.Send(_w, group.Key, DeliveryMethod.ReliableOrdered); // same channel as the chunk: never overtakes it
            }
        _pendingDeltas.Clear();

        foreach (var c in _clients.Values.Where(c => dirtyInventories.Contains(c.Player)))
            SendInventory(c);
    }

    // ---- Connections. ----

    /// <summary>
    /// Handshake: key, player id and name. The slice trusts the stated id (LAN, D-014); accounts come
    /// with internet multiplayer. A second connection for a player who is online is refused.
    /// </summary>
    private void OnConnectionRequest(ConnectionRequest request)
    {
        try
        {
            var key = request.Data.GetString(64);
            var id = request.Data.GetInt();
            var name = request.Data.GetString(Protocol.MaxNameLength);
            if (key != Protocol.Key || id <= 0 || id >= GameWorld.FirstNpcId || string.IsNullOrWhiteSpace(name) ||
                _clients.Values.Any(c => c.Player == id)) { request.Reject(); return; }
            request.Accept().Tag = (id, name);
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or IndexOutOfRangeException)
        {
            request.Reject();
        }
    }

    private void OnConnected(NetPeer peer)
    {
        if (peer.Tag is not (int id, string name) || _clients.Values.Any(o => o.Player == id)) { peer.Disconnect(); return; }
        var player = World.Player(id) ?? World.AddPlayer(id, name, ValleySetup.Walkable(World, ValleySetup.VillageCenter(World.World.Generator)));
        if (!_motion.TryGetValue(id, out var m)) _motion[id] = m = new Motion { X = player.X + 0.5f, Z = player.Z + 0.5f };
        m.AnchorTick = -1;
        var c = new Client(peer, id);
        _clients[peer.Id] = c;
        _w.Reset(); _w.Put((byte)Msg.Welcome); _w.Put(id); _w.Put(World.Commands.LastId(id)); _w.Put(m.X); _w.Put(m.Z); _w.Put(World.Tick);
        peer.Send(_w, Channels.Control, DeliveryMethod.ReliableOrdered);
        SendInventory(c);
    }

    /// <summary>Every field is length-checked; a peer that keeps sending garbage is disconnected.</summary>
    private void OnReceive(NetPeer peer, NetDataReader r)
    {
        if (!_clients.TryGetValue(peer.Id, out var c)) return;
        if (TryHandle(c, r)) return;
        BadPackets++;
        if (++c.BadPackets >= MaxBadPackets) peer.Disconnect();
    }

    private bool TryHandle(Client c, NetDataReader r)
    {
        if (r.AvailableBytes < 1) return false;
        switch ((Msg)r.GetByte())
        {
            case Msg.Position when r.AvailableBytes == 8:
                float x = r.GetFloat(), z = r.GetFloat();
                if (!float.IsFinite(x) || !float.IsFinite(z)) return false;
                MoveTo(c.Player, x, z);
                return true;
            case Msg.Edit when r.AvailableBytes == 4 + 1 + 4 + 2 + 4 + 2:
                var id = r.GetInt();
                var kind = r.GetByte();
                if (kind > (byte)CommandKind.Place) return false;
                _edits.Add((c, new Command(c.Player, id, (CommandKind)kind, r.GetInt(), r.GetShort(), r.GetInt(), r.GetUShort())));
                return _edits.Count(e => e.Client == c) <= 64; // bounded input queue per tick
            case Msg.Ask when r.AvailableBytes >= 4 + 2:
                var npcId = r.GetInt();
                if (!r.TryGetString(out var question) || question.Length > Protocol.MaxTextLength) return false;
                Ask(c, npcId, question);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Server-side movement (S3): the reported position is accepted only within the speed limit,
    /// measured from where the player stood at the start of this tick; columns without ground
    /// (river, tree trunk) cannot be entered.
    /// </summary>
    private void MoveTo(int player, float x, float z)
    {
        var m = _motion[player];
        x = Math.Clamp(x, 0, VoxelWorld.SizeX - 0.01f);
        z = Math.Clamp(z, 0, VoxelWorld.SizeZ - 0.01f);
        if (m.AnchorTick != TickCount)
        {
            m.AllowedTicks = m.AnchorTick < 0 ? 1 : (int)Math.Clamp(TickCount - m.AnchorTick, 1, TickHz);
            (m.AnchorX, m.AnchorZ, m.AnchorTick) = (m.X, m.Z, TickCount);
        }
        var maxStep = MaxSpeed * m.AllowedTicks / TickHz + 0.5f;
        float dx = x - m.AnchorX, dz = z - m.AnchorZ, d = MathF.Sqrt(dx * dx + dz * dz);
        if (d > maxStep) { x = m.AnchorX + dx / d * maxStep; z = m.AnchorZ + dz / d * maxStep; PositionsClamped++; }
        var column = new Point((int)MathF.Floor(x), (int)MathF.Floor(z));
        if (World.StandHeight(column) == Walkability.NoGround) { PositionsClamped++; return; }
        (m.X, m.Z) = (x, z);
        World.MovePlayer(player, column);
    }

    // ---- Dialog (S5 in the slice, integration contracts I06–I10). ----

    private sealed record PendingAsk(int Player, int Npc, string Question, string FactsKey, long Received);

    /// <summary>
    /// A question never blocks the tick: without a model it is answered from the template at once;
    /// with a model it is queued with an immutable snapshot of the NPC's own facts, and the answer
    /// is sent by a later tick (<see cref="DeliverAnswers"/>). Dialog never changes the world.
    /// </summary>
    private void Ask(Client c, int npcId, string question)
    {
        var npc = World.Npc(npcId);
        var me = World.Player(c.Player)!;
        if (npc == null || npc.Pos.Chebyshev(new Point(me.X, me.Z)) > 8) return; // too far away to talk: ignored
        var received = System.Diagnostics.Stopwatch.GetTimestamp();
        if (_dialogs == null) { SendAnswer(c, npc, FallbackDialog.Answer(World, npc, question), DialogSource.Fallback, received); return; }
        if (_asks.Values.Any(a => a.Player == c.Player)) { SendAnswer(c, npc, FallbackDialog.Answer(World, npc, question), DialogSource.Busy, received); return; }

        var request = DialogRequest.For(World, npc, me.Name, question);
        var ticket = ++_nextTicket;
        if (!_dialogs.TrySubmit(ticket, request)) { SendAnswer(c, npc, FallbackDialog.Answer(World, npc, question), DialogSource.Busy, received); return; }
        _asks[ticket] = new PendingAsk(c.Player, npcId, question, FactsKey(request.Facts), received);
    }

    /// <summary>
    /// Finished model answers, checked again against the NPC as it is now (I08): if its facts
    /// changed while the model was writing, the answer is outdated and the template answers from
    /// the current state. The suggested action goes through <see cref="ActionGate"/> and is not executed.
    /// </summary>
    private void DeliverAnswers()
    {
        while (_dialogs != null && _dialogs.TryTake(out var o))
        {
            if (!_asks.Remove(o.Ticket, out var ask)) continue;
            var c = _clients.Values.FirstOrDefault(x => x.Player == ask.Player);
            var npc = World.Npc(ask.Npc);
            if (c == null || npc == null) continue; // left meanwhile: nobody to answer
            if (o.Response is { } r && FactsKey(FallbackDialog.Facts(World, npc)) == ask.FactsKey)
            {
                _ = ActionGate.Authorize(r.Action); // always "none" in the slice: dialog cannot act
                SendAnswer(c, npc, r.Say, DialogSource.Llm, ask.Received);
            }
            else
                SendAnswer(c, npc, FallbackDialog.Answer(World, npc, ask.Question), o.Response != null ? DialogSource.Stale : o.Source, ask.Received);
        }
    }

    private static string FactsKey(IReadOnlyList<MemoryFact> facts) => string.Join("|", facts.Select(f => $"{f.EventId}:{f.Text}"));

    private void SendAnswer(Client c, NpcRecord npc, string text, DialogSource source, long received)
    {
        _w.Reset(); _w.Put((byte)Msg.Answer); _w.Put(npc.Id); _w.Put((byte)source); _w.Put(PromptBuilder.Clean(text), Protocol.MaxTextLength);
        c.Peer.Send(_w, Channels.Control, DeliveryMethod.ReliableOrdered);
        AnswersBySource[source] = AnswersBySource.GetValueOrDefault(source) + 1;
        if (_dialogMs.Count == 1000) _dialogMs.RemoveAt(0);
        _dialogMs.Add(System.Diagnostics.Stopwatch.GetElapsedTime(received).TotalMilliseconds);
    }

    // ---- World data. ----

    /// <summary>Missing chunks in view, nearest first, within the per-client and total budget; far chunks are unloaded.</summary>
    private void StreamChunks(Client c, ref int budget)
    {
        var p = World.Player(c.Player)!;
        var center = ChunkPos.FromWorld(p.X, 0, p.Z);
        foreach (var far in c.Sent.Where(s => Math.Max(Math.Abs(s.X - center.X), Math.Abs(s.Z - center.Z)) > ViewChunks + 1).ToList())
        {
            c.Sent.Remove(far);
            _w.Reset(); _w.Put((byte)Msg.ChunkUnload); _w.Put(far);
            c.Peer.Send(_w, Channels.Of(far), DeliveryMethod.ReliableOrdered);
        }

        var mine = ChunkBudgetPerClient;
        for (var ring = 0; ring <= ViewChunks && mine > 0 && budget > 0; ring++)
        for (var dz = -ring; dz <= ring; dz++)
        for (var dx = -ring; dx <= ring; dx++)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != ring) continue;
            for (var y = 0; y < VoxelWorld.SizeY / Chunk.Size; y++)
            {
                var pos = new ChunkPos(center.X + dx, y, center.Z + dz);
                if (mine <= 0 || budget <= 0 || c.Sent.Contains(pos)) continue;
                var chunk = World.World.GetChunk(pos);
                if (chunk == null) continue;
                if (!_encoded.TryGetValue(pos, out var enc) || enc.Version != chunk.Version)
                    _encoded[pos] = enc = (chunk.Version, Protocol.Encode(chunk.Blocks));
                _w.Reset(); _w.Put((byte)Msg.ChunkData); _w.Put(pos); _w.PutBytesWithLength(enc.Data);
                c.Peer.Send(_w, Channels.Of(pos), DeliveryMethod.ReliableOrdered);
                c.Sent.Add(pos);
                mine--; budget--;
            }
        }
    }

    private void SendEntities(Client c)
    {
        var me = World.Player(c.Player)!;
        var here = new Point(me.X, me.Z);
        var players = _clients.Values.Where(o => o != c).Select(o => o.Player).ToList();
        var npcs = World.Sim.Npcs.Where(n => n.Pos.Chebyshev(here) <= EntityRadius).ToList();

        var unnamed = npcs.Where(n => c.Named.Add(n.Id)).Select(n => (n.Id, Job: (byte)n.Job, n.Name))
            .Concat(players.Where(id => c.Named.Add(id)).Select(id => (Id: id, Job: Protocol.PlayerJob, World.Player(id)!.Name))).ToList();
        if (unnamed.Count > 0)
        {
            _w.Reset(); _w.Put((byte)Msg.Names); _w.Put((ushort)unnamed.Count);
            foreach (var n in unnamed) { _w.Put(n.Id); _w.Put(n.Job); _w.Put(n.Name, Protocol.MaxNameLength); }
            c.Peer.Send(_w, Channels.Control, DeliveryMethod.ReliableOrdered);
        }

        _w.Reset(); _w.Put((byte)Msg.Entities); _w.Put(World.Tick);
        _w.Put((byte)players.Count);
        foreach (var id in players) { var m = _motion[id]; _w.Put(id); _w.Put(m.X); _w.Put(m.Z); }
        _w.Put((ushort)npcs.Count);
        foreach (var n in npcs) { _w.Put(n.Id); _w.Put((short)n.X); _w.Put((short)n.Z); }
        c.Peer.Send(_w, Channels.Control, DeliveryMethod.Sequenced);
    }

    private void SendInventory(Client c)
    {
        var inv = World.Inventories.Of(c.Player).Where(kv => kv.Value > 0).ToList();
        _w.Reset(); _w.Put((byte)Msg.Inventory); _w.Put((ushort)inv.Count);
        foreach (var (b, n) in inv) { _w.Put(b); _w.Put(n); }
        c.Peer.Send(_w, Channels.Control, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Clean shutdown: commit what is there, then stop. A crash skips this (tests do that on purpose).</summary>
    public void Shutdown()
    {
        try { _store.Commit(World); } catch (Exception e) when (e is not OutOfMemoryException) { CommitFailures++; }
        _net.Stop();
        _dialogs?.Dispose();
    }

    public void Dispose()
    {
        _net.Stop();
        _dialogs?.Dispose();
    }

    private sealed class Client(NetPeer peer, int player)
    {
        public NetPeer Peer { get; } = peer;
        public int Player { get; } = player;
        public int BadPackets { get; set; }
        public HashSet<ChunkPos> Sent { get; } = new();
        public HashSet<int> Named { get; } = new();
    }

    private sealed class Motion
    {
        public float X, Z, AnchorX, AnchorZ;
        public long AnchorTick = -1;
        public int AllowedTicks;
    }
}
