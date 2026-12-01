using System;
using System.Collections.Generic;
using Godot;
using World.Core.Sim;
using World.Core.Voxel;

namespace UnwrittenRealms.Client;

public partial class BuildMenu : PanelContainer
{
    private static readonly (string Name, ushort[] Pieces)[] Categories =
    [
        ("Holzbau", [Block.Log, Block.Planks, Block.HalfTimber]),
        ("Dach und Zaun", [Block.Thatch, Block.RailX, Block.RailZ]),
        ("Boden und Stützen", [Block.Stone, Block.Dirt, Block.Grass, Block.Sand, Block.Gravel, Block.Brace]),
    ];

    private readonly Dictionary<ushort, Button> _buttons = new();
    private readonly Dictionary<ushort, Texture2D> _icons = new();
    private GridContainer _pieces = null!;
    private Label _details = null!;
    private int _category;

    public event Action<ushort>? Chosen;

    public override void _Ready()
    {
        Hide();
        SetAnchorsAndOffsetsPreset(LayoutPreset.CenterLeft);
        OffsetLeft = 32;
        OffsetTop = -180;
        OffsetRight = 650;

        var panel = new StyleBoxFlat
        {
            BgColor = new Color("#202b28f5"), BorderColor = new Color("#bca379"),
            BorderWidthLeft = 4, CornerRadiusTopRight = 12, CornerRadiusBottomRight = 12,
            ContentMarginLeft = 24, ContentMarginTop = 18, ContentMarginRight = 24, ContentMarginBottom = 18,
        };
        AddThemeStyleboxOverride("panel", panel);

        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 14);
        AddChild(layout);
        var title = new Label { Text = "Bauwerkstatt" };
        title.AddThemeFontSizeOverride("font_size", 32);
        title.AddThemeColorOverride("font_color", new Color("#f0dfba"));
        layout.AddChild(title);

        var tabs = new HBoxContainer();
        var group = new ButtonGroup();
        for (var index = 0; index < Categories.Length; index++)
        {
            var category = index;
            var tab = new Button { Text = Categories[index].Name, ToggleMode = true, ButtonGroup = group, ButtonPressed = index == 0 };
            tab.Pressed += () => ShowCategory(category);
            tabs.AddChild(tab);
        }
        layout.AddChild(tabs);
        _pieces = new GridContainer { Columns = 3 };
        _pieces.AddThemeConstantOverride("h_separation", 8);
        _pieces.AddThemeConstantOverride("v_separation", 8);
        layout.AddChild(_pieces);
        _details = new Label { Text = "Wähle ein Bauteil. F7 oder Esc schließt das Menü." };
        layout.AddChild(_details);
        ShowCategory(0);
    }

    private void ShowCategory(int category)
    {
        _category = category;
        foreach (var child in _pieces.GetChildren())
        {
            _pieces.RemoveChild(child);
            child.QueueFree();
        }
        _buttons.Clear();
        foreach (var piece in Categories[category].Pieces)
        {
            var button = new Button { CustomMinimumSize = new Vector2(180, 62), Icon = IconFor(piece) };
            button.AddThemeConstantOverride("icon_max_width", 34);
            button.Pressed += () =>
            {
                if (_inventory.GetValueOrDefault(EditRules.PlacementMaterial(piece)) > 0) Chosen?.Invoke(piece);
                else _details.Text = Describe(piece) + "  ·  Material fehlt";
            };
            button.FocusEntered += () => _details.Text = Describe(piece);
            button.MouseEntered += () => _details.Text = Describe(piece);
            _buttons.Add(piece, button);
            _pieces.AddChild(button);
        }
        UpdateInventory(_inventory);
    }

    private IReadOnlyDictionary<ushort, int> _inventory = new Dictionary<ushort, int>();

    public void Open(IReadOnlyDictionary<ushort, int> inventory)
    {
        UpdateInventory(inventory);
        Show();
        var first = _buttons[Categories[_category].Pieces[0]];
        first.GrabFocus();
        _details.Text = Describe(Categories[_category].Pieces[0]);
    }

    public void UpdateInventory(IReadOnlyDictionary<ushort, int> inventory)
    {
        _inventory = inventory;
        foreach (var (piece, button) in _buttons)
        {
            var count = inventory.GetValueOrDefault(EditRules.PlacementMaterial(piece));
            button.Text = $"{Block.Name(piece)}\n{count} verfügbar";
            button.Modulate = count > 0 ? Colors.White : new Color("#a3aaa1");
        }
    }

    private Texture2D IconFor(ushort piece)
    {
        if (_icons.TryGetValue(piece, out var cached)) return cached;
        var tone = WorldView.ColorOf(piece);
        var width = piece == Block.RailZ ? 7 : piece == Block.HalfTimber ? 10 : 14;
        var depth = piece == Block.RailX ? 4 : piece == Block.HalfTimber ? 5 : 8;
        var height = Block.IsHalfTimber(piece) ? 5 : 10;
        var svg = $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="36" height="32" viewBox="0 0 36 32">
              <g stroke="#292720" stroke-width="1" stroke-linejoin="round">
                <path fill="#{tone.Darkened(0.25f).ToHtml(false)}" d="M5 10l{width} {depth}v{height}l-{width} -{depth}z"/>
                <path fill="#{tone.Darkened(0.10f).ToHtml(false)}" d="M{5 + width} {10 + depth}l{depth} -{depth}v{height}l-{depth} {depth}z"/>
                <path fill="#{tone.Lightened(0.20f).ToHtml(false)}" d="M5 10l{depth} -{depth} {width} {depth} -{depth} {depth}z"/>
              </g>
            </svg>
            """;
        return _icons[piece] = DirectionalSprite.Draw(svg);
    }

    private static string Describe(ushort piece) =>
        $"Benötigt: 1 × {Block.Name(EditRules.PlacementMaterial(piece))}" +
        (Block.IsHalfTimber(piece) ? "  ·  0,5 m hoch" : "");
}
