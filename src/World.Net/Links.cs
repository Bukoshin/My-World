using LiteNetLib;
using LiteNetLib.Utils;

namespace World.Net;

/// <summary>
/// One connected client as the server sees it, independent of the transport (D-015 spike, R1).
/// The protocol bytes are the same on every transport; channel and delivery are hints that only
/// UDP needs: over WebSocket everything is reliable and in order, and unreliable messages may be
/// dropped when the client does not keep up.
/// </summary>
internal interface IClientLink
{
    string Transport { get; }
    void Send(NetDataWriter w, byte channel, DeliveryMethod delivery);
    void Disconnect();
}

internal sealed class UdpClientLink(NetPeer peer) : IClientLink
{
    public NetPeer Peer { get; } = peer;
    public string Transport => "udp";
    public void Send(NetDataWriter w, byte channel, DeliveryMethod delivery) => Peer.Send(w, channel, delivery);
    public void Disconnect() => Peer.Disconnect();
}

/// <summary>The server as the client session sees it. Events are raised only from <see cref="Poll"/>.</summary>
internal interface IServerLink : IDisposable
{
    event Action? Connected;
    event Action<string>? Disconnected;
    event Action<NetDataReader>? Received;
    long BytesReceived { get; }
    /// <summary>Opens a new connection; <paramref name="hello"/> is the login (key, player id, name).</summary>
    void Connect(byte[] hello);
    void Disconnect();
    void Send(NetDataWriter w, byte channel, DeliveryMethod delivery);
    void Send(byte[] raw, byte channel, DeliveryMethod delivery);
    void Poll();
}

internal sealed class UdpServerLink : IServerLink
{
    private readonly NetManager _net;
    private readonly string _host;
    private readonly int _port;
    private NetPeer? _server;

    public UdpServerLink(string host, int port)
    {
        (_host, _port) = (host, port);
        var listener = new EventBasedNetListener();
        listener.PeerConnectedEvent += p => { _server = p; Connected?.Invoke(); };
        listener.PeerDisconnectedEvent += (peer, info) =>
        {
            if (peer != _server) return; // an old connection timing out after a reconnect
            _server = null;
            Disconnected?.Invoke(info.Reason.ToString());
        };
        listener.NetworkReceiveEvent += (_, r, _, _) => Received?.Invoke(r);
        _net = new NetManager(listener) { AutoRecycle = true, EnableStatistics = true, DisconnectTimeout = 10_000, ChannelsCount = Channels.Count };
        _net.Start();
    }

    public event Action? Connected;
    public event Action<string>? Disconnected;
    public event Action<NetDataReader>? Received;
    public long BytesReceived => _net.Statistics.BytesReceived;

    public void Connect(byte[] hello) => _net.Connect(_host, _port, NetDataWriter.FromBytes(hello, false));

    public void Disconnect()
    {
        _server?.Disconnect();
        _server = null;
    }

    public void Send(NetDataWriter w, byte channel, DeliveryMethod delivery) => _server?.Send(w, channel, delivery);
    public void Send(byte[] raw, byte channel, DeliveryMethod delivery) => _server?.Send(raw, channel, delivery);
    public void Poll() => _net.PollEvents();
    public void Dispose() => _net.Stop();
}
