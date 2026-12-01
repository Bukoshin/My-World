using System.Threading;
using World.Net;
using World.Core.Sim;
using World.Core.Voxel;
using World.Persistence;

namespace UnwrittenRealms.Client;

/// <summary>
/// Local host (D-014 fallback): the same dedicated server, in a background thread of the client.
/// How much of it the Steam Frame carries next to 90 FPS is measured in S7.
/// </summary>
public sealed class LocalServer
{
    private readonly Thread _thread;
    private volatile bool _stop;

    public LocalServer(string dbPath, int port, int playerId, bool previewFord = false)
    {
        Port = port;
        _thread = new Thread(() =>
        {
            using var store = new SqliteWorldStore(dbPath);
            using var server = new GameServer(store, 42, port, returnToVillagePlayer: playerId);
            if (previewFord && server.World.Sim.FordStation is { } ford)
            {
                if (server.World.Player(playerId) == null) server.World.AddPlayer(playerId, "Vorschau", ValleySetup.StartingPoint(server.World), People.Elf, 3);
                server.World.MovePlayer(playerId, new Point(ford.X - 5, ford.Z + 1));
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var next = 0.0;
            while (!_stop)
            {
                server.Tick();
                next += 1000.0 / GameServer.TickHz;
                var wait = next - clock.Elapsed.TotalMilliseconds;
                if (wait > 0) Thread.Sleep(System.TimeSpan.FromMilliseconds(wait));
            }
            server.Shutdown();
        }) { IsBackground = true, Name = "LocalServer" };
        _thread.Start();
    }

    public int Port { get; }

    public void Stop()
    {
        _stop = true;
        _thread.Join(2000);
    }
}
