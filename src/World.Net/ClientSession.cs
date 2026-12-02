using LiteNetLib;
using LiteNetLib.Utils;
using World.Core.Sim;
using World.Core.Nav;
using World.Core.Voxel;

namespace World.Net;

/// <summary>
/// Engine-free client side of the protocol, used by the Godot client and by test bots.
/// Keeps the received chunks, applies deltas, tracks entities and inventory, and keeps every
/// command until the server acks it: unacked commands are resent in order after a reconnect
/// (same ids, so the server answers with the stored result instead of applying twice).
/// Call <see cref="Poll"/> regularly from one thread.
/// </summary>
public sealed class ClientSession : IBlockReader, IDisposable
{
    private readonly NetManager _net;
    private readonly NetDataWriter _w = new();
    private readonly SortedDictionary<int, Command> _unacked = new();
    private readonly string _host;
    private readonly int _port;
    private NetPeer? _server;
    private int _lastId;

    /// <param name="people">Choice for a new character; the server keeps a saved one and sends it back in Welcome.</param>
    public ClientSession(string host, int port, int playerId, string name, People people = People.Human, byte look = 0)
    {
        _host = host; _port = port;
        PlayerId = playerId; Name = name;
        (People, Look) = (people, look);
        var listener = new EventBasedNetListener();
        listener.PeerConnectedEvent += p => _server = p;
        listener.PeerDisconnectedEvent += (peer, info) =>
        {
            if (peer != _server) return; // an old connection timing out after a reconnect
            _server = null; Welcomed = false; LastDisconnect = info.Reason;
        };
        listener.NetworkReceiveEvent += (_, r, _, _) => OnReceive(r);
        _net = new NetManager(listener) { AutoRecycle = true, EnableStatistics = true, DisconnectTimeout = 10_000, ChannelsCount = Channels.Count };
        _net.Start();
        Connect();
    }

    public int PlayerId { get; }
    public string Name { get; }
    /// <summary>Own people and look: the choice until Welcome, then what the server has saved.</summary>
    public People People { get; private set; }
    public byte Look { get; private set; }
    public bool Welcomed { get; private set; }
    public bool Connected => _server != null && Welcomed;
    public DisconnectReason? LastDisconnect { get; private set; }
    public float X { get; private set; }
    public float Z { get; private set; }
    public short FeetY { get; private set; }
    public long ServerTick { get; private set; }
    public long BytesReceived => _net.Statistics.BytesReceived;

    public Dictionary<ChunkPos, ushort[]> Chunks { get; } = new();
    public Dictionary<int, (float X, float Z, short FeetY, PlayerPose Pose, byte JumpCm)> Players { get; } = new();
    public Point? FordStation { get; private set; }
    public TalProgress Progress { get; private set; }
    public bool WatchpostActive { get; private set; }
    public bool ArmorEquipped { get; private set; }
    public int Health { get; private set; } = 100;
    public (int Residents, int Families, int Homes, int Food, SettlementRank Rank, int Capacity, RaidStatus Raid) Settlement { get; private set; }
    public Dictionary<int, (int X, int Z, bool Child)> Npcs { get; } = new();
    public Dictionary<int, (Job Job, string Name)> Names { get; } = new();
    /// <summary>Animals in view, by creature id (own id space, separate from players and NPCs).</summary>
    public Dictionary<int, CreatureView> Creatures { get; } = new();
    public Dictionary<int, (People People, byte Look)> Looks { get; } = new();
    public Dictionary<ushort, int> Inventory { get; } = new();
    public Dictionary<int, (AckFlags Flags, EditError Error)> Acks { get; } = new();
    public List<(int Npc, string Text)> Answers { get; } = new();
    public int UnackedCount => _unacked.Count;

    /// <summary>Raised when a chunk must be remeshed: it arrived or changed, or a neighbour arrived or changed at the shared border.</summary>
    public event Action<ChunkPos>? ChunkChanged;

    /// <summary>Raised when the server unloads a chunk (out of view) or the view is reset.</summary>
    public event Action<ChunkPos>? ChunkRemoved;

    /// <summary>Committed cue for the visual fall. The settled wood comes from normal chunk data.</summary>
    public event Action<TreeFallView>? TreeFell;

    public void Connect()
    {
        LastDisconnect = null;
        var hello = new NetDataWriter();
        hello.Put(Protocol.Key, 64);
        hello.Put(PlayerId);
        hello.Put(Name, Protocol.MaxNameLength);
        hello.Put((byte)People);
        hello.Put(Look);
        _net.Connect(_host, _port, hello);
    }

    public void Disconnect()
    {
        _server?.Disconnect();
        _server = null;
        Welcomed = false;
    }

    /// <summary>Drops the current connection (e.g. after the server restarted) and connects again.</summary>
    public void Reconnect()
    {
        Disconnect();
        Connect();
    }

    public void Poll() => _net.PollEvents();

    public ushort GetBlock(int x, int y, int z) =>
        Chunks.TryGetValue(ChunkPos.FromWorld(x, y, z), out var b) ? b[Protocol.Index(x, y, z)] : Block.Air;

    public event Action<Leap?>? LeapStarted;
    public event Action<float, int, float>? LeapEnded;

    public void RequestLeap(float x, float z)
    {
        if (!Connected) return;
        _w.Reset(); _w.Put((byte)Msg.LeapRequest); _w.Put(x); _w.Put(z);
        _server!.Send(_w, Channels.Control, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Sends the local position (the server limits speed and may keep the old one).</summary>
    public void Move(float x, float z, PlayerPose pose = PlayerPose.Standing, byte jumpCm = 0)
    {
        (X, Z) = (x, z);
        if (!Connected) return;
        _w.Reset(); _w.Put((byte)Msg.Position); _w.Put(x); _w.Put(z); _w.Put((byte)pose); _w.Put(jumpCm);
        _server!.Send(_w, Channels.Control, DeliveryMethod.Sequenced);
    }

    /// <summary>Queues an edit with the next command id; returns the id.</summary>
    public int Edit(CommandKind kind, BlockPos p, ushort block = Block.Air)
    {
        var c = new Command(PlayerId, ++_lastId, kind, p.X, p.Y, p.Z, block);
        _unacked[c.Id] = c;
        if (Connected) Send(c);
        return c.Id;
    }

    /// <summary>Claim an ownerless farm animal or collect from an own one; journaled like an edit.</summary>
    public int DeliverBridgeDay(int fisher) => Edit(CommandKind.BridgeDayDelivery, new BlockPos(fisher, 0, 0));

    public int ToggleArmor() => Edit(CommandKind.ToggleArmor, default);

    public int UseBandage() => Edit(CommandKind.UseBandage, default);

    public int Craft(ushort output) => Edit(CommandKind.Craft, default, output);

    public int Hunt(int creature) => Edit(CommandKind.HuntAnimal, new BlockPos(creature, 0, 0));

    public int Herd(int creature) => Edit(CommandKind.HerdAnimal, new BlockPos(creature, 0, 0));

    public int Interact(int creature) => Edit(CommandKind.Interact, new BlockPos(creature, 0, 0));

    public void Ask(int npc, string question)
    {
        if (!Connected) return;
        _w.Reset(); _w.Put((byte)Msg.Ask); _w.Put(npc); _w.Put(question, Protocol.MaxTextLength);
        _server!.Send(_w, Channels.Control, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Raw bytes, for robustness tests only.</summary>
    public void SendRaw(byte[] data) => _server?.Send(data, Channels.Control, DeliveryMethod.ReliableOrdered);

    private void Send(Command c)
    {
        _w.Reset(); _w.Put((byte)Msg.Edit); _w.Put(c.Id); _w.Put((byte)c.Kind); _w.Put(c.X); _w.Put((short)c.Y); _w.Put(c.Z); _w.Put(c.Block);
        _server!.Send(_w, Channels.Control, DeliveryMethod.ReliableOrdered);
    }

    private void OnReceive(NetDataReader r)
    {
        switch ((Msg)r.GetByte())
        {
            case Msg.Welcome:
                r.GetInt();
                _lastId = Math.Max(_lastId, r.GetInt()); // ids keep increasing across sessions and restarts
                (X, Z, FeetY, ServerTick) = (r.GetFloat(), r.GetFloat(), r.GetShort(), r.GetLong());
                (People, Look) = ((People)r.GetByte(), r.GetByte());
                Welcomed = true;
                foreach (var old in Chunks.Keys.ToList()) ChunkRemoved?.Invoke(old);
                Chunks.Clear(); // the server streams the view again
                foreach (var c in _unacked.Values) Send(c); // in order, same ids
                break;
            case Msg.LeapStart:
                LeapStarted?.Invoke(r.GetBool()
                    ? new Leap(r.GetFloat(), r.GetShort(), r.GetFloat(), r.GetFloat(), r.GetShort(), r.GetFloat())
                    : null);
                break;
            case Msg.LeapEnd:
                (X, FeetY, Z) = (r.GetFloat(), r.GetShort(), r.GetFloat());
                LeapEnded?.Invoke(X, FeetY, Z);
                break;
            case Msg.ChunkData:
            {
                var pos = r.GetChunkPos();
                Chunks[pos] = Protocol.Decode(r.GetBytesWithLength());
                ChunkChanged?.Invoke(pos);
                foreach (var n in Neighbours(pos)) if (Chunks.ContainsKey(n)) ChunkChanged?.Invoke(n);
                break;
            }
            case Msg.ChunkUnload:
            {
                var pos = r.GetChunkPos();
                if (Chunks.Remove(pos)) ChunkRemoved?.Invoke(pos);
                break;
            }
            case Msg.BlockDelta:
            {
                ServerTick = r.GetLong();
                var n = r.GetUShort();
                for (var i = 0; i < n; i++)
                {
                    int x = r.GetInt(), y = r.GetShort(), z = r.GetInt();
                    var b = r.GetUShort();
                    var pos = ChunkPos.FromWorld(x, y, z);
                    if (!Chunks.TryGetValue(pos, out var blocks)) continue;
                    blocks[Protocol.Index(x, y, z)] = b;
                    ChunkChanged?.Invoke(pos);
                    foreach (var nb in BorderNeighbours(x, y, z)) if (Chunks.ContainsKey(nb)) ChunkChanged?.Invoke(nb);
                }
                break;
            }
            case Msg.TreeFall:
            {
                var tick = r.GetLong();
                var trunk = new BlockPos(r.GetShort(), r.GetShort(), r.GetShort());
                var direction = new Point(r.GetSByte(), r.GetSByte());
                var landing = new BlockPos[r.GetByte()];
                for (var i = 0; i < landing.Length; i++)
                    landing[i] = new BlockPos(r.GetShort(), r.GetShort(), r.GetShort());
                TreeFell?.Invoke(new TreeFallView(tick, trunk, direction, landing));
                break;
            }
            case Msg.Ack:
            {
                var id = r.GetInt();
                var flags = (AckFlags)r.GetByte();
                Acks[id] = (flags, (EditError)r.GetByte());
                _unacked.Remove(id);
                break;
            }
            case Msg.Entities:
            {
                ServerTick = r.GetLong();
                Players.Clear();
                for (int i = 0, n = r.GetByte(); i < n; i++) Players[r.GetInt()] = (r.GetFloat(), r.GetFloat(), r.GetShort(), (PlayerPose)r.GetByte(), r.GetByte());
                Npcs.Clear();
                for (int i = 0, n = r.GetUShort(); i < n; i++) Npcs[r.GetInt()] = (r.GetShort(), r.GetShort(), r.GetBool());
                Creatures.Clear();
                for (int i = 0, n = r.GetUShort(); i < n; i++)
                    Creatures[r.GetInt()] = new CreatureView((Species)r.GetByte(), r.GetShort(), r.GetShort(), r.GetInt(), r.GetByte(), r.GetByte(), r.GetBool(), r.GetBool(), r.GetShort(), (CrawlerMood)r.GetByte(), r.GetBool());
                Settlement = (r.GetUShort(), r.GetUShort(), r.GetUShort(), r.GetUShort(), (SettlementRank)r.GetByte(), r.GetUShort(), (RaidStatus)r.GetByte());
                Health = r.GetByte();
                ArmorEquipped = r.GetBool();
                WatchpostActive = r.GetBool();
                Progress = new TalProgress(r.GetBool(), (EncounterState)r.GetByte(), (EncounterState)r.GetByte());
                var fordX = r.GetShort();
                var fordZ = r.GetShort();
                FordStation = fordX >= 0 ? new Point(fordX, fordZ) : null;
                break;
            }
            case Msg.Names:
                for (int i = 0, n = r.GetUShort(); i < n; i++)
                {
                    var id = r.GetInt();
                    Names[id] = ((Job)r.GetByte(), r.GetString(Protocol.MaxNameLength));
                    Looks[id] = ((People)r.GetByte(), r.GetByte());
                }
                break;
            case Msg.Inventory:
                Inventory.Clear();
                for (int i = 0, n = r.GetUShort(); i < n; i++) Inventory[r.GetUShort()] = r.GetInt();
                break;
            case Msg.Answer:
                Answers.Add((r.GetInt(), r.GetString(Protocol.MaxTextLength)));
                break;
        }
    }

    private static IEnumerable<ChunkPos> Neighbours(ChunkPos p) =>
    [
        p with { X = p.X - 1 }, p with { X = p.X + 1 }, p with { Y = p.Y - 1 },
        p with { Y = p.Y + 1 }, p with { Z = p.Z - 1 }, p with { Z = p.Z + 1 },
    ];

    /// <summary>Chunks whose border faces depend on this block.</summary>
    private static IEnumerable<ChunkPos> BorderNeighbours(int x, int y, int z)
    {
        var p = ChunkPos.FromWorld(x, y, z);
        int lx = ChunkPos.Local(x), ly = ChunkPos.Local(y), lz = ChunkPos.Local(z);
        const int last = Chunk.Size - 1;
        if (lx == 0) yield return p with { X = p.X - 1 };
        if (lx == last) yield return p with { X = p.X + 1 };
        if (ly == 0) yield return p with { Y = p.Y - 1 };
        if (ly == last) yield return p with { Y = p.Y + 1 };
        if (lz == 0) yield return p with { Z = p.Z - 1 };
        if (lz == last) yield return p with { Z = p.Z + 1 };
    }

    public void Dispose() => _net.Stop();
}

/// <summary>An animal as the server last sent it. Owner 0 means nobody.</summary>
public readonly record struct CreatureView(Species Species, int X, int Z, int Owner, int Bond, int Produce, bool Following = false, bool PenResident = false, short FeetY = 0, CrawlerMood Mood = CrawlerMood.Resting, bool Juvenile = false);
