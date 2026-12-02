using System;
using Godot;

namespace UnwrittenRealms.Client;

public enum SpriteView { Front, Side, Back }

/// <summary>Camera-facing drawing with a persistent world-space heading.</summary>
public partial class DirectionalSprite : Sprite3D
{
    private Vector3 _heading = Vector3.Back;
    private SpriteView? _view;
    private float _stepPhase;
    private Vector2? _restOffset;
    public Func<SpriteView, Texture2D> Artwork { get; set; } = null!;

    public void Face(Camera3D camera, Vector3 movement)
    {
        movement.Y = 0;
        if (movement.LengthSquared() > 0.0004f) _heading = movement.Normalized();

        var towardCamera = camera.Projection == Camera3D.ProjectionType.Orthogonal
            ? camera.GlobalBasis.Z : camera.GlobalPosition - GlobalPosition;
        towardCamera.Y = 0;
        var view = SelectView(_heading, towardCamera.Normalized());
        if (view != _view)
        {
            Texture = Artwork(view);
            _view = view;
        }

        // All side drawings face left before mirroring.
        FlipH = view == SpriteView.Side && _heading.Dot(camera.GlobalBasis.X) > 0;
    }

    public void AnimateWalk(float distance, float dt)
    {
        _restOffset ??= Offset;
        if (distance > 0.0004f) _stepPhase += distance * 10f;
        else _stepPhase = 0;
        var bounce = Mathf.Abs(Mathf.Sin(_stepPhase)) * 2f;
        Offset = Offset.Lerp(_restOffset.Value + Vector2.Up * -bounce, 1f - Mathf.Exp(-20f * dt));
    }

    internal static SpriteView SelectView(Vector3 heading, Vector3 towardCamera)
    {
        var alignment = heading.Dot(towardCamera);
        return alignment > 0.7071f ? SpriteView.Front : alignment < -0.7071f ? SpriteView.Back : SpriteView.Side;
    }

    internal static Texture2D Draw(string svg)
    {
        using var image = new Image();
        if (image.LoadSvgFromString(svg) != Error.Ok)
            throw new InvalidOperationException("Could not load directional sprite artwork.");
        return ImageTexture.CreateFromImage(image);
    }
}
