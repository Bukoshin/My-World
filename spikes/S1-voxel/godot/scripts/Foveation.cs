using Godot;

namespace S1Viewer;

/// <summary>
/// Fixed foveated rendering without VR (D-013): Variable Rate Shading with a density texture,
/// full shading rate in the centre, coarser towards the edges. Ignored by Godot if the GPU lacks VRS.
/// In VR, OpenXR foveation (fixed or eye-tracked) replaces this; that is part of S6.
/// </summary>
public static class Foveation
{
    // Colours from the Godot 4.7 Viewport.VrsTexture documentation.
    private static readonly Color Rate1x1 = Color.Color8(0, 0, 0);
    private static readonly Color Rate2x2 = Color.Color8(85, 85, 0);
    private static readonly Color Rate4x4 = Color.Color8(170, 170, 0);

    public static void Apply(Viewport viewport, bool enabled)
    {
        if (!enabled)
        {
            viewport.VrsMode = Viewport.VrsModeEnum.Disabled;
            return;
        }

        viewport.VrsTexture = BuildTexture(64, 36, inner: 0.45f, outer: 0.8f);
        viewport.VrsUpdateMode = Viewport.VrsUpdateModeEnum.Once;
        viewport.VrsMode = Viewport.VrsModeEnum.Texture;
    }

    /// <summary>Elliptic zones in normalized screen space: inside "inner" full rate, up to "outer" 2×2, beyond 4×4.</summary>
    public static ImageTexture BuildTexture(int width, int height, float inner, float outer)
    {
        // Uncompressed RGB8: VRS needs exact colours, lossy compression would break the mapping.
        var image = Image.CreateEmpty(width, height, false, Image.Format.Rgb8);
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var nx = (x + 0.5f) / width * 2f - 1f;
            var ny = (y + 0.5f) / height * 2f - 1f;
            var r = Mathf.Sqrt(nx * nx + ny * ny);
            image.SetPixel(x, y, r < inner ? Rate1x1 : r < outer ? Rate2x2 : Rate4x4);
        }
        return ImageTexture.CreateFromImage(image);
    }
}
