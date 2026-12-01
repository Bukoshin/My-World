using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using Godot;
using World.Core.Nav;
using World.Core.Sim;
using World.Core.Voxel;
using World.Net;

namespace UnwrittenRealms.Client;

/// <summary>
/// Client of the vertical slice: connects to the dedicated server (or starts a local one),
/// shows the valley in first person or overview, moves the player, edits terrain and talks to NPCs.
/// Command line (after "--"): --server=HOST[:PORT] | --local, --id=N, --name=TEXT,
/// --people=mensch|katzenmensch|elf|zwerg|ork (or 0..4) and --look=0..3 to skip the selection, --smoke=N.
/// </summary>
public partial class Main : Node3D
{
    public const float WalkSpeed = 5f; // m/s, server allows up to 8

    private int _worldSlot = 1;
    private string WorldPath => WorldPathFor(_worldSlot);
    private string ProfilePath => _worldSlot == 1 ? "user://profil.cfg" : $"user://profil-{_worldSlot}.cfg";
    private static string WorldPathFor(int slot) => slot == 1 ? "user://welt.db" : $"user://welt-{slot}.db";

    private ClientSession _session = null!; // created once people and look are known
    private CharacterSelect? _select;
    private (string Host, int Port, int Id, string Name) _login;
    private People? _expectSmoke;
    private int _selectStep;
    private double _selectTimer;
    private LocalServer? _local;
    private bool _startLocal;
    private WorldView _world = null!;
    private Entities _entities = null!;
    private CameraRig _rig = null!;
    private Hud _hud = null!;
    private Node3D _avatar = null!;
    private MeshInstance3D _cursor = null!;
    private Vector3 _pos;
    private int _feetY;
    private bool _kneeling;
    private bool _padKneeling;
    private float _jumpTime;
    private Leap? _leap;
    private bool _leapPending;
    private float _leapElapsed;
    private float _jumpOffset;
    private float _slideTime;
    private Vector2 _slideDirection;
    private const float JumpDuration = 0.64f;
    private const float SlideDuration = 0.55f;
    private Vector2 _facing = new(1, 0);
    private bool _placed;
    private int _selected;
    private CommandKind _terrainMode = CommandKind.Place;
    private MeshInstance3D _buildPreview = null!;
    private EditError _placementPrediction;
    private int _placementEdit;
    private double _placementFeedbackUntil;
    private bool _captureBuildMenu;
    private bool _captureFord;
    private Camera3D? _fordCamera;
    private int _levelHeight;
    private int _terrainEdit;
    private int _bridgeDayEdit;
    private int _craftEdit;
    private ushort _craftOutput;
    private CommandKind _craftAction;
    private int _feedingEdit;
    private int _feedingTarget;
    private bool _foveation = true;
    private double _sendTimer;
    private double _smoke = -1;
    private int _smokeEdit;
    private bool? _smokeZoom;
    private bool _smokeCamera;
    private bool _smokeMovement;

    public override void _Ready()
    {
        InputSetup.Register();
        var args = OS.GetCmdlineUserArgs();
        var id = (int)Number(args, "--id=", 1);
        var name = Text(args, "--name=", $"Spieler{id}");
        var endpoint = new LanEndpoint("127.0.0.1", LanEndpoint.DefaultPort);
        if (Text(args, "--server=", "") is { Length: > 0 } server)
        {
            if (!LanEndpoint.TryParse(server, out endpoint))
            {
                GD.PushError("Ungültige LAN-Adresse. Beispiel: 192.168.1.20:7777.");
                GetTree().Quit(2);
                return;
            }
        }
        _smoke = Number(args, "--smoke=", -1);
        _captureFord = _smoke >= 0 && args.Contains("--capture-ford") && args.Contains("--local");
        _captureBuildMenu = _smoke >= 0 && args.Contains("--capture-build-menu");
        _startLocal = args.Contains("--local") || (args.Length == 0 && !OS.HasFeature("editor"));

        AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-43, -30, 0), ShadowEnabled = true,
            LightColor = new Color("#fff0cf"), LightEnergy = 0.88f,
        });
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Sky,
                Sky = new Sky { SkyMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://art/valley_sky.gdshader") } },
                AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.54f, 0.56f, 0.54f),
                FogEnabled = true, FogLightColor = new Color(0.64f, 0.78f, 0.88f), FogDensity = 0.00065f, FogSkyAffect = 0.06f,
            },
        });

        _world = new WorldView();
        _entities = new Entities();
        _rig = new CameraRig();
        _rig.SetDialogOpen(true); // Character selection needs a visible pointer before any game input.
        _hud = new Hud();
        _hud.BuildPieceChosen += SelectBuildPiece;
        _hud.BuildCraftRequested += RequestCraft;
        _hud.CameraToggleRequested += () => _rig.SetFirstPerson(!_rig.FirstPerson);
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
        _buildPreview = new MeshInstance3D
        {
            Mesh = new BoxMesh(), Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            },
        };
        AddChild(_buildPreview);

        _login = (endpoint.Host, endpoint.Port, id, name);
        _hud.Question += q => { if (_entities.NearestNpc(_pos, 6) is { } npc) _session?.Ask(npc, q); };
        Foveation.Apply(GetViewport(), _foveation);

        var slotArgument = Text(args, "--world-slot=", "");
        if (_startLocal && _smoke < 0 && slotArgument.Length == 0)
        {
            ShowWorldMenu(args);
            return;
        }
        if (_startLocal && slotArgument.Length != 0)
        {
            if (!int.TryParse(slotArgument, out var slot) || slot is < 1 or > 3)
            {
                GD.PushError("--world-slot erwartet 1, 2 oder 3.");
                GetTree().Quit(2);
                return;
            }
            _worldSlot = slot;
        }
        ChooseCharacter(args);
    }

    private void ShowWorldMenu(string[] args)
    {
        _hud.Visible = false;
        var layer = new CanvasLayer();
        AddChild(layer);
        var background = new ColorRect { Color = new Color(0.1f, 0.12f, 0.16f) };
        background.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(background);
        var column = new VBoxContainer { Position = new Vector2(60, 60), CustomMinimumSize = new Vector2(380, 0) };
        column.AddThemeConstantOverride("separation", 16);
        layer.AddChild(column);
        column.AddChild(new Label { Text = "Welt auswählen" });
        for (var slot = 1; slot <= 3; slot++)
        {
            var chosenSlot = slot;
            var exists = Godot.FileAccess.FileExists(WorldPathFor(slot));
            var button = new Button
            {
                Text = exists ? $"Welt {slot} fortsetzen" : $"Neue Welt auf Platz {slot}",
                CustomMinimumSize = new Vector2(0, 48),
            };
            button.Pressed += () =>
            {
                _worldSlot = chosenSlot;
                layer.QueueFree();
                _hud.Visible = true;
                ChooseCharacter(args);
            };
            column.AddChild(button);
            if (slot == 1) button.GrabFocus();
        }
        var lan = new Button { Text = "LAN-Spiel beitreten", CustomMinimumSize = new Vector2(0, 48) };
        lan.Pressed += () => ShowLanMenu(layer, column, args);
        column.AddChild(lan);
    }

    private void ShowLanMenu(CanvasLayer previous, VBoxContainer column, string[] args)
    {
        previous.QueueFree();
        var layer = new CanvasLayer();
        AddChild(layer);
        var backdrop = new ColorRect { Color = new Color(0.1f, 0.12f, 0.16f) };
        backdrop.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(backdrop);
        var form = new VBoxContainer { Position = column.Position, CustomMinimumSize = new Vector2(450, 0) };
        form.AddThemeConstantOverride("separation", 12);
        layer.AddChild(form);
        form.AddChild(new Label { Text = "LAN-Spiel beitreten" });
        var address = new LineEdit { PlaceholderText = "Adresse des Hosts, z. B. 192.168.1.20:7777", MaxLength = 255 };
        var guestName = new LineEdit { PlaceholderText = "Name (optional)", MaxLength = Protocol.MaxNameLength };
        var guestId = new SpinBox { MinValue = 2, MaxValue = 999, Value = 2, Step = 1, Rounded = true };
        var status = new Label();
        var connect = new Button { Text = "Beitreten", CustomMinimumSize = new Vector2(0, 42) };
        var back = new Button { Text = "Zurück", CustomMinimumSize = new Vector2(0, 42) };
        form.AddChild(address);
        form.AddChild(guestName);
        form.AddChild(new Label { Text = "Spieler-ID (jede ID nur einmal)" });
        form.AddChild(guestId);
        form.AddChild(status);
        form.AddChild(connect);
        form.AddChild(back);
        connect.Pressed += () =>
        {
            if (!LanEndpoint.TryParse(address.Text, out var server))
            {
                status.Text = "Gib eine gültige Host-Adresse und gegebenenfalls einen Port ein.";
                address.GrabFocus();
                return;
            }
            var id = (int)guestId.Value;
            var name = guestName.Text.Trim();
            _startLocal = false;
            _login = (server.Host, server.Port, id, name.Length == 0 ? $"Spieler{id}" : name);
            layer.QueueFree();
            _hud.Visible = true;
            ChooseCharacter(args);
        };
        address.TextSubmitted += _ => connect.EmitSignal(Button.SignalName.Pressed);
        back.Pressed += () => { layer.QueueFree(); ShowWorldMenu(args); };
        address.GrabFocus();
    }

    private void ChooseCharacter(string[] args)
    {
        var id = _login.Id;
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
        if (_startLocal)
            _local = new LocalServer(ProjectSettings.GlobalizePath(_captureFord ? "user://ford-capture.db" : WorldPath), _login.Port, _login.Id, _captureFord);
        _session = new ClientSession(_login.Host, _login.Port, _login.Id, _login.Name, people, look);
        _rig.SetDialogOpen(false);
        _world.Attach(_session);
        _entities.Attach(_session);
        _session.LeapStarted += plan =>
        {
            _leapPending = false;
            _leap = plan;
            _leapElapsed = 0;
            if (plan == null) _jumpTime = JumpDuration;
        };
        _session.LeapEnded += (x, y, z) =>
        {
            _leap = null;
            _leapPending = false;
            _feetY = y;
            _pos = new Vector3(x, y, z);
        };
    }

    /// <summary>Remembered per player id, so the selection appears only before the first entry (the server keeps the real record).</summary>
    private (People, byte)? LoadChoice(int id)
    {
        var cfg = new ConfigFile();
        if (cfg.Load(ProfilePath) != Error.Ok || !cfg.HasSection($"spieler_{id}")) return null;
        var people = (int)cfg.GetValue($"spieler_{id}", "volk", 0);
        var look = (int)cfg.GetValue($"spieler_{id}", "aussehen", 0);
        return Peoples.IsValid((byte)people, (byte)look) ? ((People)people, (byte)look) : null;
    }

    private void SaveChoice(int id, People people, byte look)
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
        if (!_session.Connected && _session.LastDisconnect != null &&
            (Input.IsActionJustPressed("retry_connection") ||
             (Input.IsActionJustPressed("toggle_help") && Input.IsJoyButtonPressed(0, JoyButton.RightShoulder))))
        {
            _placed = false;
            _leap = null;
            _leapPending = false;
            foreach (var child in _avatar.GetChildren())
            {
                _avatar.RemoveChild(child);
                child.QueueFree();
            }
            _session.Reconnect();
        }
        if (_session.Connected && !_placed && _session.Chunks.Count > 0)
        {
            _feetY = _session.FeetY;
            _pos = new Vector3(_session.X, _feetY, _session.Z);
            _placed = true;
            _avatar.AddChild(Figures.Build(_session.People, _session.Look)); // what the server saved, which may be an earlier choice
        }
        var buildMenu = Input.IsActionJustPressed("build_menu") || (Input.IsActionJustPressed("next_block") &&
            Input.IsJoyButtonPressed(0, JoyButton.LeftShoulder) && Input.IsJoyButtonPressed(0, JoyButton.RightShoulder));
        if (_placed && (buildMenu || _captureBuildMenu))
        {
            _hud.ToggleBuildMenu(_session.Inventory);
            _captureBuildMenu = false;
        }
        if (!_hud.Typing && Input.IsActionJustPressed("game_menu")) _hud.ToggleMenu();
        if (!_hud.Typing && Input.IsActionJustPressed("inventory")) _hud.ToggleInventory();
        _rig.SetDialogOpen(_hud.BlocksInput);
        var previousPosition = _pos;
        if (_placed) Walk((float)delta);
        var visualPosition = _pos + Vector3.Up * _jumpOffset;
        _avatar.Position = visualPosition;
        _avatar.Scale = new Vector3(1, _slideTime > 0 ? 0.52f : _kneeling ? 0.57f : 1f, 1);
        _rig.Target = visualPosition;
        if (_captureFord && _placed && _session.FordStation is { } ford)
        {
            if (_fordCamera == null)
            {
                _fordCamera = new Camera3D { Fov = 58, Current = true };
                AddChild(_fordCamera);
                _fordCamera.MakeCurrent();
            }
            _fordCamera.GlobalPosition = new Vector3(ford.X - 10, _feetY + 2.6f, ford.Z + 4.5f);
            _fordCamera.LookAt(new Vector3(ford.X + 3, _feetY + 2.5f, ford.Z - 1), Vector3.Up);
            _hud.Hide();
        }
        _rig.UpdatePose();
        if (_placed && GetViewport().GetCamera3D() is { } camera)
        {
            var sprite = _avatar.GetChild<DirectionalSprite>(0);
            var movement = _pos - previousPosition;
            sprite.Face(camera, movement);
            sprite.AnimateWalk(new Vector2(movement.X, movement.Z).Length(), (float)delta);
        }
        if (_smoke >= 0) Smoke(delta);
        _avatar.Visible = _placed && !_rig.FirstPerson;
        _world.Focus = _pos;
        _entities.Focus = _pos;
        UpdateCursor(out var hit);
        UpdateBuildPreview(hit);
        _hud.ShowAim(_placed && _rig.FirstPerson && !_hud.BlocksInput);
        string? animal = null;
        var nearTarget = _entities.NearestAnimal(_pos, 2.5f);
        var nearby = nearTarget ?? _entities.NearestAnimal(_pos, 8.5f, wildTrustOnly: true);
        if (nearby is { } a)
        {
            var creature = _session.Creatures[a];
            animal = _entities.AnimalLabel(creature);
            if (creature.Owner == 0 && Creatures.IsHuntable(creature.Species) && nearTarget == a)
                animal += " · J/RB+Y: jagen";
            if (Creatures.IsLivestock(creature.Species)) animal += " · G/Y: versorgen · H/LB+Y: führen";
            else if (creature.Species == Species.Crawler) animal += creature.Mood is CrawlerMood.Windup or CrawlerMood.Recovering ? "" :
                CrawlerFeedingStatus(a, creature) + (creature.Owner == 0 ? " · J/RB+Y: angreifen" : "");
            else if (creature.Species == Species.RootStag && _feedingTarget == a &&
                     _session.Acks.TryGetValue(_feedingEdit, out var pact) && pact.Error == EditError.NoSupport)
                animal += " · beide kahlen Äsungsplätze begrünen";
            else if (creature.Species == Species.Wolf)
            {
                if (creature.Owner == 0) animal += " · 6–8 m Abstand halten und stillstehen";
                else if (creature.Owner == _session.PlayerId) animal += " · H/LB+Y: folgen oder warten";
            }
            else if (creature.Species == Species.Deer && creature.Owner == 0) animal += " · 5–7 m Abstand halten und stillstehen";
        }
        var buildItems = BuildItems();
        _hud.ShowHotbar(buildItems, Selected());
        _hud.Show(_session, _world, Selected(), _entities.NearestNpc(_pos, 6), Engine.GetFramesPerSecond(), _foveation, _local != null, TerrainStatus(), animal, Orientation(), CraftStatus(), BridgeDayStatus());
        _hud.ShowPlacementHint(PlacementHint());
        if (buildMenu || _hud.BlocksInput || _leap != null || _leapPending) return;
        SelectHotbar(hit);

        if (Input.IsActionJustPressed("terrain_mode"))
        {
            _terrainMode = _terrainMode switch
            {
                CommandKind.Place => CommandKind.LowerArea,
                CommandKind.LowerArea => CommandKind.RaiseArea,
                CommandKind.RaiseArea => CommandKind.LevelArea,
                _ => CommandKind.Place,
            };
            _levelHeight = _feetY - 1;
            _terrainEdit = 0;
        }

        if (_placed) EditAtCursor(hit);
        var interact = Input.IsActionJustPressed("interact");
        var herd = Input.IsActionJustPressed("herd_animal") ||
            (interact && Input.IsJoyButtonPressed(0, JoyButton.LeftShoulder));
        var hunt = Input.IsActionJustPressed("hunt_animal") ||
            (interact && Input.IsJoyButtonPressed(0, JoyButton.RightShoulder));
        var bothShoulders = Input.IsJoyButtonPressed(0, JoyButton.LeftShoulder) && Input.IsJoyButtonPressed(0, JoyButton.RightShoulder);
        var toggleVest = Input.IsActionJustPressed("toggle_vest") || (interact && bothShoulders);
        if (!toggleVest && (interact || herd || hunt) && _entities.NearestAnimal(_pos, 2.5f) is { } target)
        {
            if (hunt) _session.Hunt(target);
            else if (herd) _session.Herd(target);
            else
            {
                var id = _session.Interact(target);
                if (_session.Creatures[target].Species is Species.Crawler or Species.RootStag)
                    (_feedingEdit, _feedingTarget) = (id, target);
            }
        }
        var nextBlock = Input.IsActionJustPressed("next_block");
        var planks = Input.IsActionJustPressed("craft_planks") ||
            (nextBlock && Input.IsJoyButtonPressed(0, JoyButton.LeftShoulder));
        var thatch = Input.IsActionJustPressed("craft_thatch") ||
            (nextBlock && Input.IsJoyButtonPressed(0, JoyButton.RightShoulder));
        var talk = Input.IsActionJustPressed("talk");
        var makeVest = Input.IsActionJustPressed("craft_vest") || (talk && bothShoulders);
        var makeBandage = Input.IsActionJustPressed("craft_bandage") || (talk && !bothShoulders && Input.IsJoyButtonPressed(0, JoyButton.LeftShoulder));
        var useBandage = Input.IsActionJustPressed("use_bandage") || (talk && !bothShoulders && Input.IsJoyButtonPressed(0, JoyButton.RightShoulder));
        var half = Input.IsActionJustPressed("craft_half_timber");
        var railX = Input.IsActionJustPressed("craft_rail_x");
        var railZ = Input.IsActionJustPressed("craft_rail_z");
        if (planks || thatch || makeBandage || makeVest || half || railX || railZ)
        {
            var output = makeVest ? Block.LeatherVest : makeBandage ? Block.Bandage : planks ? Block.Planks :
                half ? Block.HalfTimber : railX ? Block.RailX : railZ ? Block.RailZ : Block.Thatch;
            RequestCraft(output);
        }
        else if (nextBlock) _selected++;
        if (toggleVest)
        {
            _craftAction = CommandKind.ToggleArmor;
            _craftEdit = _session.ToggleArmor();
        }
        else if (useBandage)
        {
            _craftAction = CommandKind.UseBandage;
            _craftEdit = _session.UseBandage();
        }
        else if (talk && !makeBandage && !makeVest && _entities.NearestNpc(_pos, 6) != null)
        {
            _hud.OpenQuestion(gamepad: Input.GetConnectedJoypads().Count > 0 && !_rig.MouseActive);
            _rig.SetDialogOpen(_hud.Typing);
        }
        var cut = Input.IsActionJustPressed("cut_toggle");
        var deliver = Input.IsActionJustPressed("deliver_bridge_day") || (cut && Input.IsJoyButtonPressed(0, JoyButton.RightShoulder));
        if (deliver && _entities.NearestNpc(_pos, 3f) == ValleySetup.FisherId)
            _bridgeDayEdit = _session.DeliverBridgeDay(ValleySetup.FisherId);
        if (cut && !deliver) _world.CutY = _world.CutY == GreedyMesher.NoCut ? (int)_pos.Y : GreedyMesher.NoCut;
        if (_world.CutY != GreedyMesher.NoCut && Input.IsActionJustPressed("cut_up")) _world.CutY++;
        if (_world.CutY != GreedyMesher.NoCut && Input.IsActionJustPressed("cut_down")) _world.CutY--;
        if (Input.IsActionJustPressed("toggle_foveation")) { _foveation = !_foveation; Foveation.Apply(GetViewport(), _foveation); }
        var help = Input.IsActionJustPressed("toggle_help");
        if (Input.IsActionJustPressed("toggle_progress") || (help && Input.IsJoyButtonPressed(0, JoyButton.LeftShoulder)))
            _hud.ToggleProgress();
        else if (help) _hud.ToggleHelp();
    }

    /// <summary>Camera-relative walking with the server's rules: no water, no tree trunks, at most one block up or down per step.</summary>
    private void Walk(float dt)
    {
        if (_leap is { } leap)
        {
            _leapElapsed += dt;
            var (x, y, z) = leap.Sample(Mathf.Min(1f, _leapElapsed / Leap.Duration));
            _pos = new Vector3(x, y, z);
            _jumpOffset = 0;
            return;
        }
        if (_leapPending) return;
        var canMove = _session.Connected && !_hud.BlocksInput;
        var input = canMove ? Input.GetVector("move_left", "move_right", "move_forward", "move_back") : Vector2.Zero;
        var direction = input.Rotated(-_rig.Yaw);
        var moving = direction.LengthSquared() > 0.01f;
        var canStand = Walkability.CanStandAt(_session, Mathf.FloorToInt(_pos.X), _feetY, Mathf.FloorToInt(_pos.Z));
        if (_slideTime <= 0 && !canStand && Walkability.CanStandAt(_session, Mathf.FloorToInt(_pos.X), _feetY,
                Mathf.FloorToInt(_pos.Z), lowProfile: true)) _kneeling = true;
        if (moving) _facing = direction.Normalized();
        var shoulder = Input.IsActionPressed("rotate_left") && Input.IsJoyButtonPressed(0, JoyButton.LeftShoulder);
        var padA = shoulder && Input.IsActionJustPressed("place_block");
        var padB = shoulder && Input.IsActionJustPressed("remove_block");
        var padSlide = padB && Input.IsJoyButtonPressed(0, JoyButton.RightShoulder);

        if (canMove)
        {
            if (_slideTime <= 0 && _jumpTime <= 0)
            {
                if (padB && !padSlide) _padKneeling = !_padKneeling;
                _kneeling = _padKneeling || Input.IsActionPressed("kneel") || !canStand;
            }
            if (_slideTime <= 0 && _jumpTime <= 0 && moving && (Input.IsActionJustPressed("slide") || padSlide))
            {
                _slideTime = SlideDuration;
                _slideDirection = _facing;
            }
            if (_slideTime <= 0 && _jumpTime <= 0 && !_kneeling && (Input.IsActionJustPressed("jump") || padA))
            {
                if (moving)
                {
                    _session.RequestLeap(direction.X, direction.Y);
                    _leapPending = true;
                    return;
                }
                _jumpTime = JumpDuration;
            }
        }
        else _slideTime = 0;

        if (_slideTime > 0)
        {
            var speed = Mathf.Lerp(2.5f, 7.5f, _slideTime / SlideDuration);
            if (!TryWalk(new Vector2(_pos.X, _pos.Z) + _slideDirection * speed * dt)) _slideTime = 0;
            else _slideTime = Mathf.Max(0, _slideTime - dt);
        }
        else if (moving)
        {
            var speed = _kneeling ? 2.5f : Input.IsActionPressed("sprint") ? 7.5f : WalkSpeed;
            var next = new Vector2(_pos.X, _pos.Z) + direction * speed * dt;
            if (!TryWalk(next) && !TryWalk(new Vector2(next.X, _pos.Z)))
                TryWalk(new Vector2(_pos.X, next.Y));
        }
        var h = Walkability.SettleHeight(_session, Mathf.FloorToInt(_pos.X), Mathf.FloorToInt(_pos.Z), _feetY, lowProfile: _kneeling || _slideTime > 0);
        if (h != Walkability.NoGround) _feetY = h;
        _pos.Y = Mathf.Lerp(_pos.Y, _feetY, 1f - Mathf.Exp(-20f * dt));
        _jumpTime = Mathf.Max(0, _jumpTime - dt);
        var rise = Mathf.Sin(Mathf.Pi * (_jumpTime / JumpDuration)) * 0.85f;
        var headroom = Walkability.JumpClearance(_session, Mathf.FloorToInt(_pos.X), _feetY, Mathf.FloorToInt(_pos.Z));
        _jumpOffset = Mathf.Clamp(rise, 0, headroom);
        _rig.EyeHeight = Mathf.Lerp(_rig.EyeHeight, _slideTime > 0 ? 0.75f : _kneeling ? 0.82f : 1.65f,
            1f - Mathf.Exp(-22f * dt));
        if (!Walkability.CanStandAt(_session, Mathf.FloorToInt(_pos.X), _feetY, Mathf.FloorToInt(_pos.Z)))
        {
            if (_slideTime <= 0 && Walkability.CanStandAt(_session, Mathf.FloorToInt(_pos.X), _feetY,
                    Mathf.FloorToInt(_pos.Z), lowProfile: true)) _kneeling = true;
            _rig.EyeHeight = Mathf.Min(0.85f, _rig.EyeHeight);
        }

        _sendTimer -= dt;
        if (_sendTimer <= 0)
        {
            var pose = _slideTime > 0 ? PlayerPose.Sliding : _kneeling ? PlayerPose.Kneeling : PlayerPose.Standing;
            _session.Move(_pos.X, _pos.Z, pose, (byte)Mathf.RoundToInt(_jumpOffset * 100));
            _sendTimer = 1.0 / GameServer.TickHz;
        }
    }

    private bool TryWalk(Vector2 next)
    {
        int x = Mathf.FloorToInt(next.X), z = Mathf.FloorToInt(next.Y);
        if (x != Mathf.FloorToInt(_pos.X) || z != Mathf.FloorToInt(_pos.Z))
        {
            var height = Walkability.StepHeight(_session, x, z, _feetY, lowProfile: _kneeling || _slideTime > 0);
            if (height == Walkability.NoGround || (Input.IsActionPressed("kneel") && height < _feetY)) return false;
            _feetY = height;
        }
        (_pos.X, _pos.Z) = (next.X, next.Y);
        return true;
    }

    /// <summary>Aim from the eyes in first person and at the pointer or forward cell in overview.</summary>
    private void UpdateCursor(out VoxelHit? hit)
    {
        Vector3 o, d;
        if (_rig.FirstPerson) (o, d) = (_rig.EyePosition, _rig.ViewDirection);
        else if (_rig.MouseActive) (o, d) = _rig.RayThrough(GetViewport().GetMousePosition());
        else
        {
            var front = new Vector3(_pos.X + _facing.X * 2f, _pos.Y + 0.5f, _pos.Z + _facing.Y * 2f);
            d = _rig.ViewDirection;
            o = front - d * 40f;
        }
        var rayLength = _rig.FirstPerson ? 12 : 300;
        hit = VoxelRaycast.Cast(_session, o.X, o.Y, o.Z, d.X, d.Y, d.Z, rayLength, _world.CutY);
        _cursor.Visible = _placed && hit != null && !_hud.BlocksInput;
        if (hit is not { } h) return;
        _cursor.GlobalPosition = new Vector3(h.Block.X + 0.5f, h.Block.Y + 0.5f, h.Block.Z + 0.5f);
        ((StandardMaterial3D)_cursor.MaterialOverride).AlbedoColor = InReach(h.Block) ? new Color(1, 1, 0, 0.35f) : new Color(1, 0.2f, 0.2f, 0.3f);
    }

    private void SelectBuildPiece(ushort piece)
    {
        var index = BuildItems().IndexOf(piece);
        if (index < 0) return;
        _selected = index;
        _terrainMode = CommandKind.Place;
    }

    private void UpdateBuildPreview(VoxelHit? hit)
    {
        _buildPreview.Visible = false;
        if (!_cursor.Visible || _terrainMode != CommandKind.Place || _leap != null || _leapPending ||
            hit is not { } target || Selected() is not { } piece) return;

        var position = target.PlaceTarget;
        _placementPrediction = PredictPlacement(position, piece);
        var valid = _placementPrediction == EditError.None;
        var size = piece switch
        {
            Block.HalfTimber => new Vector3(0.5f, 0.5f, 0.5f),
            Block.RailX => new Vector3(1f, 0.5f, 0.5f),
            Block.RailZ => new Vector3(0.5f, 0.5f, 1f),
            _ => Vector3.One,
        };
        _buildPreview.Scale = size;
        _buildPreview.Position = new Vector3(position.X + 0.5f, position.Y + size.Y / 2f, position.Z + 0.5f);
        ((StandardMaterial3D)_buildPreview.MaterialOverride).AlbedoColor =
            valid ? new Color(0.33f, 0.84f, 0.56f, 0.4f) : new Color(0.81f, 0.25f, 0.16f, 0.38f);
        _buildPreview.Visible = true;
    }

    private EditError PredictPlacement(BlockPos position, ushort piece)
    {
        if (!VoxelWorld.InBounds(position.X, position.Y, position.Z) || position.Y >= _world.CutY)
            return EditError.OutOfWorld;
        if (!InReach(position)) return EditError.OutOfReach;
        if (_session.GetBlock(position.X, position.Y, position.Z) != Block.Air) return EditError.NotEmpty;
        if (_session.Inventory.GetValueOrDefault(EditRules.PlacementMaterial(piece)) == 0) return EditError.NoItem;
        if (!EditRules.CanSupportPlacement(_session, position, piece)) return EditError.NoSupport;
        if (Mathf.FloorToInt(_pos.X) == position.X && Mathf.FloorToInt(_pos.Z) == position.Z &&
            position.Y >= _feetY && position.Y <= _feetY + 1) return EditError.Occupied;
        return EditError.None;
    }

    private string? PlacementHint()
    {
        if (_hud.BlocksInput || !_placed || _terrainMode != CommandKind.Place) return null;
        if (_placementEdit != 0 && Time.GetTicksMsec() < _placementFeedbackUntil &&
            _session.Acks.TryGetValue(_placementEdit, out var result) && result.Error != EditError.None)
            return PlacementMessage(result.Error);
        if (!_buildPreview.Visible) return null;
        return _placementPrediction == EditError.None ? "Rechtsklick / A · Bauteil setzen" : PlacementMessage(_placementPrediction);
    }

    private static string PlacementMessage(EditError error) => error switch
    {
        EditError.OutOfWorld => "Bauplatz außerhalb des sichtbaren Bereichs",
        EditError.OutOfReach => "Bauplatz außer Reichweite",
        EditError.NotEmpty => "Der Bauplatz ist belegt",
        EditError.NoSupport => "Dem Bauteil fehlt eine Stütze",
        EditError.Occupied => "Eine Figur steht im Weg",
        EditError.NoItem => "Das Baumaterial fehlt",
        _ => "Hier kann das Bauteil nicht gesetzt werden",
    };

    private void EditAtCursor(VoxelHit? hit)
    {
        if (Input.IsJoyButtonPressed(0, JoyButton.LeftShoulder) &&
            (Input.IsActionJustPressed("place_block") || Input.IsActionJustPressed("remove_block"))) return;
        if (Input.IsActionJustPressed("mine_below") && GroundBelow() is { } ground)
            _session.Edit(CommandKind.Mine, ground);

        if (GetViewport().GetCamera3D() is { } camera)
        {
            var pointer = _rig.FirstPerson ? GetViewport().GetVisibleRect().Size * 0.5f : GetViewport().GetMousePosition();
            if (_entities.AimAnimal(camera, pointer, _pos) is { } animal && _session.Creatures.TryGetValue(animal, out var creature))
            {
                if (Input.IsActionJustPressed("remove_block") &&
                    (Creatures.IsHuntable(creature.Species) || creature.Species is Species.Crawler or Species.RootStag))
                {
                    _session.Hunt(animal);
                    return;
                }
                if (Input.IsActionJustPressed("place_block"))
                {
                    var id = _session.Interact(animal);
                    if (creature.Species is Species.Crawler or Species.RootStag) (_feedingEdit, _feedingTarget) = (id, animal);
                    return;
                }
            }
        }

        if (hit is not { } target) return;
        if (Input.IsActionJustPressed("remove_block") && InReach(target.Block))
        {
            if (_terrainMode == CommandKind.LevelArea)
            {
                if (EditRules.IsShapeableGround(_session.GetBlock(target.Block.X, target.Block.Y, target.Block.Z)))
                    _levelHeight = target.Block.Y;
                _terrainEdit = 0;
            }
            else if (_terrainMode != CommandKind.Place &&
                EditRules.IsShapeableGround(_session.GetBlock(target.Block.X, target.Block.Y, target.Block.Z)))
                _terrainEdit = _session.Edit(CommandKind.LowerArea, target.Block);
            else
                _session.Edit(CommandKind.Mine, target.Block);
        }

        if (!Input.IsActionJustPressed("place_block")) return;
        var selected = Selected();
        if (_terrainMode == CommandKind.Place)
        {
            if (selected is { } block && PredictPlacement(target.PlaceTarget, block) == EditError.None)
            {
                _placementEdit = _session.Edit(CommandKind.Place, target.PlaceTarget, block);
                _placementFeedbackUntil = Time.GetTicksMsec() + 2300;
            }
            return;
        }

        if (!InReach(target.Block)) return;
        var fill = selected is { } material && EditRules.IsShapeableGround(material) ? material : Block.Air;
        var column = _terrainMode == CommandKind.LevelArea ? target.Block with { Y = _levelHeight } : target.Block;
        _terrainEdit = _session.Edit(_terrainMode, column, fill);
    }

    private string? BridgeDayStatus()
    {
        if (_bridgeDayEdit == 0 || !_session.Acks.TryGetValue(_bridgeDayEdit, out var ack)) return null;
        return ack.Error switch
        {
            EditError.None when ack.Flags.HasFlag(AckFlags.Applied) => "Brückentag erledigt · ein Verband erhalten",
            EditError.QuestCompleted => "Brückentag ist für dich erledigt",
            EditError.NoItem => "Für den Brückentag brauchst du vier Bretter",
            _ => null,
        };
    }

    private void RequestCraft(ushort output)
    {
        _craftAction = CommandKind.Craft;
        _craftOutput = output;
        _craftEdit = _session.Craft(output);
    }

    private string? CraftStatus()
    {
        if (_craftEdit == 0 || !_session.Acks.TryGetValue(_craftEdit, out var ack)) return null;
        if (_craftAction == CommandKind.ToggleArmor)
            return ack.Error == EditError.NoItem ? "Kein Lederwams im Inventar" : null;
        if (_craftAction == CommandKind.UseBandage)
            return ack.Error switch
            {
                EditError.None when ack.Flags.HasFlag(AckFlags.Applied) => "Verband benutzt",
                EditError.NoInjury => "Gesundheit ist bereits voll",
                EditError.CannotBandage => "Du kannst gerade keinen Verband benutzen",
                EditError.NoItem => "Kein Verband im Inventar",
                _ => null,
            };
        var name = Block.Name(_craftOutput);
        return ack.Error switch
        {
            EditError.None when ack.Flags.HasFlag(AckFlags.Applied) => $"Hergestellt: {name}",
            EditError.NoItem => _craftOutput switch
            {
                Block.Planks => "Für Bretter brauchst du einen Stamm.",
                Block.HalfTimber or Block.RailX or Block.RailZ => "Dafür brauchst du ein Brett.",
                Block.Thatch => "Für Strohdach brauchst du zwei Laubblöcke.",
                Block.LeatherVest => "Für ein Lederwams brauchst du zwei Rehfelle, eine Wildschweinhaut, drei Hasenfelle oder einen Wolfspelz.",
                _ => "Für einen Verband brauchst du Schafwolle.",
            },
            _ => null,
        };
    }

    private string CrawlerFeedingStatus(int target, CreatureView creature)
    {
        if (creature.Owner != 0) return "";
        if (_feedingEdit > 0 && _feedingTarget == target && _session.Acks.TryGetValue(_feedingEdit, out var ack))
        {
            return ack.Error switch
            {
                EditError.NoItem => " · G/Y: zum Füttern brauchst du ein Ei",
                EditError.FeedingCooldown => " · kurz warten, dann erneut G/Y drücken",
                EditError.CreatureAgitated => " · Ruhe abwarten, dann G/Y drücken",
                EditError.NotYours => " · ein anderer Spieler füttert ihn bereits",
                _ => " · G/Y: ein Ei anbieten",
            };
        }
        return " · G/Y: ein Ei anbieten";
    }

    private string Orientation()
    {
        var direction = Mathf.PosMod(Mathf.RoundToInt(-_rig.Yaw / (Mathf.Pi / 2)), 4);
        var heading = direction switch { 0 => "N", 1 => "O", 2 => "S", _ => "W" };
        var at = new Point((int)_pos.X, (int)_pos.Z);
        var station = _session.FordStation is { } ford
            ? $" · Furtstation: X {ford.X}, Z {ford.Z} ({Mathf.RoundToInt(new Vector2(ford.X - at.X, ford.Z - at.Z).Length())} m)"
            : "";
        return $"Blick {heading} · X {at.X}, Z {at.Z}{station}";
    }

    private string TerrainStatus()
    {
        var label = _terrainMode switch
        {
            CommandKind.LowerArea => "Gelände absenken · Flächenwerkzeug",
            CommandKind.RaiseArea => "Gelände anheben · Flächenwerkzeug",
            CommandKind.LevelArea => $"Gelände ebnen · Zielhöhe {_levelHeight} · Rechtsklick/B übernimmt Höhe",
            _ => "Bauen und Einzelblockabbau",
        };
        if (_terrainEdit == 0 || !_session.Acks.TryGetValue(_terrainEdit, out var ack)) return label;
        return label + (ack.Error switch
        {
            EditError.NoTerrainSurface => " · kein bearbeitbarer Boden",
            EditError.AlreadyLevel => " · bereits eben",
            EditError.NoItem => " · Füllmaterial fehlt",
            EditError.Occupied => " · Feld belegt",
            EditError.OutOfReach => " · Ziel außer Reichweite",
            _ => "",
        });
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

    private List<ushort> BuildItems()
    {
        var items = _session.Inventory.Where(kv => kv.Value > 0 && EditRules.IsPlaceable(kv.Key)).Select(kv => kv.Key).OrderBy(b => b).ToList();
        if (_session.Inventory.TryGetValue(Block.Log, out var logs) && logs > 0) items.Add(Block.Brace);
        return items;
    }

    private ushort? Selected()
    {
        var items = BuildItems();
        return items.Count == 0 ? null : items[Mathf.PosMod(_selected, items.Count)];
    }

    private void SelectHotbar(VoxelHit? hit)
    {
        var items = BuildItems();
        if (items.Count == 0) return;
        if (!Input.IsKeyPressed(Key.Alt))
        {
            if (Input.IsActionJustPressed("zoom_step_in")) _selected--;
            if (Input.IsActionJustPressed("zoom_step_out")) _selected++;
        }
        for (var slot = 1; slot <= Math.Min(9, items.Count); slot++)
            if (Input.IsActionJustPressed($"hotbar_{slot}")) _selected = slot - 1;
        if (Input.IsActionJustPressed("pick_block") && hit is { } target && items.IndexOf(target.Id) is var index && index >= 0)
            _selected = index;
    }

    /// <summary>
    /// --smoke=N: automatic check without a person (also headless): after connecting it mines the block
    /// directly under the player and verifies wheel zoom in both directions before reporting the result.
    /// </summary>
    private void Smoke(double delta)
    {
        if (_smokeZoom == null)
        {
            _smokeCamera = SmokeCamera();
            _smokeZoom = SmokeZoom();
        }
        _smoke -= delta;
        if (_placed && !_smokeMovement) _smokeMovement = SmokeMovement();
        if (_placed && _smokeEdit == 0 && _world.Pending == 0 && _world.ChunkCount > 0 && GroundBelow() is { } ground)
            _smokeEdit = _session.Edit(CommandKind.Mine, ground);
        if (_smoke > 0) return;
        var ack = _smokeEdit > 0 && _session.Acks.TryGetValue(_smokeEdit, out var a) ? a.Flags.ToString() : "keins";
        GD.Print($"SMOKE connected={_session.Connected} slot={_worldSlot} chunks={_session.Chunks.Count} meshed={_world.ChunkCount} pending={_world.Pending} " +
                 $"npcs={_session.Npcs.Count} names={_session.Names.Count} animals={_session.Creatures.Count}/{_entities.AnimalCount} ack={ack} wheel={_smokeZoom} camera={_smokeCamera} movement={_smokeMovement} inventory={_session.Inventory.Values.Sum()} pos={_pos} fps={Engine.GetFramesPerSecond()}");
        var figure = _avatar.GetChildCount() > 0 ? _avatar.GetChild(0).Name.ToString() : "keine";
        var peopleOk = _expectSmoke is not { } expected || (_session.People == expected && _session.Look == 3 && figure == $"Figur_{expected}_3");
        GD.Print($"SMOKE-PEOPLE people={_session.People} look={_session.Look} figure={figure} selection={(_expectSmoke != null ? "gamepad" : "skipped")} ok={peopleOk}");
        var controlsOk = SmokeControls();
        _hud.ToggleBuildMenu(_session.Inventory);
        var buildMenuOk = _hud.BuildMenuVisible && _hud.BlocksInput;
        _hud.ToggleMenu();
        buildMenuOk = buildMenuOk && !_hud.BlocksInput;
        GD.Print($"SMOKE-BUILD ok={buildMenuOk}");
        GD.Print($"SMOKE-CONTROLS ok={controlsOk}");
        var spritesOk = _entities.SmokeCreatureSprites();
        var charactersOk = _avatar.GetChildCount() > 0 && _avatar.GetChild(0) is DirectionalSprite { Texture: not null }
            && _entities.SmokeCharacterSprites() && SmokeSpriteDirections();
        GD.Print($"SMOKE-SPRITES ok={spritesOk} characters={charactersOk}");
        GetTree().Quit(_session.Connected && _world.ChunkCount > 0 && ack.Contains("Applied") && _smokeZoom == true
            && _smokeCamera && _smokeMovement && spritesOk && charactersOk && peopleOk && controlsOk && buildMenuOk ? 0 : 1);
        _smoke = double.MaxValue;
    }

    private static bool SmokeSpriteDirections() =>
        DirectionalSprite.SelectView(Vector3.Back, Vector3.Back) == SpriteView.Front &&
        DirectionalSprite.SelectView(Vector3.Forward, Vector3.Back) == SpriteView.Back &&
        DirectionalSprite.SelectView(Vector3.Left, Vector3.Back) == SpriteView.Side &&
        DirectionalSprite.SelectView(Vector3.Right, Vector3.Back) == SpriteView.Side &&
        Peoples.All.All(people => System.Enum.GetValues<SpriteView>().All(view => Figures.Portrait(people, 0, view) != null));

    private bool SmokeControls()
    {
        var attack = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true };
        var use = new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true };
        _hud.ToggleInventory();
        var inventoryOpened = _hud.BlocksInput;
        _hud.ToggleMenu();
        var inventoryClosed = !_hud.BlocksInput;
        _hud.ToggleMenu();
        var menuOpened = _hud.BlocksInput;
        _hud.ToggleMenu();
        return attack.IsActionPressed("remove_block") && use.IsActionPressed("place_block")
            && inventoryOpened && inventoryClosed && menuOpened && !_hud.BlocksInput;
    }

    private bool SmokeMovement()
    {
        Input.ActionPress("jump");
        Walk(0.08f);
        Input.ActionRelease("jump");
        var jumped = _jumpOffset > 0;
        _jumpTime = _jumpOffset = 0;
        Input.ActionPress("kneel");
        Walk(0.08f);
        Input.ActionRelease("kneel");
        var kneeled = _kneeling && _rig.EyeHeight < 1.3f;
        _kneeling = false;
        var before = _pos;
        Input.ActionPress("move_forward");
        Input.ActionPress("slide");
        Walk(0.02f);
        Input.ActionRelease("slide");
        Input.ActionRelease("move_forward");
        var slid = _slideTime > 0 && _pos.DistanceTo(before) > 0.1f;
        _slideTime = 0;
        return jumped && kneeled && slid;
    }

    private bool SmokeCamera()
    {
        var camera = GetViewport().GetCamera3D();
        if (_rig.FirstPerson || camera?.Projection != Camera3D.ProjectionType.Orthogonal) return false;
        var overviewZoom = SmokeZoom();
        PressCameraKey(Key.F5);
        var ego = _rig.FirstPerson && camera.Projection == Camera3D.ProjectionType.Perspective &&
            Mathf.IsEqualApprox(_rig.EyePosition.DistanceTo(_rig.Target), 1.65f);
        var egoZoom = SmokeZoom();

        var startingYaw = _rig.Yaw;
        Input.ParseInputEvent(new InputEventMouseMotion { ScreenRelative = new Vector2(40, 0) });
        Input.FlushBufferedEvents();
        _rig.UpdatePose();
        var turned = _rig.Yaw < startingYaw;

        PressCameraKey(Key.F3);
        var backToOverview = !_rig.FirstPerson && camera.Projection == Camera3D.ProjectionType.Orthogonal;
        return ego && backToOverview && turned && overviewZoom && egoZoom && camera.Projection == Camera3D.ProjectionType.Orthogonal;
    }

    private static void PressCameraKey(Key key)
    {
        Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = key, Pressed = true });
        Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = key, Pressed = false });
        Input.FlushBufferedEvents();
    }

    private bool SmokeZoom()
    {
        var before = _rig.ZoomSize;
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp, Pressed = true, Factor = 1, AltPressed = true });
        Input.FlushBufferedEvents();
        var closer = _rig.ZoomSize;
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.WheelDown, Pressed = true, Factor = 1, AltPressed = true });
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
