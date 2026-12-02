using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Threading.Channels;
using LiteNetLib;
using LiteNetLib.Utils;

namespace World.Net;

/// <summary>
/// Client side of the WebSocket entrance (R1): the reference for the TypeScript client (R2).
/// Socket work runs on thread-pool tasks; <see cref="Poll"/> raises the events on the caller's
/// thread, like LiteNetLib does. Each <see cref="Connect"/> starts a new connection; events of an
/// older one are ignored, just as with UDP after a reconnect.
/// </summary>
internal sealed class WebSocketServerLink(Uri uri) : IServerLink
{
    /// <summary>Largest message accepted from the server; a compressed chunk is far below this.</summary>
    public const int MaxMessageBytes = 1024 * 1024;
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);

    private readonly ConcurrentQueue<(int Generation, Action Raise)> _events = new();
    private readonly NetDataReader _reader = new();
    private Connection? _current;
    private int _generation;
    private long _bytesReceived;

    public event Action? Connected;
    public event Action<string>? Disconnected;
    public event Action<NetDataReader>? Received;
    public long BytesReceived => Interlocked.Read(ref _bytesReceived);

    public void Connect(byte[] hello)
    {
        _current?.Close();
        var generation = ++_generation;
        _current = new Connection();
        _ = Run(_current, generation, hello);
    }

    public void Disconnect()
    {
        _current?.Close();
        _current = null;
        _generation++; // like UDP: a disconnect the client asked for raises no event
    }

    public void Send(NetDataWriter w, byte channel, DeliveryMethod delivery) => _current?.Out.Writer.TryWrite(w.CopyData());
    public void Send(byte[] raw, byte channel, DeliveryMethod delivery) => _current?.Out.Writer.TryWrite(raw.ToArray());

    public void Poll()
    {
        while (_events.TryDequeue(out var e))
            if (e.Generation == _generation) e.Raise();
    }

    private async Task Run(Connection c, int generation, byte[] hello)
    {
        var reason = "closed";
        try
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(c.Stop.Token))
            {
                timeout.CancelAfter(ConnectTimeout);
                await c.Socket.ConnectAsync(uri, timeout.Token);
            }
            await c.Socket.SendAsync(hello, WebSocketMessageType.Binary, true, c.Stop.Token);
            _events.Enqueue((generation, () => Connected?.Invoke()));
            var sending = SendLoop(c);

            var buffer = new byte[64 * 1024];
            var message = new MemoryStream();
            while (true)
            {
                var r = await c.Socket.ReceiveAsync(buffer, c.Stop.Token);
                if (r.MessageType == WebSocketMessageType.Close)
                {
                    reason = $"{c.Socket.CloseStatus}: {c.Socket.CloseStatusDescription}";
                    break;
                }
                message.Write(buffer, 0, r.Count);
                if (message.Length > MaxMessageBytes) { reason = "message too big"; break; }
                if (!r.EndOfMessage) continue;
                var data = message.ToArray();
                message.SetLength(0);
                Interlocked.Add(ref _bytesReceived, data.Length);
                _events.Enqueue((generation, () => { _reader.SetSource(data); Received?.Invoke(_reader); }));
            }
            c.Close();
            await Task.WhenAny(sending, Task.Delay(TimeSpan.FromSeconds(2)));
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException or IOException)
        {
            reason = e is OperationCanceledException ? "timeout" : e.Message;
        }
        finally
        {
            c.Socket.Abort();
            c.Socket.Dispose();
            _events.Enqueue((generation, () => Disconnected?.Invoke(reason)));
        }
    }

    /// <summary>The only writer of the socket: messages in order, then the close frame.</summary>
    private static async Task SendLoop(Connection c)
    {
        try
        {
            await foreach (var data in c.Out.Reader.ReadAllAsync(c.Stop.Token))
                await c.Socket.SendAsync(data, WebSocketMessageType.Binary, true, c.Stop.Token);
            if (c.Socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                await c.Socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", c.Stop.Token);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException or IOException)
        {
            c.Socket.Abort();
        }
    }

    public void Dispose()
    {
        _current?.Close();
        _current?.Stop.Cancel();
        _current = null;
        _generation++;
    }

    private sealed class Connection
    {
        public ClientWebSocket Socket { get; } = new();
        public Channel<byte[]> Out { get; } = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });
        public CancellationTokenSource Stop { get; } = new();

        /// <summary>Sends what is queued, then the close frame; gives the server two seconds to answer.</summary>
        public void Close()
        {
            Out.Writer.TryComplete();
            Stop.CancelAfter(TimeSpan.FromSeconds(2));
        }
    }
}
