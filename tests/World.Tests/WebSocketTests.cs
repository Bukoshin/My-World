using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using LiteNetLib.Utils;
using World.Core.Sim;
using World.Core.Voxel;
using World.Net;
using Xunit;

namespace World.Tests;

/// <summary>
/// R1: the WebSocket entrance next to UDP. Same server, same rules, same bytes. The vectors in
/// <c>docs/estella/r1-vectors.json</c> are shared with the TypeScript client (R2).
/// </summary>
public class WebSocketTests
{
    private static readonly WebSocketOptions Local = new();

    private static BlockPos Below(NetFixture f, int player, int dx)
    {
        var w = f.Server.World;
        var p = w.Player(player)!;
        return new BlockPos(p.X + dx, w.StandHeight(new Point(p.X, p.Z)) - 2, p.Z);
    }

    [Fact]
    public void UdpAndWebSocketPlayers_ShareOneWorld()
    {
        using var f = new NetFixture(webSocket: Local);
        var a = f.Join(1, "Alex");
        var b = f.Join(2, "Bea", webSocket: true);
        f.Run(until: () => a.Chunks.Count == 98 && b.Chunks.Count == 98);

        var ta = Below(f, 1, 2);
        var tb = Below(f, 1, -2);
        var ida = a.Edit(CommandKind.Mine, ta);
        var idb = b.Edit(CommandKind.Mine, tb);
        f.Run(until: () => a.Acks.ContainsKey(ida) && b.Acks.ContainsKey(idb));
        Assert.True(a.Acks[ida].Flags.HasFlag(AckFlags.Applied), $"{a.Acks[ida]}");
        Assert.True(b.Acks[idb].Flags.HasFlag(AckFlags.Applied), $"{b.Acks[idb]}");
        f.Run(until: () => a.GetBlock(tb.X, tb.Y, tb.Z) == Block.Air && b.GetBlock(ta.X, ta.Y, ta.Z) == Block.Air);
        Assert.Equal(1, b.Inventory.Values.Sum());
        f.Run(until: () => a.Players.ContainsKey(2) && b.Players.ContainsKey(1) && b.Npcs.Count > 0);
        f.Run(ticks: 10);
        f.AssertConsistent(a);
        f.AssertConsistent(b);
    }

    [Fact]
    public void AcksAndDeltas_OverWebSocket_OnlyAfterCommit()
    {
        using var f = new NetFixture(webSocket: Local);
        var a = f.Join(1, "Alex", webSocket: true);
        var b = f.Join(2, "Bea");
        f.Run(until: () => b.Chunks.Count == 98);
        var target = Below(f, 1, 2);
        f.Server.CommitFault = () => throw new IOException("disk full");
        var id = a.Edit(CommandKind.Mine, target);
        f.Run(ticks: 30);
        Assert.False(a.Acks.ContainsKey(id));
        Assert.NotEqual(Block.Air, b.GetBlock(target.X, target.Y, target.Z));
        f.Server.CommitFault = null;
        f.Run(until: () => a.Acks.ContainsKey(id) && b.GetBlock(target.X, target.Y, target.Z) == Block.Air);
    }

    [Fact]
    public void Reconnect_ResendsUnacked_WithoutDoubleEffect_AndSecondLoginIsRefused()
    {
        using var f = new NetFixture(webSocket: Local);
        var a = f.Join(1, "Alex", webSocket: true);
        var targets = Enumerable.Range(2, 3).Select(dx => Below(f, 1, dx)).ToList();
        foreach (var t in targets) a.Edit(CommandKind.Mine, t);
        a.Poll();
        a.Disconnect(); // acks may or may not have arrived
        f.Run(ticks: 5);
        a.Connect();
        f.Run(until: () => a.Connected && a.UnackedCount == 0);
        Assert.Equal(3, f.Server.World.Inventories.Of(1).Values.Sum());
        Assert.Equal(3, a.Inventory.Values.Sum());

        var overUdp = new ClientSession("127.0.0.1", f.Server.Port, 1, "Alex");
        var overWs = new ClientSession(f.WebSocketUri, 1, "Alex");
        f.Clients.Add(overUdp);
        f.Clients.Add(overWs);
        f.Run(until: () => overWs.LastDisconnect != null);
        f.Run(ticks: 20);
        Assert.False(overUdp.Connected);
        Assert.False(overWs.Connected);
        Assert.Contains("login refused", overWs.LastDisconnect);
        Assert.True(a.Connected);
    }

    [Fact]
    public void ServerCrash_WebSocketClientReconnects_AckedEditsSurvive()
    {
        using var f = new NetFixture(webSocket: Local);
        var a = f.Join(1, "Alex", webSocket: true);
        var t1 = Below(f, 1, 2);
        var id = a.Edit(CommandKind.Mine, t1);
        f.Run(until: () => a.Acks.ContainsKey(id));
        f.CrashAndRestart();
        Assert.Equal(Block.Air, f.Server.World.World.GetBlock(t1));
        f.Run(until: () => !a.Connected); // the socket is gone with the old server
        a.Reconnect();
        f.Run(until: () => a.Connected && a.Chunks.Count == 98, maxTicks: 1000);
        var id2 = a.Edit(CommandKind.Mine, t1 with { X = t1.X + 1 });
        f.Run(until: () => a.Acks.ContainsKey(id2));
        Assert.True(id2 > id);
        Assert.Equal(2, f.Server.World.Inventories.Of(1).Values.Sum());
        f.Run(ticks: 10);
        f.AssertConsistent(a);
    }

    [Theory]
    [InlineData("GET /other HTTP/1.1", null, "404")]
    [InlineData("GET / HTTP/1.1", "http://evil.example", "403")]
    [InlineData("POST / HTTP/1.1", null, "400")]
    [InlineData("GET / HTTP/1.1", "http://localhost:5173", "101")]
    [InlineData("GET / HTTP/1.1", "http://127.0.0.1:8080", "101")]
    public void Upgrade_IsCheckedBeforeAnythingElse(string requestLine, string? origin, string expected)
    {
        using var f = new NetFixture(webSocket: Local);
        var headers = $"{requestLine}\r\nHost: 127.0.0.1\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n" +
                      "Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\nSec-WebSocket-Version: 13\r\n" +
                      (origin == null ? "" : $"Origin: {origin}\r\n") + "\r\n";
        Assert.StartsWith($"HTTP/1.1 {expected}", RawHttp(f, headers));
    }

    [Fact]
    public void Upgrade_RefusesMissingKeyAndOversizedHeaders()
    {
        using var f = new NetFixture(webSocket: Local);
        Assert.StartsWith("HTTP/1.1 400", RawHttp(f, "GET / HTTP/1.1\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Version: 13\r\n\r\n"));
        Assert.StartsWith("HTTP/1.1 431", RawHttp(f, "GET / HTTP/1.1\r\nX-Pad: " + new string('a', Protocol.MaxUpgradeHeaderBytes) + "\r\n\r\n"));
        // The accept value of RFC 6455's own example.
        Assert.Contains("Sec-WebSocket-Accept: s3pPLMBiTxaQ9kYGzzhZRbK+xOo=", RawHttp(f,
            "GET / HTTP/1.1\r\nUpgrade: websocket\r\nConnection: keep-alive, Upgrade\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\nSec-WebSocket-Version: 13\r\n\r\n"));
    }

    [Fact]
    public void BadLogins_AreRefused_AndNothingIsStored()
    {
        using var f = new NetFixture(webSocket: Local);
        var wrongKey = Login("unwritten-realms-slice-0", 5, "Eve");
        var npcId = Login(Protocol.Key, GameWorld.FirstNpcId, "Eve");
        var trailing = Login(Protocol.Key, 5, "Eve").Concat(new byte[] { 1 }).ToArray();
        foreach (var login in new[] { wrongKey, npcId, trailing, [1, 2, 3] })
        {
            using var ws = RawConnect(f);
            Send(ws, login);
            var (status, text) = WaitForClose(f, ws);
            Assert.Equal(WebSocketCloseStatus.PolicyViolation, status);
            Assert.Equal("login refused", text);
        }
        Assert.Null(f.Server.World.Player(5));
        Assert.Equal(4, f.Server.RejectedLogins);
    }

    [Fact]
    public void BrokenMessages_CloseOnlyThatClient()
    {
        using var f = new NetFixture(webSocket: Local);
        var udp = f.Join(2, "Bea");

        using (var text = LoggedIn(f, 10))
        {
            text.SendAsync(Encoding.UTF8.GetBytes("hallo"), WebSocketMessageType.Text, true, CancellationToken.None).Wait();
            Assert.Equal(WebSocketCloseStatus.InvalidMessageType, WaitForClose(f, text).Status);
        }
        using (var big = LoggedIn(f, 11))
        {
            Send(big, new byte[Protocol.MaxClientMessageBytes + 1]);
            Assert.Equal(WebSocketCloseStatus.MessageTooBig, WaitForClose(f, big).Status);
        }
        var garbage = f.Join(12, "Mallory", webSocket: true);
        for (var i = 0; i < GameServer.MaxBadPackets; i++) garbage.SendRaw([(byte)Msg.Edit, 1, 2]);
        f.Run(until: () => !garbage.Connected);
        Assert.Contains("disconnected", garbage.LastDisconnect);

        Assert.True(udp.Connected);
        var t = Below(f, 2, 2);
        var id = udp.Edit(CommandKind.Mine, t);
        f.Run(until: () => udp.Acks.ContainsKey(id));
        Assert.Equal(1, f.Server.ClientCount);
    }

    [Fact]
    public void LoginTimeout_ClosesSilentConnections()
    {
        using var f = new NetFixture(webSocket: Local with { HandshakeTimeout = TimeSpan.FromMilliseconds(300) });
        using var ws = RawConnect(f);
        var (status, _) = WaitForClose(f, ws);
        Assert.NotEqual(WebSocketCloseStatus.NormalClosure, status);
        Assert.Equal(0, f.Server.ClientCount);
    }

    [Fact]
    public void ClientThatDoesNotRead_IsDisconnected_ServerKeepsTicking()
    {
        using var f = new NetFixture(webSocket: Local with { HardQueueBytes = 8 * 1024, SoftQueueBytes = 2 * 1024, SocketSendBuffer = 4096 });
        var udp = f.Join(2, "Bea");
        using var tcp = new TcpClient { ReceiveBufferSize = 1024 };
        tcp.Connect("127.0.0.1", f.Server.WebSocketPort!.Value);
        var stream = tcp.GetStream();
        stream.Write(Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\nSec-WebSocket-Version: 13\r\n\r\n"));
        ReadHeader(stream);
        var login = Login(Protocol.Key, 13, "Slow");
        // One masked client frame by hand (RFC 6455 5.2), then never read again.
        var frame = new List<byte> { 0x82, (byte)(0x80 | login.Length), 0, 0, 0, 0 };
        frame.AddRange(login);
        stream.Write(frame.ToArray());
        f.Run(until: () => f.Server.ClientCount == 2);
        f.Run(until: () => f.Server.ClientCount == 1, maxTicks: 2000); // the view (98 chunks) does not fit into 8 KiB plus the small kernel buffers
        Assert.True(udp.Connected);
        var t = Below(f, 2, 2);
        var id = udp.Edit(CommandKind.Mine, t);
        f.Run(until: () => udp.Acks.ContainsKey(id));
    }

    /// <summary>
    /// Shared vectors: the client messages byte for byte, then a real session decoded strictly by the
    /// documented layout (every message must be consumed exactly).
    /// </summary>
    [Fact]
    public void Vectors_MatchTheContract_AndTheServerSpeaksTheDocumentedLayout()
    {
        var vectors = JsonDocument.Parse(File.ReadAllText(VectorsPath())).RootElement.GetProperty("clientToServer");
        string Hex(string name) => vectors.GetProperty(name).GetProperty("hex").GetString()!;
        var w = new NetDataWriter();
        w.Put(Protocol.Key, 64); w.Put(7); w.Put("Vec", Protocol.MaxNameLength);
        Assert.Equal(Hex("login"), Convert.ToHexString(w.CopyData()));
        w.Reset(); w.Put((byte)Msg.Position); w.Put(450.5f); w.Put(560.25f);
        Assert.Equal(Hex("position"), Convert.ToHexString(w.CopyData()));
        w.Reset(); w.Put((byte)Msg.Edit); w.Put(1); w.Put((byte)CommandKind.Mine); w.Put(452); w.Put((short)20); w.Put(560); w.Put((ushort)0);
        Assert.Equal(Hex("edit"), Convert.ToHexString(w.CopyData()));
        w.Reset(); w.Put((byte)Msg.Ask); w.Put(1003); w.Put("Was ist passiert?", Protocol.MaxTextLength);
        Assert.Equal(Hex("ask"), Convert.ToHexString(w.CopyData()));

        using var f = new NetFixture(webSocket: Local);
        using var ws = RawConnect(f);
        Send(ws, Convert.FromHexString(Hex("login")));
        var seen = new HashSet<Msg>();
        var received = new List<byte[]>();
        var pump = Task.Run(async () =>
        {
            var buffer = new byte[1 << 20];
            while (ws.State == WebSocketState.Open)
            try
            {
                var n = 0;
                WebSocketReceiveResult r;
                do { r = await ws.ReceiveAsync(new ArraySegment<byte>(buffer, n, buffer.Length - n), CancellationToken.None); n += r.Count; }
                while (!r.EndOfMessage && r.MessageType != WebSocketMessageType.Close);
                if (r.MessageType == WebSocketMessageType.Close) return;
                lock (received) received.Add(buffer[..n]);
            }
            catch (Exception e) when (e is WebSocketException or OperationCanceledException) { return; } // aborted at the end of the test
        });
        int Count() { lock (received) return received.Count; }
        f.Run(until: () => Count() > 100);
        var p = f.Server.World.Player(7)!;
        var target = new BlockPos(p.X + 2, f.Server.World.StandHeight(new Point(p.X, p.Z)) - 2, p.Z);
        w.Reset(); w.Put((byte)Msg.Edit); w.Put(1); w.Put((byte)CommandKind.Mine); w.Put(target.X); w.Put((short)target.Y); w.Put(target.Z); w.Put((ushort)0);
        Send(ws, w.CopyData());
        var npc = f.Server.World.Sim.Npcs.MinBy(n => n.Pos.Chebyshev(new Point(p.X, p.Z)))!;
        w.Reset(); w.Put((byte)Msg.Ask); w.Put(npc.Id); w.Put("Was ist passiert?", Protocol.MaxTextLength);
        if (npc.Pos.Chebyshev(new Point(p.X, p.Z)) <= 8) Send(ws, w.CopyData());
        var decoded = 0;
        f.Run(until: () =>
        {
            lock (received)
            {
                foreach (var m in received.Skip(decoded)) seen.Add(Decode(m)); // throws on any layout mismatch
                decoded = received.Count;
            }
            return seen.Contains(Msg.Ack) && seen.Contains(Msg.BlockDelta);
        });
        Assert.Superset(new HashSet<Msg> { Msg.Welcome, Msg.Inventory, Msg.ChunkData, Msg.Entities, Msg.Names, Msg.Ack, Msg.BlockDelta }, seen);
        ws.Abort();
        pump.Wait(1000);
    }

    /// <summary>Strict decoder written from the contract, not from the server code.</summary>
    private static Msg Decode(byte[] m)
    {
        var r = new BinaryReader(new MemoryStream(m)); // little endian, like the contract
        string Str() { var n = r.ReadUInt16(); return n == 0 ? "" : Encoding.UTF8.GetString(r.ReadBytes(n - 1)); }
        var type = (Msg)r.ReadByte();
        switch (type)
        {
            case Msg.Welcome: r.ReadInt32(); r.ReadInt32(); r.ReadSingle(); r.ReadSingle(); r.ReadInt64(); break;
            case Msg.ChunkData:
                r.ReadInt16(); r.ReadInt16(); r.ReadInt16();
                Assert.Equal(Chunk.Volume, Protocol.Decode(r.ReadBytes(r.ReadUInt16())).Length);
                break;
            case Msg.ChunkUnload: r.ReadInt16(); r.ReadInt16(); r.ReadInt16(); break;
            case Msg.BlockDelta:
                r.ReadInt64();
                for (int i = 0, n = r.ReadUInt16(); i < n; i++) { r.ReadInt32(); r.ReadInt16(); r.ReadInt32(); r.ReadUInt16(); }
                break;
            case Msg.Ack:
                r.ReadInt32();
                Assert.True(((AckFlags)r.ReadByte()).HasFlag(AckFlags.Applied));
                Assert.Equal(EditError.None, (EditError)r.ReadByte());
                break;
            case Msg.Entities:
                r.ReadInt64();
                for (int i = 0, n = r.ReadByte(); i < n; i++) { r.ReadInt32(); r.ReadSingle(); r.ReadSingle(); }
                for (int i = 0, n = r.ReadUInt16(); i < n; i++) { r.ReadInt32(); r.ReadInt16(); r.ReadInt16(); }
                break;
            case Msg.Names:
                for (int i = 0, n = r.ReadUInt16(); i < n; i++) { r.ReadInt32(); r.ReadByte(); Assert.NotEmpty(Str()); }
                break;
            case Msg.Inventory:
                for (int i = 0, n = r.ReadUInt16(); i < n; i++) { r.ReadUInt16(); r.ReadInt32(); }
                break;
            case Msg.Answer: r.ReadInt32(); Assert.NotEmpty(Str()); break;
            default: Assert.Fail($"unknown message {type}"); break;
        }
        Assert.Equal(m.Length, r.BaseStream.Position);
        return type;
    }

    // ---- Raw helpers: what a browser or the TypeScript client does, without ClientSession. ----

    internal static string VectorsPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "World.sln"))) dir = dir.Parent;
        return Path.Combine(dir!.FullName, "docs", "estella", "r1-vectors.json");
    }

    private static byte[] Login(string key, int id, string name)
    {
        var w = new NetDataWriter();
        w.Put(key, 64); w.Put(id); w.Put(name, Protocol.MaxNameLength);
        return w.CopyData();
    }

    private static ClientWebSocket RawConnect(NetFixture f)
    {
        var ws = new ClientWebSocket();
        ws.ConnectAsync(f.WebSocketUri, CancellationToken.None).Wait(5000);
        Assert.Equal(WebSocketState.Open, ws.State);
        return ws;
    }

    private static ClientWebSocket LoggedIn(NetFixture f, int id)
    {
        var ws = RawConnect(f);
        Send(ws, Login(Protocol.Key, id, $"P{id}"));
        f.Run(until: () => f.Server.World.Player(id) != null);
        return ws;
    }

    private static void Send(ClientWebSocket ws, byte[] data) =>
        Assert.True(ws.SendAsync(data, WebSocketMessageType.Binary, true, CancellationToken.None).Wait(5000));

    /// <summary>Reads (and discards) until the server closes; ticks the server meanwhile.</summary>
    private static (WebSocketCloseStatus? Status, string? Text) WaitForClose(NetFixture f, ClientWebSocket ws)
    {
        var done = Task.Run(async () =>
        {
            var buffer = new byte[1 << 20];
            try
            {
                while ((await ws.ReceiveAsync(buffer, CancellationToken.None)).MessageType != WebSocketMessageType.Close) { }
            }
            catch (WebSocketException) { }
        });
        f.Run(until: () => done.IsCompleted, maxTicks: 2000);
        return (ws.CloseStatus, ws.CloseStatusDescription);
    }

    private static string RawHttp(NetFixture f, string request)
    {
        using var tcp = new TcpClient("127.0.0.1", f.Server.WebSocketPort!.Value);
        var stream = tcp.GetStream();
        try { stream.Write(Encoding.ASCII.GetBytes(request)); }
        catch (IOException) { } // the server may stop reading an oversized header and answer early
        return ReadHeader(stream);
    }

    private static string ReadHeader(NetworkStream stream)
    {
        stream.ReadTimeout = 5000;
        var sb = new StringBuilder();
        while (!sb.ToString().EndsWith("\r\n\r\n"))
        {
            var b = stream.ReadByte();
            if (b < 0) break;
            sb.Append((char)b);
        }
        return sb.ToString();
    }
}
