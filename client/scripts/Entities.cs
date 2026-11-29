using System.Collections.Generic;
using Godot;
using World.Core.Nav;
using World.Core.Sim;
using World.Net;

namespace UnwrittenRealms.Client;

/// <summary>
/// Other players and NPCs as simple figures with name labels. The server sends NPC positions twice per
/// second (one block per simulation step) and player positions every tick; the client interpolates.
/// </summary>
public partial class Entities : Node3D
{
    private readonly Dictionary<int, (Node3D Node, Label3D Label)> _figures = new();
    private ClientSession _session = null!;

    public void Attach(ClientSession session) => _session = session;

    public override void _Process(double delta)
    {
        if (_session == null) return;
        var seen = new HashSet<int>();
        foreach (var (id, p) in _session.Npcs) { seen.Add(id); Place(id, p.X + 0.5f, p.Z + 0.5f, delta, isPlayer: false); }
        foreach (var (id, p) in _session.Players) { seen.Add(id); Place(id, p.X, p.Z, delta, isPlayer: true, p.FeetY); }
        foreach (var id in new List<int>(_figures.Keys))
        {
            if (seen.Contains(id)) continue;
            _figures[id].Node.QueueFree();
            _figures.Remove(id);
        }
    }

    /// <summary>Nearest NPC within the radius (for talking), or null.</summary>
    public int? NearestNpc(Vector3 at, float radius)
    {
        int? best = null;
        var bestD = radius;
        foreach (var (id, p) in _session.Npcs)
        {
            var d = new Vector2(p.X + 0.5f - at.X, p.Z + 0.5f - at.Z).Length();
            if (d <= bestD) { best = id; bestD = d; }
        }
        return best;
    }

    private void Place(int id, float x, float z, double delta, bool isPlayer, short? height = null)
    {
        if (!_figures.TryGetValue(id, out var f)) f = _figures[id] = Create(id, isPlayer);
        // Players get their people's silhouette as soon as the server has sent it (with the name).
        if (isPlayer && _session.Looks.TryGetValue(id, out var look) && f.Node.GetNodeOrNull($"Figur_{look.People}_{look.Look}") == null)
        {
            foreach (var child in f.Node.GetChildren()) if (child is MeshInstance3D or Node3D && child != f.Label) child.QueueFree();
            f.Node.AddChild(Figures.Build(look.People, look.Look));
        }
        var h = height is { } feetY ? feetY : Walkability.StandHeight(_session, Mathf.FloorToInt(x), Mathf.FloorToInt(z));
        var y = h < 1 ? f.Node.Position.Y : h;
        var target = new Vector3(x, y, z);
        f.Node.Position = f.Node.Position.DistanceTo(target) > 6 ? target : f.Node.Position.Lerp(target, 1f - Mathf.Exp(-6f * (float)delta));
        if (_session.Names.TryGetValue(id, out var n)) f.Label.Text = n.Name;
    }

    private (Node3D, Label3D) Create(int id, bool isPlayer)
    {
        var job = !isPlayer && _session.Names.TryGetValue(id, out var n) ? n.Job : Job.Villager;
        var color = isPlayer ? new Color(0.9f, 0.3f, 0.2f) : job switch
        {
            Job.Farmer => new Color(0.85f, 0.75f, 0.3f),
            Job.Woodcutter => new Color(0.35f, 0.55f, 0.25f),
            Job.Sawyer => new Color(0.6f, 0.45f, 0.3f),
            Job.Builder => new Color(0.3f, 0.45f, 0.75f),
            _ => new Color(0.75f, 0.75f, 0.75f),
        };
        var node = new Node3D();
        node.AddChild(new MeshInstance3D
        {
            Mesh = new CapsuleMesh { Radius = 0.3f, Height = 1.7f },
            Position = new Vector3(0, 0.85f, 0),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = color },
        });
        var label = new Label3D
        {
            Text = isPlayer ? $"Spieler {id}" : $"#{id}", Position = new Vector3(0, 2.2f, 0),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FontSize = 48, PixelSize = 0.01f, NoDepthTest = true,
        };
        node.AddChild(label);
        AddChild(node);
        return (node, label);
    }
}
