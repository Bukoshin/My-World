using Godot;

namespace S1Viewer;

/// <summary>
/// Two of the camera modes from D-011: isometric 2.5D (orthographic, 90° rotation steps, zoom)
/// and first person (free flight, for view-distance measurements). VR modes follow in S6.
/// </summary>
public partial class CameraRig : Node3D
{
    public enum Mode { Isometric, FirstPerson }

    private const float IsoPitchDeg = 35.264f; // true isometric angle
    private const float IsoDistance = 300f;

    private Camera3D _camera = null!;
    private Vector3 _target = new(0, 48, 0);
    private int _yawStep;            // 0..3, each 90°
    private float _yawDeg = 45f;     // smoothed
    private float _isoSize = 60f;    // orthographic view height in metres
    private Vector3 _egoPos;
    private float _egoYaw, _egoPitch;
    private Vector2 _lastMouse;
    private double _mouseActiveFor;

    public Mode Current { get; private set; } = Mode.Isometric;

    /// <summary>Ego view distance in metres, set from the command line for measurements.</summary>
    public float ViewDistance { get; set; } = 256f;

    public override void _Ready()
    {
        _camera = GetNode<Camera3D>("Camera3D");
        ApplyMode();
    }

    public void SetMode(Mode mode)
    {
        if (mode == Current) return;
        if (mode == Mode.FirstPerson)
        {
            _egoPos = _camera.GlobalPosition.Lerp(_target, 0.9f) + new Vector3(0, 8, 0);
            _egoYaw = Mathf.DegToRad(_yawDeg + 180f);
            _egoPitch = -0.3f;
        }
        Current = mode;
        ApplyMode();
    }

    private void ApplyMode()
    {
        if (Current == Mode.Isometric)
        {
            _camera.Projection = Camera3D.ProjectionType.Orthogonal;
            _camera.Far = IsoDistance * 2f;
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
        else
        {
            _camera.Projection = Camera3D.ProjectionType.Perspective;
            _camera.Fov = 75f;
            _camera.Far = ViewDistance;
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("toggle_camera"))
            SetMode(Current == Mode.Isometric ? Mode.FirstPerson : Mode.Isometric);
        if (e.IsActionPressed("release_mouse")) Input.MouseMode = Input.MouseModeEnum.Visible;

        if (Current == Mode.Isometric)
        {
            if (e.IsActionPressed("rotate_left")) _yawStep = (_yawStep + 3) % 4;
            if (e.IsActionPressed("rotate_right")) _yawStep = (_yawStep + 1) % 4;
            if (e is InputEventMouseMotion) _mouseActiveFor = 2.0;
        }
        else if (e is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            _egoYaw -= motion.Relative.X * 0.003f;
            _egoPitch = Mathf.Clamp(_egoPitch - motion.Relative.Y * 0.003f, -1.5f, 1.5f);
        }
    }

    public override void _Process(double delta)
    {
        var dt = (float)delta;
        _mouseActiveFor -= delta;
        var move = Input.GetVector("move_left", "move_right", "move_forward", "move_back");

        if (Current == Mode.Isometric)
        {
            var targetYaw = 45f + _yawStep * 90f;
            _yawDeg = Mathf.RadToDeg(Mathf.LerpAngle(Mathf.DegToRad(_yawDeg), Mathf.DegToRad(targetYaw), 1f - Mathf.Exp(-12f * dt)));
            _isoSize = Mathf.Clamp(_isoSize * (1f + (Input.GetActionStrength("zoom_out") - Input.GetActionStrength("zoom_in")) * 2f * dt), 16f, 200f);

            var basis = Basis.FromEuler(new Vector3(0, Mathf.DegToRad(_yawDeg), 0));
            _target += basis * new Vector3(move.X, 0, move.Y) * _isoSize * 0.8f * dt;

            var offset = Basis.FromEuler(new Vector3(-Mathf.DegToRad(IsoPitchDeg), Mathf.DegToRad(_yawDeg), 0)) * new Vector3(0, 0, IsoDistance);
            _camera.GlobalPosition = _target + offset;
            _camera.LookAt(_target, Vector3.Up);
            _camera.Size = _isoSize;
        }
        else
        {
            var look = Input.GetVector("look_left", "look_right", "look_up", "look_down");
            _egoYaw -= look.X * 2.5f * dt;
            _egoPitch = Mathf.Clamp(_egoPitch - look.Y * 2.0f * dt, -1.5f, 1.5f);
            var basis = Basis.FromEuler(new Vector3(_egoPitch, _egoYaw, 0));
            var vertical = Input.GetActionStrength("fly_up") - Input.GetActionStrength("fly_down");
            _egoPos += (basis * new Vector3(move.X, 0, move.Y) + Vector3.Up * vertical) * 15f * dt;
            _camera.GlobalTransform = new Transform3D(basis, _egoPos);
        }
    }

    /// <summary>Pick ray: mouse position while the mouse is in use in 2.5D, otherwise screen centre (gamepad, ego).</summary>
    public (Vector3 origin, Vector3 direction) PickRay()
    {
        var viewport = GetViewport();
        var point = Current == Mode.Isometric && _mouseActiveFor > 0
            ? viewport.GetMousePosition()
            : viewport.GetVisibleRect().Size / 2;
        return (_camera.ProjectRayOrigin(point), _camera.ProjectRayNormal(point));
    }

    public Vector3 Focus => Current == Mode.Isometric ? _target : _egoPos;
}
