using Godot;

namespace UnwrittenRealms.Client;

/// <summary>
/// Fixed foveated rendering without VR (D-013, from S1): Variable Rate Shading with a density texture,
/// full rate in the centre, coarser towards the edges. Godot ignores it on GPUs without VRS.
/// </summary>
public static class Foveation
{
    private static readonly Color Rate1x1 = Color.Color8(0, 0, 0);
    private static readonly Color Rate2x2 = Color.Color8(85, 85, 0);
    private static readonly Color Rate4x4 = Color.Color8(170, 170, 0);

    public static void Apply(Viewport viewport, bool enabled)
    {
        if (!enabled) { viewport.VrsMode = Viewport.VrsModeEnum.Disabled; return; }
        var image = Image.CreateEmpty(64, 36, false, Image.Format.Rgb8); // exact colours, no compression
        for (var y = 0; y < 36; y++)
        for (var x = 0; x < 64; x++)
        {
            var nx = (x + 0.5f) / 64 * 2f - 1f;
            var ny = (y + 0.5f) / 36 * 2f - 1f;
            var r = Mathf.Sqrt(nx * nx + ny * ny);
            image.SetPixel(x, y, r < 0.45f ? Rate1x1 : r < 0.8f ? Rate2x2 : Rate4x4);
        }
        viewport.VrsTexture = ImageTexture.CreateFromImage(image);
        viewport.VrsUpdateMode = Viewport.VrsUpdateModeEnum.Once;
        viewport.VrsMode = Viewport.VrsModeEnum.Texture;
    }
}
