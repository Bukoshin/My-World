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
    private readonly LiteNetManager _net;
    private readonly Random _rng;
    private readonly NetDataWriter _w = new();
    private readonly Dictionary<int, long> _pendingSince = new();
    private LiteNetPeer? _server;
    private float _targetX, _targetZ;
    private int _nextCmd = 1;
    private long _tick;

    public BotClient(string host, int port, int seed)
    {
        _rng = new Random(seed);
        var listener = new EventBasedLiteNetListener();
        listener.PeerConnectedEvent += p => _server = p;
        listener.NetworkReceiveEvent += (_, r, _) => OnReceive(r);
        _net = new LiteNetManager(listener) { AutoRecycle = true, EnableStatistics = true, DisconnectTimeout = 10_000 };
        _net.Start();
        _net.Connect(host, port, GameServer.Key);
        X = _targetX = _rng.Next(-200, 200);
        Z = _targetZ = _rng.Next(-200, 200);
    }

    public LiteNetManager Net => _net;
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
        _server!.Send(_w, DeliveryMethod.Sequenced);
        if (Editing && _rng.NextDouble() < EditsPerSecond / 20) TryEdit();
    }

    public void RequestVerify()
    {
        Verify = null;
        _w.Reset(); _w.Put((byte)Msg.VerifyRequest);
        _server!.Send(_w, DeliveryMethod.ReliableOrdered);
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
        Sent++;
        if (_rng.NextDouble() < DuplicateChance) { SendEdit(id, change); Duplicates++; } // simulated resend
    }

    private void SendEdit(int id, BlockChange c)
    {
        _w.Reset(); _w.Put((byte)Msg.Edit); _w.Put(id); _w.Put(c.X); _w.Put((short)c.Y); _w.Put(c.Z); _w.Put(c.Block);
        _server!.Send(_w, DeliveryMethod.ReliableOrdered);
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

    private void OnReceive(NetPacketReader r)
    {
        switch ((Msg)r.GetByte())
        {
            case Msg.Welcome: Id = r.GetInt(); break;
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
                    DeltasReceived++;
                }
                break;
            case Msg.Ack:
                var id = r.GetInt();
                var result = (EditResult)r.GetByte();
                if (result == EditResult.Duplicate) { AckDuplicate++; break; }
                if (result == EditResult.Applied) Applied++; else Rejected++;
                if (_pendingSince.Remove(id, out var t)) AckMs.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds);
                break;
            case Msg.Players:
                r.GetLong();
                VisiblePlayers = r.GetByte();
                break;
            case Msg.VerifyReply:
                int count = r.GetInt(), mismatches = 0;
                for (var i = 0; i < count; i++)
                {
                    var p = r.GetChunkPos();
                    var hash = r.GetULong();
                    if (!Chunks.TryGetValue(p, out var local) || ChunkCodec.Hash(local) != hash) mismatches++;
                }
                Verify = (count, mismatches);
                break;
        }
    }

    public void Dispose() => _net.Stop();
}
