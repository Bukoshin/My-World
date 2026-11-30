using Godot;

namespace UnwrittenRealms.Client;

/// <summary>First-person camera and optional orthographic overview, both following the same player.</summary>
public partial class CameraRig : Node3D
{
    private const float IsoPitchDeg = 35.264f;
    private const float IsoDistance = 200f;
    public float EyeHeight { get; set; } = 1.65f;
    private const float MouseSensitivity = 0.0025f;
    private const float StickSpeed = 2.6f;
    private const float PitchLimit = 1.52f;

    private Camera3D _camera = null!;
    private int _yawStep;
    private float _isoYaw = Mathf.Pi / 4;
    private float _egoYaw = -Mathf.Pi / 2;
    private float _egoPitch;
    private float _size = 48f;
    private float _fov = 75f;
    private double _mouseActiveFor;
    private bool _pointerReleased;
    private bool _captureClick;
    private bool _dialogOpen;

    public Vector3 Target { get; set; } = new(440, 26, 500);
    public bool FirstPerson { get; private set; } = true;
    public float Yaw => FirstPerson ? _egoYaw : _isoYaw;
    public bool MouseActive => _mouseActiveFor > 0;
    public bool PointerReleased => FirstPerson && _pointerReleased;
    internal float ZoomSize => FirstPerson ? _fov : _size;

    public override void _Ready()
    {
        _camera = new Camera3D { Near = 0.05f, Far = IsoDistance * 2f, Current = true };
        AddChild(_camera);
        UpdateProjection();
        UpdatePose();
        UpdateMouseMode();
    }

    public void SetFirstPerson(bool enabled)
    {
        FirstPerson = enabled;
        _pointerReleased = false;
        UpdateProjection();
        UpdatePose();
        UpdateMouseMode();
    }

    public void SetDialogOpen(bool enabled)
    {
        if (_dialogOpen == enabled) return;
        _dialogOpen = enabled;
        UpdateMouseMode();
    }

    public bool TakeCaptureClick()
    {
        var captured = _captureClick;
        _captureClick = false;
        return captured;
    }

    public override void _Input(InputEvent e)
    {
        if (_dialogOpen) return;
        if (e.IsActionPressed("toggle_camera"))
        {
            SetFirstPerson(!FirstPerson);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (FirstPerson && e.IsActionPressed("release_pointer"))
        {
            _pointerReleased = !_pointerReleased;
            UpdateMouseMode();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (e is InputEventMouseMotion motion)
        {
            _mouseActiveFor = 2.0;
            if (FirstPerson && !_pointerReleased)
                Turn(motion.ScreenRelative * MouseSensitivity);
        }
        else if (e is InputEventMouseButton { Pressed: true } mouse)
        {
            if (FirstPerson && _pointerReleased && mouse.ButtonIndex == MouseButton.Left)
            {
                _pointerReleased = false;
                _captureClick = true;
                UpdateMouseMode();
                GetViewport().SetInputAsHandled();
                return;
            }

            if (PointerReleased) return;
            var steps = mouse.Factor > 0 ? mouse.Factor : 1f;
            if (mouse.IsActionPressed("zoom_step_in")) ChangeZoom(Mathf.Pow(1.15f, -steps));
            if (mouse.IsActionPressed("zoom_step_out")) ChangeZoom(Mathf.Pow(1.15f, steps));
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (FirstPerson || _dialogOpen) return;
        if (e.IsActionPressed("rotate_left")) _yawStep = (_yawStep + 3) % 4;
        if (e.IsActionPressed("rotate_right")) _yawStep = (_yawStep + 1) % 4;
    }

    public override void _Process(double delta)
    {
        var dt = (float)delta;
        _mouseActiveFor -= delta;
        if (!_dialogOpen && !PointerReleased)
        {
            if (FirstPerson)
            {
                var stick = Input.GetVector("look_left", "look_right", "look_up", "look_down");
                if (stick.LengthSquared() > 0) _mouseActiveFor = 0;
                Turn(stick * (StickSpeed * dt));
            }
            else
            {
                var target = Mathf.Pi / 4 + _yawStep * Mathf.Pi / 2;
                _isoYaw = Mathf.LerpAngle(_isoYaw, target, 1f - Mathf.Exp(-12f * dt));
            }
            var zoom = Input.GetActionStrength("zoom_out") - Input.GetActionStrength("zoom_in");
            ChangeZoom(Mathf.Exp(2f * zoom * dt));
        }
        UpdatePose();
    }

    private void Turn(Vector2 amount)
    {
        _egoYaw = Mathf.Wrap(_egoYaw - amount.X, -Mathf.Pi, Mathf.Pi);
        _egoPitch = Mathf.Clamp(_egoPitch - amount.Y, -PitchLimit, PitchLimit);
    }

    private void ChangeZoom(float factor)
    {
        if (FirstPerson) _fov = Mathf.Clamp(_fov * factor, 45f, 100f);
        else _size = Mathf.Clamp(_size * factor, 12f, 128f);
    }

    private void UpdateProjection()
    {
        _camera.Projection = FirstPerson ? Camera3D.ProjectionType.Perspective : Camera3D.ProjectionType.Orthogonal;
    }

    public void UpdatePose()
    {
        if (FirstPerson)
        {
            _camera.GlobalPosition = Target + Vector3.Up * EyeHeight;
            _camera.GlobalRotation = new Vector3(_egoPitch, _egoYaw, 0);
            _camera.Fov = _fov;
            return;
        }
        var offset = Basis.FromEuler(new Vector3(-Mathf.DegToRad(IsoPitchDeg), _isoYaw, 0)) * new Vector3(0, 0, IsoDistance);
        _camera.GlobalPosition = Target + offset;
        _camera.LookAt(Target, Vector3.Up);
        _camera.Size = _size;
    }

    private void UpdateMouseMode()
    {
        if (DisplayServer.GetName() == "headless") return;
        Input.MouseMode = FirstPerson && !_dialogOpen && !_pointerReleased
            ? Input.MouseModeEnum.Captured : Input.MouseModeEnum.Visible;
    }

    public (Vector3 Origin, Vector3 Direction) RayThrough(Vector2 screenPoint) =>
        (_camera.ProjectRayOrigin(screenPoint), _camera.ProjectRayNormal(screenPoint));

    public Vector3 ViewDirection => -_camera.GlobalBasis.Z;
    public Vector3 EyePosition => _camera.GlobalPosition;
}
