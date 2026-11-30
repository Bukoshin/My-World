using LiteNetLib;
using LiteNetLib.Utils;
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
    private readonly List<(BlockPos Trunk, Point Direction, IReadOnlyList<BlockPos> Landing)> _pendingFalls = new();
    private readonly Dictionary<ChunkPos, (int Version, byte[] Data)> _encoded = new();
    private bool _stepped;

    public GameServer(SqliteWorldStore store, int seed, int port = 0, int stepEvery = 10, int? returnToVillagePlayer = null)
    {
        _store = store;
        StepEvery = stepEvery;
        World = store.LoadOrCreate(seed);
        if (returnToVillagePlayer is int id && World.Player(id) != null)
            World.MovePlayer(id, ValleySetup.StartingPoint(World));
        World.BlockChanged += (_, pos, _, after) => _pendingDeltas.Add((pos, after));
        World.TreeFelled += (trunk, direction, segments) => _pendingFalls.Add((trunk, direction, segments));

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

    /// <summary>Test hook, forwarded to the store.</summary>
    public Action? CommitFault { set => _store.FaultInjection = value; }

    public void Tick()
    {
        _net.PollEvents();
        foreach (var (c, cmd) in _edits) World.Apply(cmd);
        var hadEdits = _edits.Count > 0;
        _edits.Clear();
        AdvanceLeaps(hadEdits);
        if (++TickCount % StepEvery == 0) { World.Step(_clients.Values.Select(c => c.Player).ToHashSet()); _stepped = true; }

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

        foreach (var (trunk, direction, segments) in _pendingFalls)
        {
            var chunk = ChunkPos.FromWorld(trunk.X, trunk.Y, trunk.Z);
            _w.Reset(); _w.Put((byte)Msg.TreeFall); _w.Put(World.Tick);
            _w.Put((short)trunk.X); _w.Put((short)trunk.Y); _w.Put((short)trunk.Z);
            _w.Put((sbyte)direction.X); _w.Put((sbyte)direction.Z); _w.Put((byte)segments.Count);
            foreach (var segment in segments)
            {
                _w.Put((short)segment.X); _w.Put((short)segment.Y); _w.Put((short)segment.Z);
            }
            foreach (var c in _clients.Values.Where(c => c.Sent.Contains(chunk)))
                c.Peer.Send(_w, Channels.Of(chunk), DeliveryMethod.ReliableOrdered);
        }
        _pendingFalls.Clear();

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
            var people = request.Data.GetByte();
            var look = request.Data.GetByte();
            // An invalid people or look is refused at the door, so it can never be saved (a known player's choice is kept anyway).
            if (key != Protocol.Key || id <= 0 || id >= GameWorld.FirstNpcId || string.IsNullOrWhiteSpace(name) ||
                !Peoples.IsValid(people, look) || _clients.Values.Any(c => c.Player == id)) { request.Reject(); return; }
            request.Accept().Tag = (id, name, (People)people, look);
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or IndexOutOfRangeException)
        {
            request.Reject();
        }
    }

    private void OnConnected(NetPeer peer)
    {
        if (peer.Tag is not (int id, string name, People people, byte look) || _clients.Values.Any(o => o.Player == id)) { peer.Disconnect(); return; }
        var player = World.Player(id) ?? World.AddPlayer(id, name, ValleySetup.StartingPoint(World), people, look);
        if (!_motion.TryGetValue(id, out var m)) _motion[id] = m = new Motion { X = player.X + 0.5f, Z = player.Z + 0.5f };
        m.AnchorTick = -1;
        var c = new Client(peer, id);
        _clients[peer.Id] = c;
        _w.Reset(); _w.Put((byte)Msg.Welcome); _w.Put(id); _w.Put(World.Commands.LastId(id)); _w.Put(m.X); _w.Put(m.Z); _w.Put((short)World.PlayerHeight(player)); _w.Put(World.Tick);
        _w.Put((byte)player.People); _w.Put(player.Look);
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
            case Msg.Position when r.AvailableBytes == 10:
                float x = r.GetFloat(), z = r.GetFloat();
                if (!float.IsFinite(x) || !float.IsFinite(z)) return false;
                var pose = (PlayerPose)r.GetByte();
                var jump = r.GetByte();
                if (pose is not (PlayerPose.Standing or PlayerPose.Kneeling or PlayerPose.Sliding)) return false;
                MoveTo(c.Player, x, z, pose, jump);
                return true;
            case Msg.LeapRequest when r.AvailableBytes == 8:
                StartLeap(c, r.GetFloat(), r.GetFloat());
                return true;
            case Msg.Edit when r.AvailableBytes == 4 + 1 + 4 + 2 + 4 + 2:
                var id = r.GetInt();
                var kind = r.GetByte();
                if (kind is not ((byte)CommandKind.Mine or (byte)CommandKind.Place
                    or (byte)CommandKind.Interact or (byte)CommandKind.HerdAnimal or (byte)CommandKind.HuntAnimal or (byte)CommandKind.Craft or (byte)CommandKind.UseBandage or (byte)CommandKind.ToggleArmor or (byte)CommandKind.BridgeDayDelivery or (byte)CommandKind.LowerGround or (byte)CommandKind.RaiseGround or (byte)CommandKind.LevelGround
                    or (byte)CommandKind.LowerArea or (byte)CommandKind.RaiseArea or (byte)CommandKind.LevelArea))
                    return false;
                _edits.Add((c, new Command(c.Player, id, (CommandKind)kind, r.GetInt(), r.GetShort(), r.GetInt(), r.GetUShort())));
                return _edits.Count(e => e.Client == c) <= 64; // bounded input queue per tick
            case Msg.Ask when r.AvailableBytes >= 4 + 2:
                var npcId = r.GetInt();
                if (!r.TryGetString(out var question) || question.Length > Protocol.MaxTextLength) return false;
                var npc = World.Npc(npcId);
                var me = World.Player(c.Player)!;
                if (npc == null || npc.Pos.Chebyshev(new Point(me.X, me.Z)) > 8) return true; // too far away to talk: ignored
                _w.Reset(); _w.Put((byte)Msg.Answer); _w.Put(npcId); _w.Put(FallbackDialog.Answer(World, npc, question, c.Player), Protocol.MaxTextLength);
                c.Peer.Send(_w, Channels.Control, DeliveryMethod.ReliableOrdered);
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
    private void MoveTo(int player, float x, float z, PlayerPose pose, byte jump)
    {
        var m = _motion[player];
        if (m.Leap != null) return;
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
        if (!World.TryStepPlayer(player, column, lowProfile: pose != PlayerPose.Standing)) { PositionsClamped++; return; }
        (m.X, m.Z, m.Pose, m.JumpCm) = (x, z, pose, pose == PlayerPose.Standing ? jump : (byte)0);
    }

    private void StartLeap(Client c, float dx, float dz)
    {
        var m = _motion[c.Player];
        if (m.Leap != null) return;
        var player = World.Player(c.Player)!;
        var leap = m.Pose == PlayerPose.Standing
            ? Leap.Find(World.World, m.X, World.PlayerHeight(player), m.Z, dx, dz)
            : null;
        _w.Reset(); _w.Put((byte)Msg.LeapStart); _w.Put(leap.HasValue);
        if (leap is { } plan)
        {
            m.Leap = plan;
            m.LeapStarted = TickCount;
            m.AirY = plan.Y;
            _w.Put(plan.X); _w.Put((short)plan.Y); _w.Put(plan.Z);
            _w.Put(plan.EndX); _w.Put((short)plan.EndY); _w.Put(plan.EndZ);
        }
        c.Peer.Send(_w, Channels.Control, DeliveryMethod.ReliableOrdered);
    }

    private void AdvanceLeaps(bool worldChanged)
    {
        foreach (var c in _clients.Values)
        {
            var m = _motion[c.Player];
            if (m.Leap is not { } leap) continue;
            var t = (TickCount - m.LeapStarted) / (TickHz * Leap.Duration);
            var blocked = worldChanged && !leap.IsClear(World.World);
            if (t < 1f && !blocked)
            {
                (m.X, m.AirY, m.Z) = leap.Sample(t);
                continue;
            }

            var target = new Point((int)leap.EndX, (int)leap.EndZ);
            if (!blocked && Walkability.CanStandAt(World.World, target.X, leap.EndY, target.Z))
            {
                var player = World.Player(c.Player)!;
                (player.X, player.Z, player.FeetY) = (target.X, target.Z, leap.EndY);
                (m.X, m.Z) = (leap.EndX, leap.EndZ);
            }
            else (m.X, m.Z) = (leap.X, leap.Z);

            m.Leap = null;
            m.JumpCm = 0;
            m.AnchorTick = -1;
            var y = World.PlayerHeight(World.Player(c.Player)!);
            _w.Reset(); _w.Put((byte)Msg.LeapEnd); _w.Put(m.X); _w.Put((short)y); _w.Put(m.Z);
            c.Peer.Send(_w, Channels.Control, DeliveryMethod.ReliableOrdered);
        }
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

        var unnamed = npcs.Where(n => c.Named.Add(n.Id)).Select(n => (n.Id, Job: (byte)n.Job, n.Name, People: Peoples.OfResident(n), Look: (byte)((n.Id - GameWorld.FirstNpcId) % Peoples.Looks)))
            .Concat(players.Where(id => c.Named.Add(id)).Select(id => World.Player(id)!)
                .Select(p => (p.Id, Job: Protocol.PlayerJob, p.Name, p.People, p.Look))).ToList();
        if (unnamed.Count > 0)
        {
            _w.Reset(); _w.Put((byte)Msg.Names); _w.Put((ushort)unnamed.Count);
            foreach (var n in unnamed) { _w.Put(n.Id); _w.Put(n.Job); _w.Put(n.Name, Protocol.MaxNameLength); _w.Put((byte)n.People); _w.Put(n.Look); }
            c.Peer.Send(_w, Channels.Control, DeliveryMethod.ReliableOrdered);
        }

        _w.Reset(); _w.Put((byte)Msg.Entities); _w.Put(World.Tick);
        _w.Put((byte)players.Count);
        foreach (var id in players)
        {
            var m = _motion[id];
            var p = World.Player(id)!;
            var y = m.Leap != null ? (int)MathF.Floor(m.AirY) : World.PlayerHeight(p);
            _w.Put(id); _w.Put(m.X); _w.Put(m.Z); _w.Put((short)y);
            _w.Put((byte)m.Pose);
            var clearance = m.JumpCm == 0 ? 0 : (int)MathF.Round(100 * Walkability.JumpClearance(World.World, p.X, y, p.Z));
            _w.Put(m.Leap != null ? (byte)MathF.Round((m.AirY - y) * 100f) : (byte)Math.Min(m.JumpCm, clearance));
        }
        _w.Put((ushort)npcs.Count);
        foreach (var n in npcs) { _w.Put(n.Id); _w.Put((short)n.X); _w.Put((short)n.Z); _w.Put(n.IsChild(World.Tick)); }
        var animals = World.Sim.Creatures.Where(a => a.Pos.Chebyshev(here) <= EntityRadius).ToList();
        _w.Put((ushort)animals.Count);
        foreach (var a in animals)
        {
            _w.Put(a.Id); _w.Put((byte)a.Species); _w.Put((short)a.X); _w.Put((short)a.Z);
            _w.Put(a.Owner ?? 0); _w.Put((byte)a.Bond); _w.Put((byte)a.Produce);
            _w.Put(a.Following); _w.Put(a.PenResident);
            _w.Put((short)(a.Species == Species.Crawler ? CrawlerCave.FloorHeight(World.World.Generator) : 0));
            _w.Put((byte)a.Mood);
            _w.Put(a.IsJuvenile(World.Tick));
        }
        _w.Put((ushort)World.Sim.Npcs.Count);
        _w.Put((ushort)World.Sim.Households.Count);
        _w.Put((ushort)World.Sim.Households.Count(h => h.Home != null));
        _w.Put((ushort)World.Sim.StoredFood);
        _w.Put((byte)SettlementGrowth.Rank(World));
        _w.Put((ushort)SettlementGrowth.FoodCapacity(World));
        _w.Put((byte)World.Sim.LastRaidStatus);
        _w.Put((byte)me.Health);
        _w.Put(me.ArmorEquipped);
        _w.Put(SettlementGrowth.HasWatchpost(World));
        var progress = TalProgress.Read(World);
        _w.Put(progress.BridgeIntact);
        _w.Put((byte)progress.Crawler);
        _w.Put((byte)progress.RootStag);
        _w.Put((short)(World.Sim.FordStation?.X ?? -1));
        _w.Put((short)(World.Sim.FordStation?.Z ?? -1));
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
    }

    public void Dispose() => _net.Stop();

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
        public PlayerPose Pose;
        public byte JumpCm;
        public Leap? Leap;
        public float AirY;
        public long LeapStarted;
    }
}
