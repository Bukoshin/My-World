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
/// Command line (after "--"): --server=HOST[:PORT] | --local, --id=N, --name=TEXT, --smoke=N,
/// --xr (VR diorama, start Godot with --xr-mode on), --xr-sim (diorama with scripted hands, no headset).
/// </summary>
public partial class Main : Node3D
{
    public const float WalkSpeed = 5f; // m/s, server allows up to 8

    private ClientSession _session = null!;
    private LocalServer? _local;
    private WorldView _world = null!;
    private Entities _entities = null!;
    private CameraRig? _rig;
    private Node3D _content = null!;
    private Diorama? _diorama;
    private SimHand? _simLeft, _simRight;
    private IHand? _left, _right;
    private Node3D? _head;
    private OpenXRInterface? _xr;
    private (bool Trigger, bool A, bool B, bool X) _was;
    private int _xrStep, _xrFrame;
    private Transform3D _xrBefore;
    private BlockPos _xrTarget;
    private string _xrResult = "";
    private int _lastEdit, _xrTry;
    private Hud _hud = null!;
    private MeshInstance3D _avatar = null!;
    private MeshInstance3D _cursor = null!;
    private Vector3 _pos;
    private Vector2 _facing = new(1, 0);
    private bool _placed;
    private int _selected;
    private bool _foveation = true;
    private double _sendTimer;
    private double _smoke = -1;
    private int _smokeEdit;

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
        if (args.Contains("--local")) _local = new LocalServer(ProjectSettings.GlobalizePath("user://welt.db"), port);

        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-55, -30, 0), ShadowEnabled = true });
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.62f, 0.76f, 0.9f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.55f, 0.55f, 0.6f),
            },
        });

        // Everything in world coordinates lives under one node: identity in 2.5D, the table model in VR.
        _content = new Node3D();
        AddChild(_content);
        _world = new WorldView();
        _entities = new Entities();
        _hud = new Hud();
        _content.AddChild(_world);
        _content.AddChild(_entities);
        AddChild(_hud);
        _avatar = new MeshInstance3D
        {
            Mesh = new CapsuleMesh { Radius = 0.3f, Height = 1.7f },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.45f, 0.15f) },
        };
        _content.AddChild(_avatar);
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
        _content.AddChild(_cursor);
        if (args.Contains("--xr-sim")) StartSimXr();
        else if (args.Contains("--xr") && !StartXr()) GD.PrintErr("OpenXR nicht verfügbar (Godot mit --xr-mode on starten?), weiter im 2,5D-Modus.");
        if (_diorama == null) AddChild(_rig = new CameraRig());

        _session = new ClientSession(host, port, id, name);
        _world.Attach(_session);
        _entities.Attach(_session);
        _hud.Question += q => { if (_entities.NearestNpc(_pos, 6) is { } npc) _session.Ask(npc, q); };
        ApplyFoveation();
    }

    /// <summary>Real headset: OpenXR as the main viewport, controllers with the default action map.</summary>
    private bool StartXr()
    {
        _xr = XRServer.FindInterface("OpenXR") as OpenXRInterface;
        if (_xr == null || (!_xr.IsInitialized() && !_xr.Initialize())) { _xr = null; return false; }
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled); // the headset sets the pace (90 Hz target)
        GetViewport().UseXR = true;
        var origin = new XROrigin3D();
        AddChild(origin);
        var camera = new XRCamera3D();
        origin.AddChild(camera);
        var left = new XRController3D { Tracker = "left_hand", Pose = "aim" };
        var right = new XRController3D { Tracker = "right_hand", Pose = "aim" };
        origin.AddChild(left);
        origin.AddChild(right);
        foreach (var c in new[] { left, right })
            c.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.04f, 0.04f, 0.12f) } });
        (_head, _left, _right) = (camera, new XrHand(left), new XrHand(right));
        AddChild(_diorama = new Diorama(_content, _left, _right));
        return true;
    }

    /// <summary>Without a headset: a fixed head camera and scripted hands, for the headless smoke test.</summary>
    private void StartSimXr()
    {
        var camera = new Camera3D { Position = new Vector3(0, 1.6f, 0.2f), Current = true, Fov = 90 };
        AddChild(camera);
        camera.LookAt(new Vector3(0, 0.85f, -0.55f), Vector3.Up);
        (_simLeft, _simRight) = (new SimHand(), new SimHand());
        (_head, _left, _right) = (camera, _simLeft, _simRight);
        AddChild(_diorama = new Diorama(_content, _left, _right));
    }

    private void ApplyFoveation()
    {
        if (_xr != null) { _xr.FoveationLevel = _foveation ? 3 : 0; _xr.FoveationDynamic = _foveation; } // OpenXR foveation (D-013)
        else Foveation.Apply(GetViewport(), _foveation);
    }

    public override void _Process(double delta)
    {
        _session.Poll();
        if (_session.Connected && !_placed && _session.Chunks.Count > 0)
        {
            _pos = new Vector3(_session.X, 0, _session.Z); // the server's spawn or last position
            _placed = true;
        }
        if (_diorama != null) { ProcessDiorama(delta); return; }
        var rig = _rig!;
        if (_placed) Walk((float)delta, _hud.Typing ? Vector2.Zero : Input.GetVector("move_left", "move_right", "move_forward", "move_back"), rig.Yaw);
        if (_smoke >= 0) Smoke(delta);
        _avatar.Position = _pos + new Vector3(0, 0.85f, 0);
        rig.Target = _pos;
        _world.Focus = _pos;
        UpdateCursor(rig, out var hit);
        _hud.Show(_session, _world, Selected(), _entities.NearestNpc(_pos, 6), Engine.GetFramesPerSecond(), _foveation, _local != null);
        if (_hud.Typing) return;

        if (Input.IsActionJustPressed("remove_block") && hit is { } h && InReach(h.Block))
            _session.Edit(CommandKind.Mine, h.Block);
        if (Input.IsActionJustPressed("place_block") && hit is { } p && Selected() is { } block && InReach(p.PlaceTarget))
            _session.Edit(CommandKind.Place, p.PlaceTarget, block);
        if (Input.IsActionJustPressed("next_block")) _selected++;
        if (Input.IsActionJustPressed("talk") && _entities.NearestNpc(_pos, 6) != null) _hud.OpenQuestion(gamepad: Input.GetConnectedJoypads().Count > 0 && !rig.MouseActive);
        if (Input.IsActionJustPressed("cut_toggle")) _world.CutY = _world.CutY == GreedyMesher.NoCut ? (int)_pos.Y : GreedyMesher.NoCut;
        if (_world.CutY != GreedyMesher.NoCut && Input.IsActionJustPressed("cut_up")) _world.CutY++;
        if (_world.CutY != GreedyMesher.NoCut && Input.IsActionJustPressed("cut_down")) _world.CutY--;
        if (Input.IsActionJustPressed("toggle_foveation")) { _foveation = !_foveation; ApplyFoveation(); }
        if (Input.IsActionJustPressed("toggle_help")) _hud.ToggleHelp();
    }

    /// <summary>
    /// VR diorama: left stick walks the figure (relative to how the head sees the table), right
    /// trigger mines, A places, B selects the next block, X asks the nearest NPC. Grip gestures
    /// are handled by the diorama itself.
    /// </summary>
    private void ProcessDiorama(double delta)
    {
        var d = _diorama!;
        var stick = _left!.Stick;
        if (_placed) Walk((float)delta, new Vector2(stick.X, -stick.Y), d.ViewYaw(-_head!.GlobalBasis.Z));
        _avatar.Position = _pos + new Vector3(0, 0.85f, 0);
        d.Focus = _pos;
        _world.Focus = _pos;
        var hit = d.Pick(_session, _world.CutY);
        _cursor.Visible = hit != null;
        if (hit is { } c)
        {
            _cursor.Position = new Vector3(c.Block.X + 0.5f, c.Block.Y + 0.5f, c.Block.Z + 0.5f);
            ((StandardMaterial3D)_cursor.MaterialOverride).AlbedoColor = InReach(c.Block) ? new Color(1, 1, 0, 0.35f) : new Color(1, 0.2f, 0.2f, 0.3f);
        }
        _hud.Show(_session, _world, Selected(), _entities.NearestNpc(_pos, 6), Engine.GetFramesPerSecond(), _foveation, _local != null);
        d.BoardText = _hud.StatusText + "\n" + _hud.AnswerText;

        var now = (Trigger: _right!.Trigger > 0.7f, A: _right.A, B: _right.B, X: _left.A);
        if (now.Trigger && !_was.Trigger && hit is { } m && InReach(m.Block)) _lastEdit = _session.Edit(CommandKind.Mine, m.Block);
        if (now.A && !_was.A && hit is { } p && Selected() is { } block && InReach(p.PlaceTarget)) _session.Edit(CommandKind.Place, p.PlaceTarget, block);
        if (now.B && !_was.B) _selected++;
        if (now.X && !_was.X && _entities.NearestNpc(_pos, 6) is { } npc) _session.Ask(npc, Hud.DefaultQuestion);
        _was = now;
        if (_simLeft != null && _smoke >= 0) SmokeXr(delta);
    }

    /// <summary>Camera-relative walking with the server's rules: no water, no tree trunks, at most one block up or down per step.</summary>
    private void Walk(float dt, Vector2 input, float yaw)
    {
        if (input.LengthSquared() > 0.01f)
        {
            var dir = new Vector2(input.X, input.Y).Rotated(-yaw);
            _facing = dir.Normalized();
            var next = new Vector2(_pos.X, _pos.Z) + dir * WalkSpeed * dt;
            if (CanStand(next)) (_pos.X, _pos.Z) = (next.X, next.Y);
            else if (CanStand(new Vector2(next.X, _pos.Z))) _pos.X = next.X; // slide along obstacles
            else if (CanStand(new Vector2(_pos.X, next.Y))) _pos.Z = next.Y;
        }
        var h = Walkability.StandHeight(_session, Mathf.FloorToInt(_pos.X), Mathf.FloorToInt(_pos.Z));
        if (h != Walkability.NoGround) _pos.Y = Mathf.Lerp(_pos.Y, h, 1f - Mathf.Exp(-20f * dt));

        _sendTimer -= dt;
        if (_sendTimer <= 0) { _session.Move(_pos.X, _pos.Z); _sendTimer = 1.0 / GameServer.TickHz; }
    }

    private bool CanStand(Vector2 p)
    {
        int fromX = Mathf.FloorToInt(_pos.X), fromZ = Mathf.FloorToInt(_pos.Z);
        int x = Mathf.FloorToInt(p.X), z = Mathf.FloorToInt(p.Y);
        var to = Walkability.StandHeight(_session, x, z);
        if (to == Walkability.NoGround) return false;
        if (x == fromX && z == fromZ) return true;
        var from = Walkability.StandHeight(_session, fromX, fromZ);
        return from == Walkability.NoGround || Mathf.Abs(to - from) <= 1;
    }

    /// <summary>Mouse in use: block under the mouse. Gamepad: the block two metres in front of the player.</summary>
    private void UpdateCursor(CameraRig rig, out VoxelHit? hit)
    {
        Vector3 o, d;
        if (rig.MouseActive) (o, d) = rig.RayThrough(GetViewport().GetMousePosition());
        else
        {
            var front = new Vector3(_pos.X + _facing.X * 2f, _pos.Y + 0.5f, _pos.Z + _facing.Y * 2f);
            d = rig.ViewDirection;
            o = front - d * 40f;
        }
        hit = VoxelRaycast.Cast(_session, o.X, o.Y, o.Z, d.X, d.Y, d.Z, 300, _world.CutY);
        _cursor.Visible = hit != null;
        if (hit is not { } h) return;
        _cursor.Position = new Vector3(h.Block.X + 0.5f, h.Block.Y + 0.5f, h.Block.Z + 0.5f);
        ((StandardMaterial3D)_cursor.MaterialOverride).AlbedoColor = InReach(h.Block) ? new Color(1, 1, 0, 0.35f) : new Color(1, 0.2f, 0.2f, 0.3f);
    }

    private bool InReach(BlockPos b) =>
        EditRules.InReach(Mathf.FloorToInt(_pos.X), Mathf.RoundToInt(_pos.Y), Mathf.FloorToInt(_pos.Z), b);

    private ushort? Selected()
    {
        var items = _session.Inventory.Where(kv => kv.Value > 0 && EditRules.IsPlaceable(kv.Key)).Select(kv => kv.Key).OrderBy(b => b).ToList();
        return items.Count == 0 ? null : items[_selected % items.Count];
    }

    /// <summary>
    /// --smoke=N: automatic check without a person (also headless): after connecting it mines the block
    /// under a nearby column, waits for the ack, and after N seconds prints the state and quits.
    /// </summary>
    private void Smoke(double delta)
    {
        _smoke -= delta;
        if (_placed && _smokeEdit == 0 && _world.Pending == 0 && _world.ChunkCount > 0)
        {
            var x = Mathf.FloorToInt(_pos.X) + 2;
            var z = Mathf.FloorToInt(_pos.Z);
            var h = Walkability.StandHeight(_session, x, z);
            if (h != Walkability.NoGround) _smokeEdit = _session.Edit(CommandKind.Mine, new BlockPos(x, h - 2, z));
        }
        if (_smoke > 0) return;
        var ack = _smokeEdit > 0 && _session.Acks.TryGetValue(_smokeEdit, out var a) ? a.Flags.ToString() : "keins";
        GD.Print($"SMOKE connected={_session.Connected} chunks={_session.Chunks.Count} meshed={_world.ChunkCount} pending={_world.Pending} " +
                 $"npcs={_session.Npcs.Count} names={_session.Names.Count} ack={ack} inventory={_session.Inventory.Values.Sum()} pos={_pos} fps={Engine.GetFramesPerSecond()}");
        GetTree().Quit(_session.Connected && _world.ChunkCount > 0 && ack.Contains("Applied") ? 0 : 1);
        _smoke = double.MaxValue;
    }

    /// <summary>
    /// --xr-sim --smoke=N: scripted hands check the diorama without a headset. One hand moves the
    /// table 10 cm and turns it 30°, two hands spread from 40 to 60 cm (scale × 1.5), then the right
    /// hand points down at a block next to the figure and pulls the trigger; the mine must be
    /// acked by the server. Prints SMOKE-XR and quits with 0 only if every step matched.
    /// </summary>
    private void SmokeXr(double delta)
    {
        var d = _diorama!;
        var (l, r) = (_simLeft!, _simRight!);
        var t = Mathf.Clamp((++_xrFrame - 1) / 20f, 0f, 1f); // the gesture starts on frame 1 with t = 0
        _smoke -= delta;
        switch (_xrStep)
        {
            case 0 when _placed && _world.Pending == 0 && _world.ChunkCount > 0 && _xrFrame > 30:
                (_xrStep, _xrFrame, _xrBefore) = (1, 0, d.Table);
                r.Pose = new Transform3D(Basis.Identity, new Vector3(0.2f, 1.0f, -0.4f));
                r.Grip = 1;
                break;
            case 1: // one hand: move 10 cm to the right while turning 30° to the left
                r.Pose = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(30) * t), new Vector3(0.2f + 0.1f * t, 1.0f, -0.4f));
                if (_xrFrame < 25) break;
                r.Grip = 0;
                var moved = d.Table.Origin - _xrBefore.Origin;
                var turned = Mathf.RadToDeg(Mathf.Atan2(-d.Table.Basis.Z.X, -d.Table.Basis.Z.Z) - Mathf.Atan2(-_xrBefore.Basis.Z.X, -_xrBefore.Basis.Z.Z));
                // Turning around the hand also swings the table centre; check the gesture against the same math.
                var expected = new Vector3(0.3f, 1.0f, -0.4f) + new Basis(Vector3.Up, Mathf.DegToRad(30)) * (_xrBefore.Origin - new Vector3(0.2f, 1.0f, -0.4f)) - _xrBefore.Origin;
                _xrResult += $" grab={(moved.DistanceTo(expected) < 0.01f && Mathf.Abs(turned - 30) < 1 ? "ok" : $"FAIL({moved},{turned:F1})")}";
                (_xrStep, _xrFrame, _xrBefore) = (2, 0, d.Table);
                break;
            case 2: // two hands: spread from 40 to 60 cm around the table centre
                var c = d.Table.Origin + new Vector3(0, 0.15f, 0);
                var half = 0.2f + 0.1f * t;
                l.Pose = new Transform3D(Basis.Identity, c - new Vector3(half, 0, 0));
                r.Pose = new Transform3D(Basis.Identity, c + new Vector3(half, 0, 0));
                (l.Grip, r.Grip) = (1, 1);
                if (_xrFrame < 25) break;
                (l.Grip, r.Grip) = (0, 0);
                var ratio = d.TableScale / _xrBefore.Basis.Scale.X;
                _xrResult += $" scale={(Mathf.Abs(ratio - 1.5f) < 0.01f ? "ok" : $"FAIL({ratio:F3})")}";
                (_xrStep, _xrFrame) = (3, 0);
                break;
            case 3 when _xrFrame > 10: // point straight down at the ground two blocks beside the figure
                var (x, z, h) = new[] { (2, 0), (-2, 0), (0, 2), (0, -2), (3, 1), (-3, -1), (1, -3), (-1, 3) }
                    .Skip(_xrTry)
                    .Select(o => (X: Mathf.FloorToInt(_pos.X) + o.Item1, Z: Mathf.FloorToInt(_pos.Z) + o.Item2))
                    .Select(p => (p.X, p.Z, H: Walkability.StandHeight(_session, p.X, p.Z)))
                    .FirstOrDefault(p => p.H != Walkability.NoGround);
                if (h <= 0) { _xrResult += " ray=FAIL(no ground)"; (_xrStep, _smoke) = (5, 0); break; }
                _xrTarget = new BlockPos(x, h - 1, z);
                var target = d.ToRoom(new Vector3(x + 0.5f, h - 0.5f, z + 0.5f));
                r.Pose = new Transform3D(Basis.Identity, target + new Vector3(0, 0.3f, 0)).LookingAt(target, Vector3.Forward);
                (_xrStep, _xrFrame) = (4, 0);
                break;
            case 4 when _xrFrame > 2:
                var picked = d.Pick(_session, _world.CutY);
                _xrResult += $" ray={(picked?.Block == _xrTarget ? "ok" : $"FAIL({picked?.Block},{_xrTarget})")}";
                r.Trigger = 1;
                _lastEdit = 0;
                (_xrStep, _xrFrame) = (5, 0);
                break;
            case 5:
                r.Trigger = 0;
                if (_lastEdit > 0) _smokeEdit = _lastEdit;
                // Someone stands on that block (server says Occupied): same rules as for everyone, try another one.
                if (_smokeEdit > 0 && _session.Acks.TryGetValue(_smokeEdit, out var first) && first.Error == EditError.Occupied && _xrTry < 7)
                {
                    _xrResult = _xrResult.Replace(" ray=ok", "");
                    (_xrStep, _xrFrame, _smokeEdit, _xrTry) = (3, 0, 0, _xrTry + 1);
                }
                break;
        }
        if (_smoke > 0 && !(_xrStep == 5 && _smokeEdit > 0 && _session.Acks.ContainsKey(_smokeEdit))) return;
        var ack = _smokeEdit > 0 && _session.Acks.TryGetValue(_smokeEdit, out var a) ? $"{a.Flags}/{a.Error}" : "keins";
        var ok = _xrResult.Length > 0 && !_xrResult.Contains("FAIL") && _xrStep == 5 && ack.Contains("Applied") && _session.Chunks.ContainsKey(ChunkPos.FromWorld(_xrTarget.X, _xrTarget.Y, _xrTarget.Z)) && _session.GetBlock(_xrTarget.X, _xrTarget.Y, _xrTarget.Z) == Block.Air;
        GD.Print($"SMOKE-XR{_xrResult} ack={ack} target={_xrTarget} pos={_pos} step={_xrStep} scale=1/{1 / d.TableScale:F0} meshed={_world.ChunkCount} fps={Engine.GetFramesPerSecond()}");
        GetTree().Quit(ok ? 0 : 1);
        _smoke = double.MaxValue;
        _simLeft = null;
    }

    public override void _ExitTree()
    {
        _session.Dispose();
        _local?.Stop();
    }

    private static string Text(string[] args, string prefix, string fallback) =>
        args.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..] ?? fallback;

    private static double Number(string[] args, string prefix, double fallback) =>
        double.TryParse(Text(args, prefix, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;
}
