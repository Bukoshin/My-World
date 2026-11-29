using Godot;

namespace UnwrittenRealms.Client;

/// <summary>
/// Isometric 2.5D camera (D-011, first mode of the slice): orthographic, follows the player,
/// rotates in 90° steps, zooms. The VR diorama will reuse this logic as a table model.
/// </summary>
public partial class CameraRig : Node3D
{
    private const float IsoPitchDeg = 35.264f;
    private const float IsoDistance = 200f;

    private Camera3D _camera = null!;
    private int _yawStep;
    private float _yawDeg = 45f;
    private float _size = 48f;
    private double _mouseActiveFor;

    public Vector3 Target { get; set; } = new(440, 26, 500);

    /// <summary>Current yaw in radians, so movement input can be camera-relative.</summary>
    public float Yaw => Mathf.DegToRad(_yawDeg);

    public bool MouseActive => _mouseActiveFor > 0;
    internal float ZoomSize => _size;

    public override void _Ready()
    {
        _camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Far = IsoDistance * 2f, Current = true };
        AddChild(_camera);
    }

    public override void _Input(InputEvent e)
    {
        if (e is not InputEventMouseButton wheel) return;
        var steps = wheel.Factor > 0 ? wheel.Factor : 1f;
        if (wheel.IsActionPressed("zoom_step_in")) ChangeZoom(Mathf.Pow(1.15f, -steps));
        if (wheel.IsActionPressed("zoom_step_out")) ChangeZoom(Mathf.Pow(1.15f, steps));
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("rotate_left")) _yawStep = (_yawStep + 3) % 4;
        if (e.IsActionPressed("rotate_right")) _yawStep = (_yawStep + 1) % 4;
        if (e is InputEventMouseMotion) _mouseActiveFor = 2.0;
    }

    public override void _Process(double delta)
    {
        var dt = (float)delta;
        _mouseActiveFor -= delta;
        var targetYaw = 45f + _yawStep * 90f;
        _yawDeg = Mathf.RadToDeg(Mathf.LerpAngle(Mathf.DegToRad(_yawDeg), Mathf.DegToRad(targetYaw), 1f - Mathf.Exp(-12f * dt)));
        var zoom = Input.GetActionStrength("zoom_out") - Input.GetActionStrength("zoom_in");
        ChangeZoom(Mathf.Exp(2f * zoom * dt));
        var offset = Basis.FromEuler(new Vector3(-Mathf.DegToRad(IsoPitchDeg), Yaw, 0)) * new Vector3(0, 0, IsoDistance);
        _camera.GlobalPosition = Target + offset;
        _camera.LookAt(Target, Vector3.Up);
        _camera.Size = _size;
    }

    private void ChangeZoom(float factor) => _size = Mathf.Clamp(_size * factor, 12f, 128f);

    public (Vector3 Origin, Vector3 Direction) RayThrough(Vector2 screenPoint) =>
        (_camera.ProjectRayOrigin(screenPoint), _camera.ProjectRayNormal(screenPoint));

    public Vector3 ViewDirection => -_camera.GlobalBasis.Z;
}
