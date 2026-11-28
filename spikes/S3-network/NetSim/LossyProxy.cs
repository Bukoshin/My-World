using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace NetSim;

/// <summary>
/// UDP relay between bots and server that drops a share of datagrams and adds latency in both
/// directions. LiteNetLib's built-in simulation only works in debug builds of the library.
/// </summary>
public sealed class LossyProxy : IDisposable
{
    private readonly UdpClient _front;
    private readonly IPEndPoint _server;
    private readonly Dictionary<IPEndPoint, UdpClient> _backs = new();
    private readonly PriorityQueue<(UdpClient Socket, IPEndPoint To, byte[] Data), long> _queue = new();
    private readonly Random _rng = new(42);
    private readonly object _lock = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly double _loss;
    private readonly long _delayTicks;

    public LossyProxy(int listenPort, int serverPort, double lossPercent, int oneWayDelayMs)
    {
        _front = new UdpClient(new IPEndPoint(IPAddress.Loopback, listenPort));
        _server = new IPEndPoint(IPAddress.Loopback, serverPort);
        _loss = lossPercent / 100;
        _delayTicks = oneWayDelayMs * Stopwatch.Frequency / 1000;
        new Thread(FrontLoop) { IsBackground = true, Name = "proxy-front" }.Start();
        new Thread(SendLoop) { IsBackground = true, Name = "proxy-send" }.Start();
    }

    public long Forwarded { get; private set; }
    public long Dropped { get; private set; }

    private void FrontLoop()
    {
        var any = new IPEndPoint(IPAddress.Any, 0);
        while (!_cts.IsCancellationRequested)
        {
            byte[] data;
            try { data = _front.Receive(ref any); } catch (SocketException) { if (_cts.IsCancellationRequested) return; continue; } catch (ObjectDisposedException) { return; }
            var client = new IPEndPoint(any.Address, any.Port);
            UdpClient back;
            lock (_lock)
            {
                if (!_backs.TryGetValue(client, out back!))
                {
                    back = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
                    _backs[client] = back;
                    var b = back;
                    new Thread(() => BackLoop(b, client)) { IsBackground = true }.Start();
                }
            }
            Enqueue(back, _server, data);
        }
    }

    private void BackLoop(UdpClient back, IPEndPoint client)
    {
        var any = new IPEndPoint(IPAddress.Any, 0);
        while (!_cts.IsCancellationRequested)
        {
            byte[] data;
            try { data = back.Receive(ref any); } catch (SocketException) { if (_cts.IsCancellationRequested) return; continue; } catch (ObjectDisposedException) { return; }
            Enqueue(_front, client, data);
        }
    }

    private void Enqueue(UdpClient socket, IPEndPoint to, byte[] data)
    {
        lock (_lock)
        {
            if (_rng.NextDouble() < _loss) { Dropped++; return; }
            Forwarded++;
            _queue.Enqueue((socket, to, data), Stopwatch.GetTimestamp() + _delayTicks);
            Monitor.Pulse(_lock);
        }
    }

    private void SendLoop()
    {
        while (!_cts.IsCancellationRequested)
        {
            (UdpClient Socket, IPEndPoint To, byte[] Data) item;
            lock (_lock)
            {
                if (!_queue.TryPeek(out item, out var due)) { Monitor.Wait(_lock, 10); continue; }
                var wait = (due - Stopwatch.GetTimestamp()) * 1000 / Stopwatch.Frequency;
                if (wait > 0) { Monitor.Wait(_lock, (int)Math.Min(wait, 10)); continue; }
                _queue.Dequeue();
            }
            try { item.Socket.Send(item.Data, item.Data.Length, item.To); } catch (Exception e) when (e is SocketException or ObjectDisposedException) { }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _front.Dispose();
        lock (_lock) foreach (var b in _backs.Values) b.Dispose();
    }
}
