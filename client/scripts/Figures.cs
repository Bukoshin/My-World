using System.Collections.Generic;
using Godot;
using World.Core.Sim;

namespace UnwrittenRealms.Client;

/// <summary>Shared character illustrations for the selection screen and in-world sprites.</summary>
public static class Figures
{
    private static readonly Dictionary<(People, byte, SpriteView), Texture2D> Textures = new();
    private static readonly (Color Skin, Color Cloth)[] Palettes =
    [
        (new Color("#e6bc95"), new Color("#be6450")),
        (new Color("#bb8969"), new Color("#617da5")),
        (new Color("#876043"), new Color("#6a955d")),
        (new Color("#f0d7c0"), new Color("#9571a2")),
    ];

    public static string FigureName(People people, byte look) => $"Figur_{people}_{look}";

    public static DirectionalSprite Build(People people, byte look)
    {
        var texture = Portrait(people, look);
        return new DirectionalSprite
        {
            Name = FigureName(people, look),
            Texture = texture,
            Artwork = view => Portrait(people, look, view),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            AlphaCut = SpriteBase3D.AlphaCutMode.Discard,
            PixelSize = Peoples.Height(people) / 82f,
            Offset = new Vector2(0, 44),
        };
    }

    public static Texture2D Portrait(People people, byte look, SpriteView view = SpriteView.Front)
    {
        var key = (people, look, view);
        if (Textures.TryGetValue(key, out var cached)) return cached;

        var (skin, cloth) = Palettes[look % Palettes.Length];
        skin = people switch
        {
            People.Orc => skin.Lerp(new Color("#6d9856"), 0.75f),
            People.Catfolk => skin.Lerp(new Color("#d29961"), 0.45f),
            _ => skin,
        };
        var skinColor = "#" + skin.ToHtml(false);
        var shadow = "#" + cloth.Darkened(0.30f).ToHtml(false);
        var fabric = "#" + cloth.ToHtml(false);
        var fabricLight = "#" + cloth.Lightened(0.20f).ToHtml(false);
        var broad = people is People.Dwarf or People.Orc ? 3 : 0;
        var shoulders = 27 - broad;
        var head = view == SpriteView.Side
            ? "M32 24l5-5h10l5 6-1 12-6 5H36l-3-4-1-4-4-2 4-4z"
            : "M31 24l5-5h8l5 5v10l-3 6-6 3-6-3-3-6z";
        var features = (people, view) switch
        {
            (People.Catfolk, SpriteView.Side) => $"<path fill='{skinColor}' d='m38 24 1-13 9 10 5 4zm10 54q15 0 16-14l4 1q-2 20-20 18z'/>",
            (People.Catfolk, _) => $"<path fill='{skinColor}' d='m31 28-2-15 9 9h4l9-9-2 15z'/>",
            (People.Elf, SpriteView.Side) => $"<path fill='{skinColor}' d='m43 32 13-7-7 11z'/>",
            (People.Elf, _) => $"<path fill='{skinColor}' d='m33 31-9-6 4 9 5 2zm14 0 9-6-4 9-5 2z'/>",
            _ => "",
        };

        var body = view == SpriteView.Side ? $"""
            <path fill="#433939" d="M37 67h12l-2 13 3 12H39l-2-14-6 14H20l1-5 7-3z"/>
            <path fill="{fabric}" d="M36 42h10l7 6-2 14 2 9H33l2-12-3-11z"/>
            <path fill="{shadow}" d="m43 46 7 3 1 10-6 11-5-3 5-10z"/>
            <path fill="{skinColor}" d="m44 65 4 2-1 6-4 2-3-3z"/>
            <path fill="#92724d" d="m34 64 12 1-1 4-11-1z"/>
            """ : $"""
            <path fill="#433939" d="M30 66h20l-1 21 3 5H42l-2-17-2 17H28l3-5z"/>
            <path fill="{shadow}" d="M{shoulders} 47l5-4h16l{32 - shoulders} 4 4 18-6 2-4-12H29l-4 12-6-2z"/>
            <path fill="{skinColor}" d="m21 64 5 1-1 8-4 1-2-4zm33 1 5-1 2 6-2 4-4-1z"/>
            <path fill="{fabric}" d="m32 43 4-2 4 4 4-4 4 2 2 12-2 9 3 7H29l3-7-2-9z"/>
            <path fill="#92724d" d="M31 63h18v5H31z"/>
            {(view == SpriteView.Front ? "<path fill='#d4b379' d='M38 63h5v5h-5z'/>" :
                "<path fill='#554635' d='m35 45 4 1 7 17-3 2z'/>")}
            """;

        var hair = look switch { 1 => "#533c32", 2 => "#2e2728", 3 => "#8b6045", _ => "#493632" };
        var face = view switch
        {
            SpriteView.Back => $"<path fill='{hair}' d='{head}'/>",
            SpriteView.Side => $"""
                <path fill="{skinColor}" d="{head}"/>
                <path fill="{hair}" d="m31 27 1-7 5-3h10l5 5v12l-5 4-1-10-6-4h-5z"/>
                <path fill="#352b28" stroke="none" d="M33 29h3v2h-3z"/>
                """,
            _ => $"""
                <path fill="{skinColor}" d="{head}"/>
                <path fill="{hair}" d="m31 28-1-6 6-5h9l5 5-1 6-4-5-5 2-5-2z"/>
                <path fill="#352b28" stroke="none" d="M34 30h3v2h-3zm9 0h3v2h-3z"/>
                """,
        };
        var details = (people, view) switch
        {
            (People.Dwarf, SpriteView.Side) => "<path fill='#704736' d='m32 35 6 3 6-2-2 10-6 3-4-4z'/>",
            (People.Dwarf, SpriteView.Front) => "<path fill='#704736' d='m31 35 6 3h6l6-3-2 10-7 5-7-5z'/>",
            (People.Orc, SpriteView.Side) => "<path fill='#efe0bf' d='m33 39 1-6 3 6z'/>",
            (People.Orc, SpriteView.Front) => "<path fill='#efe0bf' d='m34 39 1-5 3 5zm8 0 3-5 1 5z'/>",
            _ => "",
        };
        var trim = people switch
        {
            People.Elf => "#c2a876",
            People.Dwarf => "#bc8950",
            People.Orc => "#7e7751",
            People.Catfolk => "#d5b684",
            _ => "#a69272",
        };
        var garment = view switch
        {
            SpriteView.Side => $"""
                <path fill="{trim}" stroke="none" d="m35 43 7 1 4 4-2 2-7-3z"/>
                <path fill="{fabricLight}" stroke="none" d="m37 51 3 1-3 10h-2zm10 1h2l-1 6-2 2z"/>
                <path fill="#77563e" d="m47 65 6 1 1 7-5 2-3-3z"/>
                <path fill="#b8955b" stroke="none" d="m48 67 5 1-1 2-4-1z"/>
                <path fill="#302b28" stroke="none" d="m23 87 7-2 4 1-3 6H21zm17-2 8-1 2 7h-9z"/>
                """,
            SpriteView.Back => $"""
                <path fill="{trim}" stroke="none" d="m33 44 7 5 7-5-2 5-5 3-5-3z"/>
                <path fill="{fabricLight}" stroke="none" d="m33 53 3 1-2 8h-2zm11 2 3-2 1 9h-3z"/>
                <path fill="#77563e" d="m44 65 5 1 1 6-5 3-3-3z"/>
                <path fill="#302b28" stroke="none" d="M31 85h6l1 7h-9zm12 0h6l2 7h-9z"/>
                """,
            _ => $"""
                <path fill="{trim}" stroke="none" d="m33 43 7 5 7-5-2 4-5 5-5-5z"/>
                <path fill="{fabricLight}" stroke="none" d="m33 51 4 1-2 9h-3zm12 3 3-3 1 9-3 1z"/>
                <path fill="#77563e" d="m44 65 5 1 1 6-5 3-3-3z"/>
                <path fill="#302b28" stroke="none" d="M31 85h6l1 7h-9zm12 0h6l2 7h-9z"/>
                """,
        };
        var expression = (people, view) switch
        {
            (People.Catfolk, SpriteView.Front) => """<path fill="#e2bc8c" stroke="none" d="m34 34 6-2 6 2-2 5h-8z"/><path fill="#4a332d" stroke="none" d="m37 34 3 2 3-2z"/>""",
            (People.Catfolk, SpriteView.Side) => """<path fill="#e2bc8c" d="m34 32-6-2-2 3 5 4 5-2z"/><path fill="#4a332d" stroke="none" d="m26 31 3 1-3 2z"/>""",
            _ => "",
        };
        var svg = $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="80" height="96" viewBox="0 0 80 96">
              <g stroke="#352b28" stroke-width="1.25" stroke-linejoin="round">
                {features}{body}{garment}{face}{details}{expression}
              </g>
            </svg>
            """;
        return Textures[key] = DirectionalSprite.Draw(svg);
    }
}
