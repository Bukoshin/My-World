using System.Collections.Generic;
using Godot;
using World.Core.Nav;
using World.Core.Sim;
using World.Core.Voxel;
using World.Net;

namespace UnwrittenRealms.Client;

/// <summary>
/// Other players and NPCs as simple figures with name labels. The server sends NPC positions twice per
/// second (one block per simulation step) and player positions every tick; the client interpolates.
/// Animals are placeholder boxes per species, labelled with owner, bond and what is ready to collect.
/// </summary>
public partial class Entities : Node3D
{
    private readonly Dictionary<int, (Node3D Node, Label3D Label)> _figures = new();
    private readonly Dictionary<int, (Node3D Node, Label3D Label)> _animals = new();
    private ClientSession _session = null!;

    public int AnimalCount => _animals.Count;

    public void Attach(ClientSession session) => _session = session;

    public override void _Process(double delta)
    {
        if (_session == null) return;
        var seen = new HashSet<int>();
        foreach (var (id, p) in _session.Npcs)
        {
            seen.Add(id);
            Place(id, p.X + 0.5f, p.Z + 0.5f, delta, isPlayer: false);
            _figures[id].Node.Scale = Vector3.One * (p.Child ? 0.65f : 1f);
        }
        foreach (var (id, p) in _session.Players)
        {
            seen.Add(id);
            Place(id, p.X, p.Z, delta, isPlayer: true, p.FeetY + p.JumpCm / 100f);
            var node = _figures[id].Node;
            var height = p.Pose switch { PlayerPose.Sliding => 0.52f, PlayerPose.Kneeling => 0.57f, _ => 1f };
            node.Scale = node.Scale.Lerp(new Vector3(1, height, 1), 1f - Mathf.Exp(-18f * (float)delta));
        }
        foreach (var id in new List<int>(_figures.Keys))
        {
            if (seen.Contains(id)) continue;
            _figures[id].Node.QueueFree();
            _figures.Remove(id);
        }

        foreach (var (id, a) in _session.Creatures)
        {
            if (!_animals.TryGetValue(id, out var f)) f = _animals[id] = CreateAnimal(a.Species);
            var h = a.FeetY > 0 ? a.FeetY : Walkability.StandHeight(_session, a.X, a.Z);
            var target = new Vector3(a.X + 0.5f, h < 1 ? f.Node.Position.Y : h, a.Z + 0.5f);
            f.Node.Position = f.Node.Position.DistanceTo(target) > 6 ? target : f.Node.Position.Lerp(target, 1f - Mathf.Exp(-6f * (float)delta));
            f.Node.Scale = Vector3.One * (a.Juvenile ? 0.65f : 1f);
            f.Label.Text = AnimalLabel(a);
        }
        foreach (var id in new List<int>(_animals.Keys))
        {
            if (_session.Creatures.ContainsKey(id)) continue; // out of view, or taken by a wolf
            _animals[id].Node.QueueFree();
            _animals.Remove(id);
        }
    }

    /// <summary>Nearest animal within the radius (for interacting), or null.</summary>
    public int? NearestAnimal(Vector3 at, float radius, bool wildTrustOnly = false)
    {
        int? best = null;
        var bestD = radius;
        foreach (var (id, a) in _session.Creatures)
        {
            if (wildTrustOnly && a.Species is not (Species.Deer or Species.Wolf)) continue;
            if (a.FeetY > 0 && Mathf.Abs(a.FeetY - at.Y) > 2) continue;
            var d = new Vector2(a.X + 0.5f - at.X, a.Z + 0.5f - at.Z).Length();
            if (d <= bestD) { best = id; bestD = d; }
        }
        return best;
    }

    public string AnimalLabel(CreatureView a)
    {
        var text = Creatures.Name(a.Species) + (a.Juvenile ? " · Jungtier" : "");
        if (a.Species == Species.Boar && a.Mood == CrawlerMood.Windup) return text + " · setzt zum Angriff an";
        if (a.Species == Species.Boar && a.Mood == CrawlerMood.Recovering) return text + " · sammelt sich";
        if (a.Species == Species.RootStag) return a.Owner != 0 ? "Wurzelhirsch · Abkommen geschlossen" : a.Mood switch
        {
            CrawlerMood.Windup => "Wurzelhirsch · Stampfer angekündigt!",
            CrawlerMood.Recovering => "Wurzelhirsch · verwundbar · J/RB+Y",
            _ => "Wurzelhirsch · G/Y: Abkommen · J/RB+Y: Kampf",
        };
        if (a.Species == Species.Crawler)
        {
            var trust = a.Owner == 0 ? $"Vertrauen {a.Bond}%" :
                a.Owner == _session.PlayerId ? "vertraut dir" : "vertraut einem anderen Spieler";
            var mood = a.Mood switch
            {
                CrawlerMood.Windup => "holt aus · ausweichen!",
                CrawlerMood.Recovering => "ungeschützt · J/RB+Y",
                CrawlerMood.Investigating => "folgt dem Geräusch",
                CrawlerMood.AvoidingLight => "weicht vor Licht zurück",
                _ => "ruht",
            };
            return $"{text} · {mood} · {trust}";
        }
        if (a.Species is Species.Deer or Species.Wolf)
            return a.Owner == 0 ? $"{text} · Vertrauen {a.Bond}%" : $"{text} · vertraut " +
                (a.Owner == _session.PlayerId ? "dir" : _session.Names.GetValueOrDefault(a.Owner).Name ?? "einem anderen Spieler") +
                (a.Following ? " · folgt" : "");
        if (a.Owner != 0)
            text += a.Owner == _session.PlayerId ? $" (deins, Bindung {a.Bond})"
                : $" ({(_session.Names.TryGetValue(a.Owner, out var n) ? n.Name : $"Spieler {a.Owner}")})";
        if (a.Following) text += " · folgt";
        if (a.PenResident) text += " · im Gehege";
        if (a.Produce > 0) text += $" · {a.Produce} {Block.Name(Creatures.ProduceItem(a.Species))}";
        return text;
    }

    private (Node3D, Label3D) CreateAnimal(Species s)
    {
        var (size, color) = s switch
        {
            Species.Chicken => (new Vector3(0.35f, 0.4f, 0.45f), new Color(0.95f, 0.95f, 0.9f)),
            Species.Sheep => (new Vector3(0.6f, 0.7f, 1.0f), new Color(0.85f, 0.85f, 0.8f)),
            Species.RootStag => (new Vector3(1.0f, 2.1f, 1.6f), new Color(0.33f, 0.42f, 0.21f)),
            Species.Crawler => (new Vector3(0.9f, 0.35f, 0.8f), new Color(0.43f, 0.28f, 0.18f)),
            Species.Boar => (new Vector3(0.7f, 0.65f, 1.0f), new Color(0.28f, 0.18f, 0.13f)),
            Species.Hare => (new Vector3(0.28f, 0.33f, 0.42f), new Color(0.52f, 0.42f, 0.3f)),
            Species.Deer => (new Vector3(0.45f, 1.1f, 1.1f), new Color(0.6f, 0.4f, 0.25f)),
            _ => (new Vector3(0.45f, 0.8f, 1.2f), new Color(0.35f, 0.35f, 0.38f)),
        };
        var node = new Node3D();
        node.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size }, Position = new Vector3(0, size.Y / 2, 0),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = color },
        });
        if (s == Species.Crawler)
        {
            var chitin = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.13f, 0.09f) };
            foreach (var side in new[] { -1, 1 })
            foreach (var z in new[] { -0.25f, 0f, 0.25f })
            {
                node.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(0.35f, 0.09f, 0.11f) },
                    Position = new Vector3(side * 0.50f, 0.09f, z),
                    RotationDegrees = new Vector3(0, 0, side * -18),
                    MaterialOverride = chitin,
                });
            }
        }
        var label = new Label3D
        {
            Position = new Vector3(0, size.Y + 0.5f, 0), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 40, PixelSize = 0.01f, NoDepthTest = s != Species.Crawler,
        };
        node.AddChild(label);
        AddChild(node);
        return (node, label);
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

    private void Place(int id, float x, float z, double delta, bool isPlayer, float? height = null)
    {
        if (!_figures.TryGetValue(id, out var f)) f = _figures[id] = Create(id, isPlayer);
        // Figures get their people's silhouette as soon as the server has sent it (with the name).
        if (_session.Looks.TryGetValue(id, out var look) && f.Node.GetNodeOrNull($"Figur_{look.People}_{look.Look}") == null)
        {
            foreach (var child in f.Node.GetChildren()) if (child is MeshInstance3D or Node3D && child != f.Label) child.QueueFree();
            f.Node.AddChild(Figures.Build(look.People, look.Look));
        }
        var h = height is { } feetY ? feetY : Walkability.StandHeight(_session, Mathf.FloorToInt(x), Mathf.FloorToInt(z));
        var y = h < 1 ? f.Node.Position.Y : h;
        var target = new Vector3(x, y, z);
        f.Node.Position = f.Node.Position.DistanceTo(target) > 6 ? target : f.Node.Position.Lerp(target, 1f - Mathf.Exp(-6f * (float)delta));
        if (_session.Names.TryGetValue(id, out var n)) f.Label.Text = !isPlayer && _session.Looks.TryGetValue(id, out var resident)
            ? $"{n.Name} · {Peoples.Name(resident.People)}{Profession(n.Job)}" : n.Name;
    }

    private static string Profession(Job job) => job switch
    {
        Job.Farmer => " · Feldarbeit", Job.Woodcutter => " · Holzfällen",
        Job.Sawyer => " · Sägewerk", Job.Builder => " · Bau", _ => "",
    };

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
