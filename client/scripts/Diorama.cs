using System;
using Godot;
using World.Core.Voxel;

namespace UnwrittenRealms.Client;

/// <summary>One VR hand as the diorama needs it: pose in room space, grip, trigger, stick, two buttons.</summary>
public interface IHand
{
    Transform3D Pose { get; }
    float Grip { get; }
    float Trigger { get; }
    Vector2 Stick { get; }
    bool A { get; }
    bool B { get; }
}

/// <summary>An OpenXR controller with Godot's default action map (works with SteamVR and other runtimes).</summary>
public sealed class XrHand(XRController3D controller) : IHand
{
    public Transform3D Pose => controller.GlobalTransform;
    public float Grip => controller.GetFloat("grip");
    public float Trigger => controller.GetFloat("trigger");
    public Vector2 Stick => controller.GetVector2("primary");
    public bool A => controller.IsButtonPressed("ax_button");
    public bool B => controller.IsButtonPressed("by_button");
}

/// <summary>Scripted hand for the smoke test without a headset (--xr-sim).</summary>
public sealed class SimHand : IHand
{
    public Transform3D Pose { get; set; } = Transform3D.Identity;
    public float Grip { get; set; }
    public float Trigger { get; set; }
    public Vector2 Stick { get; set; }
    public bool A { get; set; }
    public bool B { get; set; }
}

/// <summary>
/// VR diorama (D-011, second camera mode): the same world nodes as the 2.5D view, shown as a
/// table model in front of the player. The table centre follows the own figure, like the 2.5D
/// camera does. Grip with one hand moves and turns the table; grip with both hands also scales
/// it. The right hand's ray picks blocks with the same voxel raycast as the mouse, converted into
/// world coordinates through the table transform, so edits go through the same server rules.
/// </summary>
public partial class Diorama : Node3D
{
    public const float MinScale = 1f / 300f;
    public const float MaxScale = 1f / 8f;

    private readonly Node3D _content;
    private readonly IHand _left, _right;
    private Node3D _table = null!;
    private MeshInstance3D _laser = null!;
    private Label3D _board = null!;
    private int _mode; // grip held: 1 left, 2 right, 3 both
    private Transform3D _grabLeft, _grabRight, _grabTable;

    /// <param name="content">World, figures and cursor in world coordinates; reparented under the table.</param>
    public Diorama(Node3D content, IHand left, IHand right)
    {
        _content = content;
        _left = left;
        _right = right;
    }

    /// <summary>World point shown at the table centre (the own figure).</summary>
    public Vector3 Focus { get; set; }

    /// <summary>Table pose in room space: position, yaw and uniform scale (1 world metre = Scale room metres).</summary>
    public Transform3D Table => _table.Transform;
    public float TableScale => _table.Transform.Basis.Scale.X;

    /// <summary>Yaw of the table seen from the head, so the stick walks the figure in the direction it points on the table.</summary>
    public float ViewYaw(Vector3 headForward)
    {
        var local = _table.GlobalBasis.Inverse() * headForward;
        return YawOf(local); // same convention as CameraRig.Yaw: the view looks along -Z turned by yaw
    }

    public string BoardText { set => _board.Text = value; }

    public override void _Ready()
    {
        _table = new Node3D { Transform = new Transform3D(Basis.Identity.Scaled(Vector3.One / 120f), new Vector3(0, 0.85f, -0.55f)) };
        AddChild(_table);
        _content.GetParent()?.RemoveChild(_content);
        _table.AddChild(_content);
        AddChild(new MeshInstance3D // table top under the model
        {
            Mesh = new CylinderMesh { TopRadius = 0.6f, BottomRadius = 0.6f, Height = 0.02f },
            Position = new Vector3(0, 0.8f, -0.55f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.35f, 0.25f, 0.18f) },
        });
        _laser = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.003f, 0.003f, 1f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(1, 0.9f, 0.3f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
        };
        AddChild(_laser);
        _board = new Label3D { Position = new Vector3(0, 1.45f, -1.1f), PixelSize = 0.0012f, FontSize = 28, Width = 900, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        AddChild(_board);
    }

    public override void _Process(double delta)
    {
        Grab();
        // Keep the figure at the table centre: content offset is the negative focus in world units.
        _content.Position = _content.Position.Lerp(-Focus, 1f - Mathf.Exp(-8f * (float)delta));
    }

    /// <summary>
    /// One hand: the table follows that hand's movement and yaw. Two hands: midpoint moves it,
    /// the line between the hands turns it, the hand distance scales it. The table stays level.
    /// Every change of the grip combination starts a new gesture from the current poses.
    /// </summary>
    private void Grab()
    {
        var mode = (_left.Grip > 0.6f ? 1 : 0) | (_right.Grip > 0.6f ? 2 : 0);
        if (mode != _mode) (_mode, _grabLeft, _grabRight, _grabTable) = (mode, _left.Pose, _right.Pose, _table.Transform);
        if (mode == 3)
        {
            Vector3 a0 = _grabLeft.Origin, b0 = _grabRight.Origin, a1 = _left.Pose.Origin, b1 = _right.Pose.Origin;
            var scale = Mathf.Clamp((b1 - a1).Length() / Mathf.Max((b0 - a0).Length(), 0.01f) * _grabTable.Basis.Scale.X, MinScale, MaxScale);
            Apply((a0 + b0) / 2, (a1 + b1) / 2, YawOf(b1 - a1) - YawOf(b0 - a0), scale);
        }
        else if (mode != 0)
        {
            var (hand, start) = mode == 1 ? (_left, _grabLeft) : (_right, _grabRight);
            // Yaw from the hand's side axis: stays usable when the hand points down at the table.
            Apply(start.Origin, hand.Pose.Origin, YawOf(hand.Pose.Basis.X) - YawOf(start.Basis.X), _grabTable.Basis.Scale.X);
        }
    }

    /// <summary>Turns and scales the table around the grab point, then moves it with the hands.</summary>
    private void Apply(Vector3 pivotStart, Vector3 pivotNow, float yaw, float scale)
    {
        var turn = new Basis(Vector3.Up, yaw);
        var basis = (turn * _grabTable.Basis.Orthonormalized()).Scaled(Vector3.One * scale);
        var ratio = scale / _grabTable.Basis.Scale.X;
        var origin = pivotNow + turn * (_grabTable.Origin - pivotStart) * ratio;
        _table.Transform = new Transform3D(basis, origin);
    }

    private static float YawOf(Vector3 v) => Mathf.Atan2(-v.X, -v.Z);

    /// <summary>The right hand's ray in world coordinates, and the block it hits (same raycast as the mouse).</summary>
    public VoxelHit? Pick(IBlockReader world, int cutY)
    {
        var pose = _right.Pose;
        var toWorld = _content.GlobalTransform.AffineInverse();
        var o = toWorld * pose.Origin;
        var d = (toWorld.Basis * -pose.Basis.Z).Normalized();
        var hit = VoxelRaycast.Cast(world, o.X, o.Y, o.Z, d.X, d.Y, d.Z, 400, cutY);

        var length = 1.5f;
        if (hit is { } h)
            length = (_content.GlobalTransform * new Vector3(h.Block.X + 0.5f, h.Block.Y + 0.5f, h.Block.Z + 0.5f) - pose.Origin).Length();
        _laser.GlobalTransform = new Transform3D(pose.Basis.Orthonormalized().Scaled(new Vector3(1, 1, Math.Max(length, 0.01f))), pose.Origin - pose.Basis.Orthonormalized().Z * length / 2);
        return hit;
    }

    /// <summary>A world point in room coordinates (for the smoke test: where to point the hand).</summary>
    public Vector3 ToRoom(Vector3 world) => _content.GlobalTransform * world;
}
