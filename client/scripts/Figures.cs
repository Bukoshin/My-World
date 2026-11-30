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
        var feature = people switch
        {
            People.Catfolk => $"""<path fill="#{skin.ToHtml(false)}" d="M25 29 24 6l12 12h10L57 6l-1 25zM53 73q16 4 16-14l5 2q2 25-22 20z"/>""",
            People.Elf => $"""<path fill="#{skin.ToHtml(false)}" d="m27 28-14-10 5 15 11 4zm26 0 14-10-5 15-11 4z"/>""",
            _ => "",
        };
        var face = people switch
        {
            People.Dwarf => """<path fill="#704736" d="m24 37 10 5 6-2 6 2 10-5-3 19-13 9-13-9z"/>""",
            People.Orc => """<path fill="#f3e5bf" d="m29 42 1-10 6 8zm22 0-1-10-6 8z"/>""",
            People.Catfolk => """<path fill="#594339" d="m37 36 3 3 3-3-3-2z"/>""",
            _ => "",
        };
        var shoulder = people is People.Dwarf or People.Orc ? 14 : people == People.Elf ? 22 : 18;
        var pose = view switch
        {
            SpriteView.Side => $"""
                <path fill="#39313a" d="M37 67h15l-1 20 4 2v3H43l-4-15-6 15H21v-4l8-5z"/>
                <path fill="#{cloth.ToHtml(false)}" d="m31 44 14-3 10 9 2 21H29l2-14-6 13-7-4z"/>
                <path fill="#{cloth.Darkened(0.35f).ToHtml(false)}" d="M39 48h9l3 15-6 10-7-4 4-9z"/>
                <path fill="#{skin.ToHtml(false)}" d="m28 22 9-7 12 3 6 11-6 14H34l-8-6 3-6-6-2z"/>
                <path fill="#493633" d="m28 24 3-10 14-3 9 8 2 10-7 12-4-13-5-7zM29 27h5v3h-5z"/>
                """,
            SpriteView.Back => $"""
                <path fill="#39313a" d="M25 67h30l-1 20 4 5H43l-3-15-3 15H22l4-5z"/>
                <path fill="#{cloth.ToHtml(false)}" d="m{shoulder} 48 14-7h16l{62 - shoulder} 7 4 23-8 4-6-13 2 13H24l2-13-6 13-8-4z"/>
                <path fill="#{cloth.Darkened(0.35f).ToHtml(false)}" d="m29 43 11 8 11-8-4 23H33zM25 69h30v4H25z"/>
                <path fill="#493633" d="m25 23 8-11h14l8 11-3 16-6 6H34l-6-6z"/>
                """,
            _ => "",
        };
        var svg = view == SpriteView.Front ? $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="80" height="96" viewBox="0 0 80 96">
              {feature}
              <g stroke="#352b28" stroke-width="1.7" stroke-linejoin="round">
              <path fill="#39313a" d="M25 69h30l-1 17 4 2v4H43l-3-14-3 14H22v-4l4-2z"/>
              <path fill="#{cloth.Darkened(0.35f).ToHtml(false)}" d="M{shoulder} 48 32 41h16l{48 - shoulder} 7 4 24-9 5-5-15 2 14H23l2-14-5 15-9-5z"/>
              <path fill="#{cloth.ToHtml(false)}" d="m25 50 11-7h8l11 7-3 17H28z"/>
              <path fill="#cfad78" d="M26 67h28v5H26zm11-1h6v7h-6z"/>
              <path fill="#{skin.ToHtml(false)}" d="m25 25 6-10h18l6 10-2 14-7 7H34l-7-7z"/>
              <path fill="#493633" d="M25 27v-8l7-7h16l7 7v7l-6-4-7 2-9-4zM30 30h5v3h-5zm15 0h5v3h-5z"/>
              {face}
              </g>
            </svg>
            """ : $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="80" height="96" viewBox="0 0 80 96">
              {feature}
              <g stroke="#352b28" stroke-width="1.7" stroke-linejoin="round">{pose}</g>
              {(view == SpriteView.Side ? face : "")}
            </svg>
            """;
        return Textures[key] = DirectionalSprite.Draw(svg);
    }
}
