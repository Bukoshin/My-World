using System.Diagnostics;
using LiteNetLib;
using LiteNetLib.Utils;
using VoxelCore;

namespace NetSim;

/// <summary>
/// Headless player: walks around, mines and places blocks near itself, keeps a local copy of
/// every chunk it received and applies deltas to it. Can resend commands to test idempotency.
/// </summary>
public sealed class BotClient : IDisposable
{
    private readonly NetManager _net;
    private readonly Random _rng;
    private readonly NetDataWriter _w = new();
    private readonly Dictionary<int, long> _pendingSince = new();
    private readonly Dictionary<BlockChange, long> _pendingVisible = new();
    private readonly Dictionary<int, BlockChange> _changeOf = new();
    private readonly HashSet<int> _verifyParts = new();
    private int _verifyCompared, _verifyMismatches;
    private NetPeer? _server;
    private float _targetX, _targetZ;
    private int _nextCmd = 1;
    private long _tick;

    private readonly string _host;
    private readonly int _port;
    private readonly Dictionary<int, BlockChange> _unacked = new(); // resent after a reconnect

    public BotClient(string host, int port, int seed, int worldChannels = Channels.DefaultWorld, int? playerId = null)
    {
        _host = host; _port = port;
        PlayerId = playerId ?? seed;
        _rng = new Random(seed);
        var listener = new EventBasedNetListener();
        listener.PeerConnectedEvent += p => _server = p;
        listener.NetworkReceiveEvent += (_, r, channel, _) => OnReceive(r, channel);
        _net = new NetManager(listener) { AutoRecycle = true, EnableStatistics = true, DisconnectTimeout = 10_000, ChannelsCount = (byte)(1 + worldChannels) };
        _net.Start();
        Connect();
        X = _targetX = _rng.Next(-200, 200);
        Z = _targetZ = _rng.Next(-200, 200);
    }

    public NetManager Net => _net;
    public int PlayerId { get; }
    public long Replayed { get; private set; }

    private void Connect()
    {
        var hello = new NetDataWriter();
        hello.Put(GameServer.Key, 64);
        hello.Put(PlayerId);
        _net.Connect(_host, _port, hello);
    }

    /// <summary>Drops the connection without telling the server anything else (like a cable pull).</summary>
    public void Disconnect()
    {
        _server?.Disconnect();
        _server = null;
        Id = -1;
    }

    public void Reconnect() => Connect();
    public Dictionary<ChunkPos, ushort[]> Chunks { get; } = new();
    public bool Connected => _server != null && Id >= 0;
    public int Id { get; private set; } = -1;
    public float X { get; private set; }
    public float Z { get; private set; }
    public double EditsPerSecond { get; set; } = 2;
    public double DuplicateChance { get; set; } = 0.05;
    public bool Editing { get; set; } = true;
    /// <summary>Negative control for the consistency check: ignore every block delta.</summary>
    public bool DropDeltas { get; set; }
    public long Sent, Duplicates, Applied, AckDuplicate, Rejected, DeltasReceived, ChunksReceived;
    public List<double> AckMs { get; } = new();
    /// <summary>Edit sent until the server's delta for it is applied locally: what the player sees.</summary>
    public List<double> VisibleMs { get; } = new();
    /// <summary>Set by the harness once the join phase is over; later samples go to the steady lists.</summary>
    public bool Steady { get; set; }
    public List<double> SteadyAckMs { get; } = new();
    public List<double> SteadyVisibleMs { get; } = new();
    public int VisiblePlayers { get; private set; }

    /// <summary>Result of the last verification: (chunks compared, mismatches), null while pending.</summary>
    public (int Compared, int Mismatches)? Verify { get; private set; }

    public void Poll() => _net.PollEvents();

    /// <summary>One client tick at the server rate (20 Hz): move, maybe edit, send position.</summary>
    public void Tick()
    {
        _tick++;
        if (!Connected) return;
        Walk(5f / 20f);
        _w.Reset(); _w.Put((byte)Msg.Position); _w.Put(X); _w.Put(Z);
        _server!.Send(_w, Channels.Control, DeliveryMethod.Sequenced);
        if (Editing && _rng.NextDouble() < EditsPerSecond / 20) TryEdit();
    }

    public void RequestVerify()
    {
        Verify = null;
        _verifyParts.Clear(); _verifyCompared = 0; _verifyMismatches = 0;
        _w.Reset(); _w.Put((byte)Msg.VerifyRequest);
        _server!.Send(_w, Channels.Control, DeliveryMethod.ReliableOrdered);
    }

    private void Walk(float step)
    {
        float dx = _targetX - X, dz = _targetZ - Z, d = MathF.Sqrt(dx * dx + dz * dz);
        if (d < 1)
        {
            _targetX = Math.Clamp(X + _rng.Next(-60, 61), -240, 240);
            _targetZ = Math.Clamp(Z + _rng.Next(-60, 61), -240, 240);
            return;
        }
        X += dx / d * step; Z += dz / d * step;
    }

    private void TryEdit()
    {
        int x = (int)MathF.Floor(X) + _rng.Next(-5, 6), z = (int)MathF.Floor(Z) + _rng.Next(-5, 6);
        var top = TopSolid(x, z);
        if (top < 1) return;
        var mine = _rng.Next(2) == 0;
        var change = mine ? new BlockChange(x, top, z, Block.Air) : new BlockChange(x, top + 1, z, Block.Dirt);
        if (change.Y > WorldLayout.MaxY) return;
        var id = _nextCmd++;
        SendEdit(id, change);
        _pendingSince[id] = Stopwatch.GetTimestamp();
        _pendingVisible[change] = Stopwatch.GetTimestamp();
        _changeOf[id] = change;
        _unacked[id] = change;
        Sent++;
        if (_rng.NextDouble() < DuplicateChance) { SendEdit(id, change); Duplicates++; } // simulated resend
    }

    private void SendEdit(int id, BlockChange c)
    {
        _w.Reset(); _w.Put((byte)Msg.Edit); _w.Put(id); _w.Put(c.X); _w.Put((short)c.Y); _w.Put(c.Z); _w.Put(c.Block);
        _server!.Send(_w, Channels.Control, DeliveryMethod.ReliableOrdered); // commands stay in order
    }

    private int TopSolid(int x, int z)
    {
        for (var y = WorldLayout.MaxY; y >= 0; y--)
        {
            if (!Chunks.TryGetValue(ChunkPos.FromWorld(x, y, z), out var blocks)) return -1;
            if (blocks[WorldLayout.WorldIndex(x, y, z)] != Block.Air) return y;
        }
        return -1;
    }

    private void OnReceive(NetPacketReader r, byte channel)
    {
        switch ((Msg)r.GetByte())
        {
            case Msg.Welcome:
                Id = r.GetInt();
                var lastProcessed = r.GetInt();
                Chunks.Clear(); // the server streams everything again for the new connection
                _nextCmd = Math.Max(_nextCmd, lastProcessed + 1);
                foreach (var (cmd, edit) in _unacked.OrderBy(kv => kv.Key)) { SendEdit(cmd, edit); Replayed++; } // ids stay the same
                break;
            case Msg.ChunkData:
                var pos = r.GetChunkPos();
                Chunks[pos] = ChunkCodec.Decode(r.GetBytesWithLength());
                ChunksReceived++;
                break;
            case Msg.ChunkUnload: Chunks.Remove(r.GetChunkPos()); break;
            case Msg.BlockDelta:
                r.GetLong();
                var n = r.GetUShort();
                for (var i = 0; i < n; i++)
                {
                    int x = r.GetInt(), y = r.GetShort(), z = r.GetInt();
                    var block = r.GetUShort();
                    if (!DropDeltas && Chunks.TryGetValue(ChunkPos.FromWorld(x, y, z), out var blocks)) blocks[WorldLayout.WorldIndex(x, y, z)] = block;
                    if (_pendingVisible.Remove(new BlockChange(x, y, z, block), out var sent)) (Steady ? SteadyVisibleMs : VisibleMs).Add(Stopwatch.GetElapsedTime(sent).TotalMilliseconds);
                    DeltasReceived++;
                }
                break;
            case Msg.Ack:
                var id = r.GetInt();
                var result = (EditResult)r.GetByte();
                _unacked.Remove(id);
                if (result == EditResult.Duplicate) { AckDuplicate++; break; }
                if (result == EditResult.Applied) Applied++; else Rejected++;
                if (_changeOf.Remove(id, out var change) && result == EditResult.Rejected) _pendingVisible.Remove(change); // never becomes visible
                if (_pendingSince.Remove(id, out var t)) (Steady ? SteadyAckMs : AckMs).Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds);
                break;
            case Msg.Players:
                r.GetLong();
                VisiblePlayers = r.GetByte();
                break;
            case Msg.VerifyReply:
                int parts = r.GetByte(), count = r.GetInt();
                for (var i = 0; i < count; i++)
                {
                    var p = r.GetChunkPos();
                    var hash = r.GetULong();
                    if (!Chunks.TryGetValue(p, out var local) || ChunkCodec.Hash(local) != hash) _verifyMismatches++;
                }
                _verifyCompared += count;
                _verifyParts.Add(channel);
                if (_verifyParts.Count == parts) Verify = (_verifyCompared, _verifyMismatches);
                break;
        }
    }

    public void Dispose() => _net.Stop();
}
