using System.Collections.Generic;
using Godot;
using World.Core.Sim;

namespace UnwrittenRealms.Client;

internal static class CreatureArtwork
{
    private static readonly Dictionary<(Species, SpriteView), Texture2D> Textures = new();

    public static Texture2D Get(Species species, SpriteView view)
    {
        if (Textures.TryGetValue((species, view), out var cached)) return cached;
        if (view == SpriteView.Side)
            return Textures[(species, view)] = GD.Load<Texture2D>($"res://art/creatures/{species}.svg");

        var (coat, highlight, accent, body, ears) = species switch
        {
            Species.Chicken => ("#d5c9ab", "#fcf0d2", "#b74736", "M21 33h22l6 17-8 7H23l-8-7z",
                """<path fill="#b74736" d="m27 28 1-13 5 4 5-6 2 15z"/>"""),
            Species.Sheep => ("#c5b498", "#ede0bc", "#514640", "M16 28l9-7h14l9 7 3 19-9 10H22l-9-10z",
                """<path fill="#64544a" d="m23 32-12-5-3 5 5 8 11-2zm18 0 12-5 3 5-5 8-11-2z"/>"""),
            Species.Deer => ("#ad704a", "#e7b279", "#55392a", "m23 27 9-5 9 5 4 24-7 6H26l-7-6z",
                """<path d="M25 25 14 9l2 13 9 7zm14 0L50 9l-2 13-9 7z"/>"""),
            Species.Wolf => ("#797887", "#beb9b2", "#555260", "m23 28 9-8 9 8 6 22-9 8H26l-9-8z",
                """<path d="M23 27 20 9l10 13zm18 0 3-18-10 13z"/>"""),
            Species.Boar => ("#80563f", "#ba855d", "#583b2d", "m13 36 7-11 12-5 12 5 7 11 1 11-11 10H23L12 47z",
                """<path d="m22 34-7-12 11 5zm20 0 7-12-11 5z"/>"""),
            Species.Hare => ("#a98161", "#d9b794", "#6d4d3e", "m24 33 8-6 8 6 7 17-8 8H25l-8-8z",
                """<path d="m24 32-3-24 4-5 6 5v24zm16 0 3-24-4-5-6 5v24z"/>"""),
            Species.RootStag => ("#68754c", "#adb47a", "#59432f", "m21 30 11-9 11 9 4 21-9 7H26l-9-7z",
                """<path fill="none" stroke="#59432f" stroke-width="4" d="m27 27-9-9-6-13m7 15-10-3m28 10 9-9 6-13m-7 15 10-3"/>"""),
            _ => ("#905b3f", "#bb8051", "#58392d", "m10 41 6-12 9-6h14l9 6 6 12-6 11-16 5-16-5z",
                """<path fill="none" stroke="#58392d" stroke-width="4" d="M15 37 6 34l-3 13m13-3-9 6-2 8m44-21 9-3 3 13m-13-3 9 6 2 8"/>"""),
        };
        var facesCamera = view == SpriteView.Front;
        var features = facesCamera ? species switch
        {
            Species.Crawler => """<path fill="#ffc16b" d="M21 41h5v4h-5zm9 0h4v4h-4zm8 0h5v4h-5z"/>""",
            Species.Chicken => """<path fill="#e3a34f" d="m26 38 6 7 6-7z"/><path fill="#362925" d="M24 33h3v3h-3zm13 0h3v3h-3z"/>""",
            Species.Boar => """<path fill="#e6d6ac" d="m20 46 2-9 4 9zm24 0-2-9-4 9z"/><path fill="#684633" d="M25 38h14v8H25z"/>""",
            _ => """<path fill="#3e3029" d="M24 33h4v3h-4zm12 0h4v3h-4zm-7 7h6l-3 4z"/>""",
        } : species switch
        {
            Species.Hare or Species.Chicken => $"""<path fill="#{highlight.TrimStart('#')}" d="m24 47 8-7 8 7-4 7h-8z"/>""",
            Species.Wolf => $"""<path fill="{accent}" d="m29 40 6-2 5 15-3 5-6-5z"/>""",
            Species.Crawler => $"""<path fill="{accent}" d="m18 40 14 5 14-5-3 7-11 4-11-4z"/>""",
            _ => $"""<path fill="{accent}" d="m30 45 4 1 3 8-5 3-4-4z"/>""",
        };
        var top = species is Species.Boar or Species.Sheep or Species.Crawler ? 16 : 0;
        var legs = species == Species.Crawler ? "" : """<path d="M22 48h7l-2 12h-7zm13 0h7l2 12h-7z"/>""";
        var svg = $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="64" height="{64 - top}" viewBox="0 {top} 64 {64 - top}">
              <g stroke="#342821" stroke-width="1.5" stroke-linejoin="round" fill="{accent}">{legs}</g>
              <g stroke="#342821" stroke-width="1.5" stroke-linejoin="round" fill="{coat}">
                {ears}<path d="{body}"/>
              </g>
              <path fill="{highlight}" opacity="0.55" d="m23 34 9-9 9 9-3 8-6 3-6-3z"/>
              {features}
            </svg>
            """;
        return Textures[(species, view)] = DirectionalSprite.Draw(svg);
    }
}
