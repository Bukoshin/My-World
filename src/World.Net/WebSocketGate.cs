using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using LiteNetLib;
using LiteNetLib.Utils;

namespace World.Net;

/// <summary>Settings of the WebSocket entrance. The defaults only accept this machine.</summary>
public sealed record WebSocketOptions
{
    /// <summary>Address to listen on. Loopback by default; a LAN address has to be given on purpose.</summary>
    public IPAddress Address { get; init; } = IPAddress.Loopback;
    /// <summary>0 picks a free port.</summary>
    public int Port { get; init; }
    /// <summary>
    /// Browser origins allowed besides pages served from this machine (localhost, 127.0.0.1, [::1]).
    /// Clients without an Origin header (native, tests) are allowed: the browser always sends one,
    /// so this keeps foreign web pages from talking to a local server through the player's browser.
    /// </summary>
    public IReadOnlyList<string> AllowedOrigins { get; init; } = [];
    public int MaxConnections { get; init; } = 16;
    public TimeSpan HandshakeTimeout { get; init; } = TimeSpan.FromSeconds(5);
    /// <summary>Queued bytes above which unreliable messages (entities) are dropped for a client.</summary>
    public int SoftQueueBytes { get; init; } = 256 * 1024;
    /// <summary>Queued bytes above which a client is disconnected: it does not keep up or is gone.</summary>
    public int HardQueueBytes { get; init; } = 8 * 1024 * 1024;
    /// <summary>Kernel send buffer per socket; null keeps the system default (tests make it small).</summary>
    public int? SocketSendBuffer { get; init; }
}

/// <summary>
/// Additional WebSocket entrance for the dedicated server (R1, D-015 spike). Sockets are served on
/// thread-pool tasks; everything they produce goes through one queue that the server drains in its
/// own tick, so the game stays single threaded and there is no second simulation.
/// One binary WebSocket message carries exactly one protocol message, byte for byte as over UDP.
/// The first message after the upgrade is the login, with the same bytes as the UDP handshake.
/// </summary>
internal sealed class WebSocketGate : IDisposable
{
    private const string Guid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
    private readonly WebSocketOptions _options;
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentQueue<GateEvent> _events = new();
    private readonly ConcurrentDictionary<WebSocketLink, byte> _links = new();
    private int _connections;
    private long _bytesSent, _rejectedHandshakes;

    public WebSocketGate(WebSocketOptions options)
    {
        _options = options;
        _listener = new TcpListener(options.Address, options.Port);
        _listener.Start();
        _ = AcceptLoop();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
    public long BytesSent => Interlocked.Read(ref _bytesSent);
    public long RejectedHandshakes => Interlocked.Read(ref _rejectedHandshakes);

    /// <summary>Hands queued events to the server, on the server's thread, in arrival order.</summary>
    public void Poll(Action<WebSocketLink, NetDataReader> onLogin, Action<WebSocketLink, NetDataReader> onMessage, Action<WebSocketLink> onClosed)
    {
        var reader = new NetDataReader();
        while (_events.TryDequeue(out var e))
        {
            switch (e.Kind)
            {
                case GateEventKind.Login: reader.SetSource(e.Data!); onLogin(e.Link, reader); break;
                case GateEventKind.Message: reader.SetSource(e.Data!); onMessage(e.Link, reader); break;
                case GateEventKind.Closed: onClosed(e.Link); break;
            }
        }
    }

    private async Task AcceptLoop()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient tcp;
            try { tcp = await _listener.AcceptTcpClientAsync(_stop.Token); }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException) { return; }
            _ = Serve(tcp);
        }
    }

    private async Task Serve(TcpClient tcp)
    {
        WebSocketLink? link = null;
        Task? sending = null;
        try
        {
            tcp.NoDelay = true; // small messages (acks, positions) must not wait for Nagle
            if (_options.SocketSendBuffer is int size) tcp.SendBufferSize = size;
            if (Interlocked.Increment(ref _connections) > _options.MaxConnections)
            {
                await Refuse(tcp.GetStream(), "503 Service Unavailable");
                return;
            }
            var stream = tcp.GetStream();
            using var handshake = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            handshake.CancelAfter(_options.HandshakeTimeout);
            var (status, key) = await ReadUpgrade(stream, handshake.Token);
            if (status != null) { await Refuse(stream, status); return; }

            var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + Guid)));
            var response = $"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(response), handshake.Token);

            var socket = WebSocket.CreateFromStream(stream, new WebSocketCreationOptions { IsServer = true, KeepAliveInterval = TimeSpan.FromSeconds(15) });
            link = new WebSocketLink(this, socket, _stop.Token);
            _links[link] = 0;
            sending = link.SendLoop(); // the only writer from here on, including the close frame
            var buffer = new byte[Protocol.MaxClientMessageBytes];
            var login = await Receive(link, socket, buffer, handshake.Token);
            if (login == null) link.Close(WebSocketCloseStatus.PolicyViolation, "login expected");
            else _events.Enqueue(new GateEvent(GateEventKind.Login, link, login));

            // Read until the client's close frame. Once the server is closing (refused login, broken
            // or too many bad messages), the rest is read and dropped: closing a TCP socket with
            // unread data resets the connection, and the client could lose the close reason.
            while (await Receive(link, socket, buffer, link.Lifetime) is { } message)
                if (!link.Closing) _events.Enqueue(new GateEvent(GateEventKind.Message, link, message));
            link.Close(WebSocketCloseStatus.NormalClosure, "bye"); // answers the client's close (no-op if the server closed first)
        }
        catch (Exception e) when (e is IOException or WebSocketException or OperationCanceledException or ObjectDisposedException or SocketException)
        {
            // dropped connection, timeout or shutdown: handled below like a close
        }
        finally
        {
            if (link != null)
            {
                link.Close(WebSocketCloseStatus.NormalClosure, "bye");
                if (sending != null) await Task.WhenAny(sending, Task.Delay(TimeSpan.FromSeconds(2)));
                link.Abort();
                _links.TryRemove(link, out _);
                _events.Enqueue(new GateEvent(GateEventKind.Closed, link, null));
            }
            Interlocked.Decrement(ref _connections);
            tcp.Dispose();
        }
    }

    /// <summary>
    /// The next complete binary message, or null when the client closed. Text or a message over
    /// <see cref="Protocol.MaxClientMessageBytes"/> closes the link with the reason; such a message
    /// is read to its end and returned empty, so the caller keeps reading towards the close frame.
    /// </summary>
    private static async Task<byte[]?> Receive(WebSocketLink link, WebSocket socket, byte[] buffer, CancellationToken token)
    {
        var length = 0;
        var broken = false;
        while (true)
        {
            if (length == buffer.Length)
            {
                link.Close(WebSocketCloseStatus.MessageTooBig, "message too big");
                (broken, length) = (true, 0);
            }
            var r = await socket.ReceiveAsync(buffer.AsMemory(length), token);
            if (r.MessageType == WebSocketMessageType.Close) return null;
            if (r.MessageType != WebSocketMessageType.Binary)
            {
                link.Close(WebSocketCloseStatus.InvalidMessageType, "binary only");
                broken = true;
            }
            length += r.Count;
            if (r.EndOfMessage) return broken ? [] : buffer[..length];
        }
    }

    /// <summary>Reads the HTTP upgrade request. Returns an HTTP status line on refusal, otherwise the client key.</summary>
    private async Task<(string? Status, string Key)> ReadUpgrade(NetworkStream stream, CancellationToken token)
    {
        var bytes = new byte[Protocol.MaxUpgradeHeaderBytes];
        var length = 0;
        while (true)
        {
            if (length == bytes.Length) return ("431 Request Header Fields Too Large", "");
            var n = await stream.ReadAsync(bytes.AsMemory(length, 1), token); // byte by byte: nothing after the header is consumed
            if (n == 0) return ("400 Bad Request", "");
            length += n;
            if (length >= 4 && bytes[length - 4] == '\r' && bytes[length - 3] == '\n' && bytes[length - 2] == '\r' && bytes[length - 1] == '\n') break;
        }
        var lines = Encoding.ASCII.GetString(bytes, 0, length).Split("\r\n");
        var request = lines[0].Split(' ');
        if (request.Length != 3 || request[0] != "GET" || request[2] != "HTTP/1.1") return ("400 Bad Request", "");
        if (request[1] != Protocol.WebSocketPath) return ("404 Not Found", "");
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Skip(1).Where(l => l.Length > 0))
        {
            var colon = line.IndexOf(':');
            if (colon <= 0) return ("400 Bad Request", "");
            headers[line[..colon].Trim()] = line[(colon + 1)..].Trim();
        }
        if (!headers.TryGetValue("Upgrade", out var upgrade) || !upgrade.Equals("websocket", StringComparison.OrdinalIgnoreCase) ||
            !headers.TryGetValue("Connection", out var connection) || !connection.Split(',').Any(t => t.Trim().Equals("Upgrade", StringComparison.OrdinalIgnoreCase)))
            return ("426 Upgrade Required", "");
        if (headers.GetValueOrDefault("Sec-WebSocket-Version") != "13") return ("426 Upgrade Required", "");
        if (!headers.TryGetValue("Sec-WebSocket-Key", out var key) || !IsKey(key)) return ("400 Bad Request", "");
        if (headers.TryGetValue("Origin", out var origin) && !OriginAllowed(origin)) return ("403 Forbidden", "");
        return (null, key);
    }

    private static bool IsKey(string key)
    {
        Span<byte> raw = stackalloc byte[24];
        return Convert.TryFromBase64String(key, raw, out var n) && n == 16;
    }

    internal bool OriginAllowed(string origin)
    {
        if (_options.AllowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase)) return true;
        return Uri.TryCreate(origin, UriKind.Absolute, out var uri) && (uri.Scheme == "http" || uri.Scheme == "https") &&
               (uri.Host == "localhost" || uri.Host == "127.0.0.1" || uri.Host == "[::1]");
    }

    private async Task Refuse(NetworkStream stream, string status)
    {
        Interlocked.Increment(ref _rejectedHandshakes);
        try
        {
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nConnection: close\r\nContent-Length: 0\r\n\r\n"));
            // Lingering close: closing with unread request bytes would reset the connection and the
            // client could lose the answer. Say we are done, then read and drop what is left (bounded).
            stream.Socket.Shutdown(SocketShutdown.Send);
            using var linger = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            var scratch = new byte[4096];
            for (var total = 0; total < 64 * 1024;)
            {
                var n = await stream.ReadAsync(scratch, linger.Token);
                if (n == 0) break;
                total += n;
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or SocketException or OperationCanceledException) { }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        foreach (var link in _links.Keys) link.Abort();
    }

    private enum GateEventKind { Login, Message, Closed }
    private sealed record GateEvent(GateEventKind Kind, WebSocketLink Link, byte[]? Data);

    /// <summary>
    /// The server's view of one WebSocket client. <see cref="Send"/> is called from the server tick
    /// and only queues; one loop per client writes in order. The queue is bounded in bytes.
    /// </summary>
    internal sealed class WebSocketLink : IClientLink
    {
        /// <summary>How long a client gets to answer the server's close frame.</summary>
        private static readonly TimeSpan CloseGrace = TimeSpan.FromSeconds(2);
        private readonly WebSocketGate _gate;
        private readonly WebSocket _socket;
        private readonly CancellationTokenSource _life;
        private readonly Channel<byte[]> _out = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });
        private long _queued, _dropped;
        private int _closing;
        private WebSocketCloseStatus _closeStatus = WebSocketCloseStatus.NormalClosure;
        private string _closeText = "bye";

        public WebSocketLink(WebSocketGate gate, WebSocket socket, CancellationToken stop)
        {
            (_gate, _socket) = (gate, socket);
            _life = CancellationTokenSource.CreateLinkedTokenSource(stop);
        }

        public string Transport => "websocket";
        public long QueuedBytes => Interlocked.Read(ref _queued);
        public long Dropped => Interlocked.Read(ref _dropped);
        public bool Closing => Volatile.Read(ref _closing) != 0;
        internal CancellationToken Lifetime => _life.Token;

        public void Send(NetDataWriter w, byte channel, DeliveryMethod delivery)
        {
            if (Volatile.Read(ref _closing) != 0) return;
            var unreliable = delivery is DeliveryMethod.Sequenced or DeliveryMethod.Unreliable;
            var queued = Interlocked.Read(ref _queued);
            if (unreliable && queued > _gate._options.SoftQueueBytes) { Interlocked.Increment(ref _dropped); return; } // fresher entities follow next tick
            if (queued + w.Length > _gate._options.HardQueueBytes) { Close(WebSocketCloseStatus.PolicyViolation, "too slow"); return; }
            Interlocked.Add(ref _queued, w.Length);
            _out.Writer.TryWrite(w.CopyData());
        }

        /// <summary>Server-side close (too many bad packets): queued messages go out first, then the close frame.</summary>
        public void Disconnect() => Close(WebSocketCloseStatus.PolicyViolation, "disconnected");

        /// <summary>Ends the connection after the queued messages; the first reason wins. The client gets <see cref="CloseGrace"/> to answer.</summary>
        public void Close(WebSocketCloseStatus status, string text)
        {
            if (Interlocked.Exchange(ref _closing, 1) != 0) return;
            (_closeStatus, _closeText) = (status, text);
            _out.Writer.TryComplete();
            try { _life.CancelAfter(CloseGrace); } catch (ObjectDisposedException) { }
        }

        internal async Task SendLoop()
        {
            try
            {
                await foreach (var data in _out.Reader.ReadAllAsync(_life.Token))
                {
                    await _socket.SendAsync(data, WebSocketMessageType.Binary, true, _life.Token);
                    Interlocked.Add(ref _queued, -data.Length);
                    Interlocked.Add(ref _gate._bytesSent, data.Length);
                }
                if (_socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                    await _socket.CloseOutputAsync(_closeStatus, _closeText, _life.Token);
            }
            catch (Exception e) when (e is IOException or WebSocketException or OperationCanceledException or ObjectDisposedException) { Abort(); }
        }

        internal void Abort()
        {
            Interlocked.Exchange(ref _closing, 1);
            _out.Writer.TryComplete();
            _socket.Abort();
        }
    }
}
