using System;
using System.Globalization;
using System.Linq;
using Godot;
using World.Core.Nav;
using World.Core.Sim;
using World.Core.Voxel;
using World.Net;

namespace UnwrittenRealms.Client;

/// <summary>
/// Client of the vertical slice: connects to the dedicated server (or starts a local one),
/// shows the valley in 2.5D, moves the player, mines and places blocks, talks to NPCs.
/// Command line (after "--"): --server=HOST[:PORT] | --local, --id=N, --name=TEXT,
/// --people=mensch|katzenmensch|elf|zwerg|ork (or 0..4) and --look=0..3 to skip the selection, --smoke=N.
/// Without a saved choice for this id the character selection comes first.
/// </summary>
public partial class Main : Node3D
{
    public const float WalkSpeed = 5f; // m/s, server allows up to 8

    private const string ProfilePath = "user://profil.cfg";

    private ClientSession _session = null!; // created once people and look are known
    private CharacterSelect? _select;
    private (string Host, int Port, int Id, string Name) _login;
    private People? _expectSmoke;
    private int _selectStep;
    private double _selectTimer;
    private LocalServer? _local;
    private WorldView _world = null!;
    private Entities _entities = null!;
    private CameraRig _rig = null!;
    private Hud _hud = null!;
    private Node3D _avatar = null!;
    private MeshInstance3D _cursor = null!;
    private Vector3 _pos;
    private int _feetY;
    private Vector2 _facing = new(1, 0);
    private bool _placed;
    private int _selected;
    private bool _foveation = true;
    private double _sendTimer;
    private double _smoke = -1;
    private int _smokeEdit;
    private bool? _smokeZoom;

    public override void _Ready()
    {
        InputSetup.Register();
        var args = OS.GetCmdlineUserArgs();
        var id = (int)Number(args, "--id=", 1);
        var name = Text(args, "--name=", $"Spieler{id}");
        var (host, port) = ("127.0.0.1", 7777);
        if (Text(args, "--server=", "") is { Length: > 0 } server)
        {
            var parts = server.Split(':');
            host = parts[0];
            if (parts.Length > 1) port = int.Parse(parts[1], CultureInfo.InvariantCulture);
        }
        _smoke = Number(args, "--smoke=", -1);
        var localHost = args.Contains("--local") || (args.Length == 0 && !OS.HasFeature("editor"));
        if (localHost) _local = new LocalServer(ProjectSettings.GlobalizePath("user://welt.db"), port);

        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-55, -30, 0), ShadowEnabled = true });
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.62f, 0.76f, 0.9f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.55f, 0.55f, 0.6f),
            },
        });

        _world = new WorldView();
        _entities = new Entities();
        _rig = new CameraRig();
        _hud = new Hud();
        AddChild(_world);
        AddChild(_entities);
        AddChild(_rig);
        AddChild(_hud);
        _avatar = new Node3D(); // the figure is built once the server has confirmed people and look
        AddChild(_avatar);
        _cursor = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = Vector3.One * 1.04f },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1, 1, 0, 0.35f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            },
            Visible = false,
        };
        AddChild(_cursor);

        _login = (host, port, id, name);
        _hud.Question += q => { if (_entities.NearestNpc(_pos, 6) is { } npc) _session?.Ask(npc, q); };
        Foveation.Apply(GetViewport(), _foveation);

        // Choice from the command line, else the saved one for this id (not in a smoke test), else the selection.
        var chosen = ParsePeople(Text(args, "--people=", "")) is { } given ? (given, (byte)Math.Clamp(Number(args, "--look=", 0), 0, Peoples.Looks - 1)) : (_smoke < 0 ? LoadChoice(id) : null);
        if (chosen is { } c) { StartSession(c.Item1, c.Item2); return; }
        _hud.Visible = false;
        _select = new CharacterSelect(People.Human, 0);
        _select.Chosen += (people, look) =>
        {
            if (_smoke < 0) SaveChoice(id, people, look);
            _select.QueueFree();
            _select = null;
            _hud.Visible = true;
            StartSession(people, look);
        };
        AddChild(_select);
    }

    private void StartSession(People people, byte look)
    {
        _session = new ClientSession(_login.Host, _login.Port, _login.Id, _login.Name, people, look);
        _world.Attach(_session);
        _entities.Attach(_session);
    }

    /// <summary>Remembered per player id, so the selection appears only before the first entry (the server keeps the real record).</summary>
    private static (People, byte)? LoadChoice(int id)
    {
        var cfg = new ConfigFile();
        if (cfg.Load(ProfilePath) != Error.Ok || !cfg.HasSection($"spieler_{id}")) return null;
        var people = (int)cfg.GetValue($"spieler_{id}", "volk", 0);
        var look = (int)cfg.GetValue($"spieler_{id}", "aussehen", 0);
        return Peoples.IsValid((byte)people, (byte)look) ? ((People)people, (byte)look) : null;
    }

    private static void SaveChoice(int id, People people, byte look)
    {
        var cfg = new ConfigFile();
        cfg.Load(ProfilePath);
        cfg.SetValue($"spieler_{id}", "volk", (int)people);
        cfg.SetValue($"spieler_{id}", "aussehen", (int)look);
        cfg.Save(ProfilePath);
    }

    private static People? ParsePeople(string text) => text.ToLowerInvariant() switch
    {
        "" => null,
        "mensch" or "human" or "0" => People.Human,
        "katzenmensch" or "catfolk" or "1" => People.Catfolk,
        "elf" or "2" => People.Elf,
        "zwerg" or "dwarf" or "3" => People.Dwarf,
        "ork" or "orc" or "4" => People.Orc,
        _ => null,
    };

    public override void _Process(double delta)
    {
        if (_select != null) { if (_smoke >= 0) SmokeSelect(delta); return; }
        if (_session == null) return;
        _session.Poll();
        if (_session.Connected && !_placed && _session.Chunks.Count > 0)
        {
            _feetY = _session.FeetY;
            _pos = new Vector3(_session.X, _feetY, _session.Z);
            _placed = true;
            _avatar.AddChild(Figures.Build(_session.People, _session.Look)); // what the server saved, which may be an earlier choice
        }
        if (_placed) Walk((float)delta);
        if (_smoke >= 0) Smoke(delta);
        _avatar.Position = _pos;
        _rig.Target = _pos;
        _world.Focus = _pos;
        UpdateCursor(out var hit);
        _hud.Show(_session, _world, Selected(), _entities.NearestNpc(_pos, 6), Engine.GetFramesPerSecond(), _foveation, _local != null);
        if (_hud.Typing) return;

        if (Input.IsActionJustPressed("mine_below") && GroundBelow() is { } ground)
            _session.Edit(CommandKind.Mine, ground);
        else if (Input.IsActionJustPressed("remove_block") && hit is { } h && InReach(h.Block))
            _session.Edit(CommandKind.Mine, h.Block);
        if (Input.IsActionJustPressed("place_block") && hit is { } p && Selected() is { } block && InReach(p.PlaceTarget))
            _session.Edit(CommandKind.Place, p.PlaceTarget, block);
        if (Input.IsActionJustPressed("next_block")) _selected++;
        if (Input.IsActionJustPressed("talk") && _entities.NearestNpc(_pos, 6) != null) _hud.OpenQuestion(gamepad: Input.GetConnectedJoypads().Count > 0 && !_rig.MouseActive);
        if (Input.IsActionJustPressed("cut_toggle")) _world.CutY = _world.CutY == GreedyMesher.NoCut ? (int)_pos.Y : GreedyMesher.NoCut;
        if (_world.CutY != GreedyMesher.NoCut && Input.IsActionJustPressed("cut_up")) _world.CutY++;
        if (_world.CutY != GreedyMesher.NoCut && Input.IsActionJustPressed("cut_down")) _world.CutY--;
        if (Input.IsActionJustPressed("toggle_foveation")) { _foveation = !_foveation; Foveation.Apply(GetViewport(), _foveation); }
        if (Input.IsActionJustPressed("toggle_help")) _hud.ToggleHelp();
    }

    /// <summary>Camera-relative walking with the server's rules: no water, no tree trunks, at most one block up or down per step.</summary>
    private void Walk(float dt)
    {
        var input = _hud.Typing ? Vector2.Zero : Input.GetVector("move_left", "move_right", "move_forward", "move_back");
        if (input.LengthSquared() > 0.01f)
        {
            var dir = new Vector2(input.X, input.Y).Rotated(-_rig.Yaw);
            _facing = dir.Normalized();
            var next = new Vector2(_pos.X, _pos.Z) + dir * WalkSpeed * dt;
            if (!TryWalk(next) && !TryWalk(new Vector2(next.X, _pos.Z)))
                TryWalk(new Vector2(_pos.X, next.Y));
        }
        var h = Walkability.SettleHeight(_session, Mathf.FloorToInt(_pos.X), Mathf.FloorToInt(_pos.Z), _feetY);
        if (h != Walkability.NoGround) _feetY = h;
        _pos.Y = Mathf.Lerp(_pos.Y, _feetY, 1f - Mathf.Exp(-20f * dt));

        _sendTimer -= dt;
        if (_sendTimer <= 0) { _session.Move(_pos.X, _pos.Z); _sendTimer = 1.0 / GameServer.TickHz; }
    }

    private bool TryWalk(Vector2 next)
    {
        int x = Mathf.FloorToInt(next.X), z = Mathf.FloorToInt(next.Y);
        if (x != Mathf.FloorToInt(_pos.X) || z != Mathf.FloorToInt(_pos.Z))
        {
            var height = Walkability.StepHeight(_session, x, z, _feetY);
            if (height == Walkability.NoGround) return false;
            _feetY = height;
        }
        (_pos.X, _pos.Z) = (next.X, next.Y);
        return true;
    }

    /// <summary>Mouse in use: block under the mouse. Gamepad: the block two metres in front of the player.</summary>
    private void UpdateCursor(out VoxelHit? hit)
    {
        Vector3 o, d;
        if (_rig.MouseActive) (o, d) = _rig.RayThrough(GetViewport().GetMousePosition());
        else
        {
            var front = new Vector3(_pos.X + _facing.X * 2f, _pos.Y + 0.5f, _pos.Z + _facing.Y * 2f);
            d = _rig.ViewDirection;
            o = front - d * 40f;
        }
        hit = VoxelRaycast.Cast(_session, o.X, o.Y, o.Z, d.X, d.Y, d.Z, 300, _world.CutY);
        _cursor.Visible = hit != null;
        if (hit is not { } h) return;
        _cursor.GlobalPosition = new Vector3(h.Block.X + 0.5f, h.Block.Y + 0.5f, h.Block.Z + 0.5f);
        ((StandardMaterial3D)_cursor.MaterialOverride).AlbedoColor = InReach(h.Block) ? new Color(1, 1, 0, 0.35f) : new Color(1, 0.2f, 0.2f, 0.3f);
    }

    private BlockPos? GroundBelow()
    {
        var x = Mathf.FloorToInt(_pos.X);
        var z = Mathf.FloorToInt(_pos.Z);
        var height = Walkability.SettleHeight(_session, x, z, _feetY);
        return height == Walkability.NoGround ? null : new BlockPos(x, height - 1, z);
    }

    private bool InReach(BlockPos b) =>
        EditRules.InReach(Mathf.FloorToInt(_pos.X), Mathf.RoundToInt(_pos.Y), Mathf.FloorToInt(_pos.Z), b);

    private ushort? Selected()
    {
        var items = _session.Inventory.Where(kv => kv.Value > 0 && EditRules.IsPlaceable(kv.Key)).Select(kv => kv.Key).OrderBy(b => b).ToList();
        if (_session.Inventory.TryGetValue(Block.Log, out var logs) && logs > 0) items.Add(Block.Brace);
        return items.Count == 0 ? null : items[_selected % items.Count];
    }

    /// <summary>
    /// --smoke=N: automatic check without a person (also headless): after connecting it mines the block
    /// directly under the player and verifies wheel zoom in both directions before reporting the result.
    /// </summary>
    private void Smoke(double delta)
    {
        _smokeZoom ??= SmokeZoom();
        _smoke -= delta;
        if (_placed && _smokeEdit == 0 && _world.Pending == 0 && _world.ChunkCount > 0 && GroundBelow() is { } ground)
            _smokeEdit = _session.Edit(CommandKind.Mine, ground);
        if (_smoke > 0) return;
        var ack = _smokeEdit > 0 && _session.Acks.TryGetValue(_smokeEdit, out var a) ? a.Flags.ToString() : "keins";
        GD.Print($"SMOKE connected={_session.Connected} chunks={_session.Chunks.Count} meshed={_world.ChunkCount} pending={_world.Pending} " +
                 $"npcs={_session.Npcs.Count} names={_session.Names.Count} ack={ack} wheel={_smokeZoom} inventory={_session.Inventory.Values.Sum()} pos={_pos} fps={Engine.GetFramesPerSecond()}");
        var figure = _avatar.GetChildCount() > 0 ? _avatar.GetChild(0).Name.ToString() : "keine";
        var peopleOk = _expectSmoke is not { } expected || (_session.People == expected && _session.Look == 3 && figure == $"Figur_{expected}_3");
        GD.Print($"SMOKE-PEOPLE people={_session.People} look={_session.Look} figure={figure} selection={(_expectSmoke != null ? "gamepad" : "skipped")} ok={peopleOk}");
        GetTree().Quit(_session.Connected && _world.ChunkCount > 0 && ack.Contains("Applied") && _smokeZoom == true && peopleOk ? 0 : 1);
        _smoke = double.MaxValue;
    }

    private bool SmokeZoom()
    {
        var before = _rig.ZoomSize;
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp, Pressed = true, Factor = 1 });
        Input.FlushBufferedEvents();
        var closer = _rig.ZoomSize;
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.WheelDown, Pressed = true, Factor = 1 });
        Input.FlushBufferedEvents();
        return closer < before && _rig.ZoomSize > closer;
    }

    /// <summary>
    /// Smoke test of the selection with gamepad-style input only: right, right, A picks the elf,
    /// down (lands on look 3, below the elf), right, A picks look 4, down, A enters. Checked after login.
    /// </summary>
    private void SmokeSelect(double delta)
    {
        _selectTimer -= delta;
        if (_selectTimer > 0) return;
        _selectTimer = 0.15;
        string[] script = ["ui_right", "ui_right", "ui_accept", "ui_down", "ui_right", "ui_accept", "ui_down", "ui_accept"];
        if (_selectStep >= script.Length) return;
        _expectSmoke = People.Elf;
        foreach (var pressed in new[] { true, false })
            Input.ParseInputEvent(new InputEventAction { Action = script[_selectStep], Pressed = pressed });
        _selectStep++;
    }

    public override void _ExitTree()
    {
        _session?.Dispose();
        _local?.Stop();
    }

    private static string Text(string[] args, string prefix, string fallback) =>
        args.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..] ?? fallback;

    private static double Number(string[] args, string prefix, double fallback) =>
        double.TryParse(Text(args, prefix, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;
}
