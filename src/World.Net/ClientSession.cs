using LiteNetLib;
using LiteNetLib.Utils;
using World.Core.Sim;
using World.Core.Voxel;

namespace World.Net;

/// <summary>
/// Engine-free client side of the protocol, used by the Godot client and by test bots.
/// Keeps the received chunks, applies deltas, tracks entities and inventory, and keeps every
/// command until the server acks it: unacked commands are resent in order after a reconnect
/// (same ids, so the server answers with the stored result instead of applying twice).
/// Call <see cref="Poll"/> regularly from one thread. The same rules hold over UDP and over
/// WebSocket (R1); the WebSocket path is the reference for the TypeScript client (R2).
/// </summary>
public sealed class ClientSession : IDisposable
{
    private readonly IServerLink _link;
    private readonly NetDataWriter _w = new();
    private readonly SortedDictionary<int, Command> _unacked = new();
    private bool _open;
    private int _lastId;

    /// <summary>Connects over UDP (LiteNetLib).</summary>
    public ClientSession(string host, int port, int playerId, string name)
        : this(new UdpServerLink(host, port), playerId, name) { }

    /// <summary>Connects over WebSocket, e.g. <c>ws://127.0.0.1:7778/</c>.</summary>
    public ClientSession(Uri webSocket, int playerId, string name)
        : this(new WebSocketServerLink(webSocket), playerId, name) { }

    private ClientSession(IServerLink link, int playerId, string name)
    {
        PlayerId = playerId; Name = name;
        _link = link;
        _link.Connected += () => _open = true;
        _link.Disconnected += reason => { _open = false; Welcomed = false; LastDisconnect = reason; };
        _link.Received += OnReceive;
        Connect();
    }

    public int PlayerId { get; }
    public string Name { get; }
    public bool Welcomed { get; private set; }
    public bool Connected => _open && Welcomed;
    /// <summary>Why the last connection ended, as the transport reports it.</summary>
    public string? LastDisconnect { get; private set; }
    public float X { get; private set; }
    public float Z { get; private set; }
    public long ServerTick { get; private set; }
    public long BytesReceived => _link.BytesReceived;

    public Dictionary<ChunkPos, ushort[]> Chunks { get; } = new();
    public Dictionary<int, (float X, float Z)> Players { get; } = new();
    public Dictionary<int, (int X, int Z)> Npcs { get; } = new();
    public Dictionary<int, (Job Job, string Name)> Names { get; } = new();
    public Dictionary<ushort, int> Inventory { get; } = new();
    public Dictionary<int, (AckFlags Flags, EditError Error)> Acks { get; } = new();
    public List<(int Npc, string Text)> Answers { get; } = new();
    public int UnackedCount => _unacked.Count;

    /// <summary>Raised when a chunk arrives or changes (for remeshing in the client).</summary>
    public event Action<ChunkPos>? ChunkChanged;

    public void Connect()
    {
        var hello = new NetDataWriter();
        hello.Put(Protocol.Key, 64);
        hello.Put(PlayerId);
        hello.Put(Name, Protocol.MaxNameLength);
        _link.Connect(hello.CopyData());
    }

    public void Disconnect()
    {
        _link.Disconnect();
        _open = false;
        Welcomed = false;
    }

    /// <summary>Drops the current connection (e.g. after the server restarted) and connects again.</summary>
    public void Reconnect()
    {
        Disconnect();
        Connect();
    }

    public void Poll() => _link.Poll();

    public ushort GetBlock(int x, int y, int z) =>
        Chunks.TryGetValue(ChunkPos.FromWorld(x, y, z), out var b) ? b[Protocol.Index(x, y, z)] : Block.Air;

    /// <summary>Sends the local position (the server limits speed and may keep the old one).</summary>
    public void Move(float x, float z)
    {
        (X, Z) = (x, z);
        if (!Connected) return;
        _w.Reset(); _w.Put((byte)Msg.Position); _w.Put(x); _w.Put(z);
        _link.Send(_w, Channels.Control, DeliveryMethod.Sequenced);
    }

    /// <summary>Queues an edit with the next command id; returns the id.</summary>
    public int Edit(CommandKind kind, BlockPos p, ushort block = Block.Air)
    {
        var c = new Command(PlayerId, ++_lastId, kind, p.X, p.Y, p.Z, block);
        _unacked[c.Id] = c;
        if (Connected) Send(c);
        return c.Id;
    }

    public void Ask(int npc, string question)
    {
        if (!Connected) return;
        _w.Reset(); _w.Put((byte)Msg.Ask); _w.Put(npc); _w.Put(question, Protocol.MaxTextLength);
        _link.Send(_w, Channels.Control, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Raw bytes, for robustness tests only.</summary>
    public void SendRaw(byte[] data) { if (_open) _link.Send(data, Channels.Control, DeliveryMethod.ReliableOrdered); }

    private void Send(Command c)
    {
        _w.Reset(); _w.Put((byte)Msg.Edit); _w.Put(c.Id); _w.Put((byte)c.Kind); _w.Put(c.X); _w.Put((short)c.Y); _w.Put(c.Z); _w.Put(c.Block);
        _link.Send(_w, Channels.Control, DeliveryMethod.ReliableOrdered);
    }

    private void OnReceive(NetDataReader r)
    {
        switch ((Msg)r.GetByte())
        {
            case Msg.Welcome:
                r.GetInt();
                _lastId = Math.Max(_lastId, r.GetInt()); // ids keep increasing across sessions and restarts
                (X, Z, ServerTick) = (r.GetFloat(), r.GetFloat(), r.GetLong());
                Welcomed = true;
                Chunks.Clear(); // the server streams the view again
                foreach (var c in _unacked.Values) Send(c); // in order, same ids
                break;
            case Msg.ChunkData:
            {
                var pos = r.GetChunkPos();
                Chunks[pos] = Protocol.Decode(r.GetBytesWithLength());
                ChunkChanged?.Invoke(pos);
                break;
            }
            case Msg.ChunkUnload:
                Chunks.Remove(r.GetChunkPos());
                break;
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
                }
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
                for (int i = 0, n = r.GetByte(); i < n; i++) Players[r.GetInt()] = (r.GetFloat(), r.GetFloat());
                Npcs.Clear();
                for (int i = 0, n = r.GetUShort(); i < n; i++) Npcs[r.GetInt()] = (r.GetShort(), r.GetShort());
                break;
            }
            case Msg.Names:
                for (int i = 0, n = r.GetUShort(); i < n; i++) Names[r.GetInt()] = ((Job)r.GetByte(), r.GetString(Protocol.MaxNameLength));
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

    public void Dispose() => _link.Dispose();
}
