using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using World.Core.Nav;
using World.Core.Sim;
using World.Core.Voxel;
using World.Net;

namespace UnwrittenRealms.Client;

/// <summary>
/// Other players and NPCs as simple figures with name labels. The server sends NPC positions twice per
/// second (one block per simulation step) and player positions every tick; the client interpolates.
/// Animals use camera-facing 2D sprites and labels for ownership, bond and available produce.
/// </summary>
public partial class Entities : Node3D
{
    private readonly Dictionary<int, (Node3D Node, Label3D Label)> _figures = new();
    private readonly Dictionary<int, (Node3D Node, Label3D Label, DirectionalSprite Sprite)> _animals = new();
    private ClientSession _session = null!;

    public Vector3 Focus { get; set; }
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

        var camera = GetViewport().GetCamera3D();
        foreach (var (id, a) in _session.Creatures)
        {
            if (!_animals.TryGetValue(id, out var f)) f = _animals[id] = CreateAnimal(a.Species);
            var h = a.FeetY > 0 ? a.FeetY : Walkability.StandHeight(_session, a.X, a.Z);
            var target = new Vector3(a.X + 0.5f, h < 1 ? f.Node.Position.Y : h, a.Z + 0.5f);
            var offset = target - f.Node.Position;
            var blend = 1f - Mathf.Exp(-6f * (float)delta);
            f.Node.Position = offset.LengthSquared() > 36 ? target : f.Node.Position.Lerp(target, blend);
            if (camera != null) f.Sprite.Face(camera, offset.LengthSquared() <= 36 ? offset : Vector3.Zero);
            f.Node.Scale = Vector3.One * (a.Juvenile ? 0.65f : 1f);
            f.Label.Visible = f.Node.Position.DistanceSquaredTo(Focus) < 49f;
            if (f.Label.Visible) f.Label.Text = AnimalLabel(a);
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

    public int? AimAnimal(Camera3D camera, Vector2 pointer, Vector3 playerPosition)
    {
        int? closest = null;
        var best = 30f * 30f;
        foreach (var (id, animal) in _animals)
        {
            var feet = animal.Node.GlobalPosition;
            var center = feet + Vector3.Up * animal.Sprite.Texture.GetHeight() * animal.Sprite.PixelSize * 0.5f;
            if (playerPosition.DistanceSquaredTo(feet) > 2.5f * 2.5f || camera.IsPositionBehind(center)) continue;
            var distance = camera.UnprojectPosition(center).DistanceSquaredTo(pointer);
            if (distance >= best) continue;
            best = distance;
            closest = id;
        }
        return closest;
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

    internal bool SmokeCreatureSprites() =>
        _animals.Count > 0 &&
        _animals.Values.All(animal => animal.Sprite.Texture != null &&
            animal.Sprite.Billboard == BaseMaterial3D.BillboardModeEnum.Enabled) &&
        Enum.GetValues<Species>().All(species => Enum.GetValues<SpriteView>().All(view => CreatureArtwork.Get(species, view) != null));

    private (Node3D, Label3D, DirectionalSprite) CreateAnimal(Species species)
    {
        var height = species switch
        {
            Species.Chicken => 0.62f,
            Species.Sheep => 0.88f,
            Species.Deer => 1.36f,
            Species.Wolf => 1.02f,
            Species.Crawler => 0.58f,
            Species.RootStag => 3.0f,
            Species.Boar => 0.9f,
            Species.Hare => 0.46f,
            _ => 1f,
        };
        var texture = CreatureArtwork.Get(species, SpriteView.Side);
        var node = new Node3D();
        var sprite = new DirectionalSprite
        {
            Texture = texture,
            Artwork = view => CreatureArtwork.Get(species, view),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            AlphaCut = SpriteBase3D.AlphaCutMode.Discard,
            PixelSize = height / texture.GetHeight(),
            Offset = new Vector2(0, texture.GetHeight() / 2f - 4f),
        };
        node.AddChild(sprite);
        var label = new Label3D
        {
            Position = new Vector3(0, height + 0.35f, 0), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 40, PixelSize = 0.01f,
        };
        node.AddChild(label);
        AddChild(node);
        return (node, label, sprite);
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
        if (_session.Looks.TryGetValue(id, out var look) && f.Node.GetNodeOrNull(Figures.FigureName(look.People, look.Look)) == null)
        {
            var sprite = f.Node.GetChild<DirectionalSprite>(0);
            f.Node.RemoveChild(sprite);
            sprite.QueueFree();
            var replacement = Figures.Build(look.People, look.Look);
            f.Node.AddChild(replacement);
            f.Node.MoveChild(replacement, 0);
        }
        var h = height is { } feetY ? feetY : Walkability.StandHeight(_session, Mathf.FloorToInt(x), Mathf.FloorToInt(z));
        var y = h < 1 ? f.Node.Position.Y : h;
        var target = new Vector3(x, y, z);
        var offset = target - f.Node.Position;
        var teleport = offset.LengthSquared() > 36;
        f.Node.Position = teleport ? target : f.Node.Position.Lerp(target, 1f - Mathf.Exp(-6f * (float)delta));
        if (GetViewport().GetCamera3D() is { } camera)
        {
            var sprite = f.Node.GetChild<DirectionalSprite>(0);
            var movement = teleport ? Vector3.Zero : offset;
            sprite.Face(camera, movement);
            sprite.AnimateWalk(new Vector2(movement.X, movement.Z).Length() * (1f - Mathf.Exp(-6f * (float)delta)), (float)delta);
        }
        f.Label.Visible = isPlayer || f.Node.Position.DistanceSquaredTo(Focus) < 49f;
        if (f.Label.Visible && _session.Names.TryGetValue(id, out var n)) f.Label.Text = !isPlayer && _session.Looks.TryGetValue(id, out var resident)
            ? $"{n.Name} · {Peoples.Name(resident.People)}{Profession(n.Job)}" : n.Name;
    }

    internal bool SmokeCharacterSprites() => _figures.Count > 0 && _figures.Values.All(figure =>
        figure.Node.GetChild(0) is DirectionalSprite { Texture: not null } sprite &&
        sprite.Billboard == BaseMaterial3D.BillboardModeEnum.Enabled);

    private static string Profession(Job job) => job switch
    {
        Job.Farmer => " · Feldarbeit", Job.Woodcutter => " · Holzfällen",
        Job.Sawyer => " · Sägewerk", Job.Builder => " · Bau", _ => "",
    };

    private (Node3D, Label3D) Create(int id, bool isPlayer)
    {
        var node = new Node3D();
        node.AddChild(Figures.Build(People.Human, 0));
        var label = new Label3D
        {
            Text = isPlayer ? $"Spieler {id}" : $"#{id}", Position = new Vector3(0, 2.2f, 0),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FontSize = 48, PixelSize = 0.01f,
        };
        node.AddChild(label);
        AddChild(node);
        return (node, label);
    }
}
