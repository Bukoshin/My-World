using System;
using System.Collections.Generic;
using Godot;
using World.Core.Sim;

namespace UnwrittenRealms.Client;

/// <summary>
/// Character selection before entering the world: people and look, with an illustrated preview.
/// Buttons only, so mouse, keyboard (arrows, Enter) and gamepad (D-pad/stick, A) all work through
/// Godot's built-in ui_* actions and focus navigation.
/// </summary>
public partial class CharacterSelect : CanvasLayer
{
    private readonly List<Button> _peopleButtons = new();
    private readonly List<Button> _lookButtons = new();
    private TextureRect _portrait = null!;
    private Label _caption = null!;

    public CharacterSelect(People people, byte look) => (People, Look) = (people, look);

    public People People { get; private set; }
    public byte Look { get; private set; }

    /// <summary>Raised once with the final choice.</summary>
    public event Action<People, byte>? Chosen;

    public Button FirstButton => _peopleButtons[0];

    public override void _Ready()
    {
        var backdrop = new ColorRect { Color = new Color(0.1f, 0.12f, 0.16f) };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(backdrop);

        var column = new VBoxContainer { Position = new Vector2(60, 60), CustomMinimumSize = new Vector2(620, 0) };
        column.AddThemeConstantOverride("separation", 16);
        AddChild(column);
        column.AddChild(new Label { Text = "Wähle dein Volk und dein Aussehen", ThemeTypeVariation = "HeaderLarge" });

        var peopleRow = new HBoxContainer();
        foreach (var p in Peoples.All)
        {
            var b = new Button { Text = Peoples.Name(p), ToggleMode = true, CustomMinimumSize = new Vector2(115, 44) };
            b.Pressed += () => { People = p; Refresh(); };
            peopleRow.AddChild(b);
            _peopleButtons.Add(b);
        }
        column.AddChild(peopleRow);

        var lookRow = new HBoxContainer();
        for (byte i = 0; i < Peoples.Looks; i++)
        {
            var look = i;
            var b = new Button { Text = $"Aussehen {i + 1}", ToggleMode = true, CustomMinimumSize = new Vector2(115, 44) };
            b.Pressed += () => { Look = look; Refresh(); };
            lookRow.AddChild(b);
            _lookButtons.Add(b);
        }
        column.AddChild(lookRow);

        _caption = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        column.AddChild(_caption);
        var go = new Button { Text = "Ins Tal", CustomMinimumSize = new Vector2(200, 50) };
        go.Pressed += () => Chosen?.Invoke(People, Look);
        column.AddChild(go);
        column.AddChild(new Label { Text = "Maus, Pfeiltasten und Enter oder Gamepad (Steuerkreuz, A)", Modulate = new Color(1, 1, 1, 0.6f) });

        _portrait = new TextureRect
        {
            Position = new Vector2(760, 60), Size = new Vector2(420, 560),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(_portrait);

        Refresh();
        _peopleButtons[(int)People].CallDeferred(Control.MethodName.GrabFocus);
    }

    /// <summary>Name of the figure in the preview, for the smoke test.</summary>
    public string PreviewName => _portrait.Texture == null ? "" : Figures.FigureName(People, Look);

    private void Refresh()
    {
        for (var i = 0; i < _peopleButtons.Count; i++) _peopleButtons[i].ButtonPressed = i == (int)People;
        for (var i = 0; i < _lookButtons.Count; i++) _lookButtons[i].ButtonPressed = i == Look;
        _caption.Text = $"{Peoples.Name(People)}, Aussehen {Look + 1}\n{Peoples.Culture(People)}";
        _portrait.Texture = Figures.Portrait(People, Look);
    }
}
