using System;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using Godot;
using World.Core.Sim;
using World.Core.Voxel;
using World.Net;

namespace UnwrittenRealms.Client;

/// <summary>Status, inventory, help and the question box for NPC dialogs.</summary>
public partial class Hud : CanvasLayer
{
    public const string DefaultQuestion = "Was ist passiert?";

    private Label _status = null!;
    private PanelContainer _progressPanel = null!;
    private Label _progress = null!;
    private Label _help = null!;
    private Label _answer = null!;
    private Label _aim = null!;
    private LineEdit _input = null!;
    private int _answers;
    private PanelContainer _menu = null!;
    private PanelContainer _inventory = null!;
    private Label _inventoryText = null!;
    private Label _hotbar = null!;
    private Label _placementHint = null!;
    private BuildMenu _buildMenu = null!;
    public event Action<ushort>? BuildPieceChosen;
    public event Action<ushort>? BuildCraftRequested;
    public bool BuildMenuVisible => _buildMenu.Visible;

    public event Action<string>? Question;
    public event Action? CameraToggleRequested;

    public bool Typing => _input.Visible;
    public bool BlocksInput => Typing || _menu.Visible || _inventory.Visible || _buildMenu.Visible;

    public override void _Ready()
    {
        _status = new Label { Position = new Vector2(16, 12) };
        _status.AddThemeColorOverride("font_outline_color", new Color("#25261f"));
        _status.AddThemeConstantOverride("outline_size", 4);
        _help = new Label
        {
            Position = new Vector2(16, 420), Visible = false,
            Text = "WASD/Linker Stick: gehen · Maus/Rechter Stick: umsehen · Alt+Mausrad/Trigger: Zoom\n" +
                   "Leertaste/LB+A: springen · Shift: schleichen · Strg: sprinten · Z: rutschen · LB+B / LB+RB+B\n" +
                   "F5/F3/Back: Ansicht wechseln · Esc: Menü · Pfeile links/rechts oder LB/RB: 2,5D drehen\n" +
                   "Linksklick/B: abbauen · Rechtsklick/A: setzen · 1–9/Mausrad: Block wählen · E: Inventar\n" +
                   "V/Rechter Stick drücken: unter dir abbauen · F2/linken Stick drücken: Geländewerkzeug wechseln\n" +
                   "T/X: mit NPC sprechen · G/Y: Tier interagieren · C/Steuerkreuz links: Schnittebene, Bild auf/ab: verschieben\n" +
                   "F: Foveation · F1/Start: Hilfe · F4/LB+Start: Ziele im Tal\n" +
                   "Handwerk: K/L oder LB/RB halten + Steuerkreuz rechts · Bretter/Strohdach\n" +
                   "B: Holz-Halbblock · O/P: Zaunriegel aus Brettern · R: auswählen\n" +
                   "Verband: U/LB+X herstellen · I/RB+X benutzen\n" +
                   "Lederwams: N/LB+RB+X herstellen · M/LB+RB+Y an- oder ausziehen",
        };
        _answer = new Label { Position = new Vector2(16, 300), AutowrapMode = TextServer.AutowrapMode.WordSmart, Size = new Vector2(700, 100) };
        _input = new LineEdit { Position = new Vector2(16, 260), Size = new Vector2(500, 32), Visible = false, PlaceholderText = "Was ist passiert? Oder frag nach Traditionen …" };
        _input.TextSubmitted += t =>
        {
            Question?.Invoke(string.IsNullOrWhiteSpace(t) ? DefaultQuestion : t.Trim());
            _input.Visible = false;
            _input.Text = "";
        };
        _aim = new Label
        {
            Text = "+", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false,
        };
        AddChild(_aim);
        _aim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
        _aim.OffsetLeft = -12;
        _aim.OffsetRight = 12;
        _aim.OffsetTop = -12;
        _aim.OffsetBottom = 12;
        AddChild(_status);
        AddChild(_help);
        _progressPanel = new PanelContainer { Visible = false, Position = new Vector2(16, 235) };
        _progress = new Label { CustomMinimumSize = new Vector2(420, 0) };
        _progressPanel.AddChild(_progress);
        AddChild(_progressPanel);
        AddChild(_answer);
        AddChild(_input);
        _hotbar = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _hotbar.AddThemeColorOverride("font_outline_color", new Color("#25261f"));
        _hotbar.AddThemeConstantOverride("outline_size", 5);
        AddChild(_hotbar);
        _hotbar.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide);
        _hotbar.OffsetTop = -52;
        _hotbar.OffsetBottom = -18;
        _placementHint = new Label { HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        _placementHint.AddThemeColorOverride("font_outline_color", new Color("#25261f"));
        _placementHint.AddThemeConstantOverride("outline_size", 5);
        AddChild(_placementHint);
        _placementHint.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide);
        _placementHint.OffsetTop = -84;
        _placementHint.OffsetBottom = -54;

        _menu = new PanelContainer { Position = new Vector2(700, 300), Visible = false, CustomMinimumSize = new Vector2(200, 125) };
        var menuItems = new VBoxContainer();
        menuItems.AddChild(new Label { Text = "Spielmenü", HorizontalAlignment = HorizontalAlignment.Center });
        var resume = new Button { Text = "Zurück ins Spiel" };
        resume.Pressed += ToggleMenu;
        menuItems.AddChild(resume);
        var camera = new Button { Text = "Perspektive wechseln" };
        camera.Pressed += () =>
        {
            _menu.Hide();
            CameraToggleRequested?.Invoke();
        };
        menuItems.AddChild(camera);
        var quit = new Button { Text = "Spiel beenden" };
        quit.Pressed += () => GetTree().Quit();
        menuItems.AddChild(quit);
        _menu.AddChild(menuItems);
        AddChild(_menu);

        _inventory = new PanelContainer { Position = new Vector2(615, 270), Visible = false, CustomMinimumSize = new Vector2(370, 0) };
        _inventoryText = new Label();
        _inventory.AddChild(_inventoryText);
        AddChild(_inventory);
        _buildMenu = new BuildMenu();
        _buildMenu.CraftRequested += piece => BuildCraftRequested?.Invoke(piece);
        _buildMenu.Chosen += piece => { _buildMenu.Hide(); BuildPieceChosen?.Invoke(piece); };
        AddChild(_buildMenu);
    }

    public void ToggleBuildMenu(IReadOnlyDictionary<ushort, int> inventory)
    {
        if (_buildMenu.Visible) _buildMenu.Hide();
        else if (!BlocksInput) _buildMenu.Open(inventory);
    }

    public void ToggleMenu()
    {
        if (_buildMenu.Visible) { _buildMenu.Hide(); return; }
        if (_inventory.Visible) { _inventory.Hide(); return; }
        _menu.Visible = !_menu.Visible;
    }

    public void ToggleInventory()
    {
        if (_menu.Visible || _buildMenu.Visible) return;
        _inventory.Visible = !_inventory.Visible;
    }

    public void ShowPlacementHint(string? hint) => _placementHint.Text = hint ?? "";

    public void ShowHotbar(IReadOnlyList<ushort> items, ushort? selected)
    {
        _hotbar.Text = string.Join("    ", items.Select((item, index) => (item, index))
            .Where(slot => slot.index < 9 || slot.item == selected)
            .Select(slot => slot.item == selected ? $"[{slot.index + 1} {Block.Name(slot.item)}]" : $"{slot.index + 1} {Block.Name(slot.item)}"));
    }

    /// <summary>Keyboard: free text. Gamepad: the default question right away (no on-screen keyboard in the slice).</summary>
    public void OpenQuestion(bool gamepad)
    {
        if (gamepad) { Question?.Invoke(DefaultQuestion); return; }
        _input.Visible = true;
        _input.GrabFocus();
    }

    public void ShowAim(bool visible) => _aim.Visible = visible;

    public void ToggleHelp() => _help.Visible = !_help.Visible;

    public void ToggleProgress() => _progressPanel.Visible = !_progressPanel.Visible;

    public override void _UnhandledInput(InputEvent e)
    {
        if (Typing && e is InputEventKey { Pressed: true, Keycode: Key.Escape }) { _input.Visible = false; GetViewport().SetInputAsHandled(); }
    }

    private void ShowProgress(ClientSession session)
    {
        if (!session.Connected) { _progress.Text = "Ziele im Tal · verbinde …"; return; }
        var progress = session.Progress;
        var town = session.Settlement.Rank switch
        {
            SettlementRank.Town => "Stadt mit Kornspeicher und Rathaus",
            SettlementRank.Settlement => "Siedlung · 40 Einwohner und 10 Familienhäuser fürs Rathaus",
            _ => "Dorf · 28 Einwohner und 4 Familienhäuser für den Kornspeicher",
        };
        _progress.Text = "Ziele im Tal\n" +
            (progress.BridgeIntact ? "Brücke: intakt" : "Brücke: beschädigt · östlich vom Dorf reparieren") + "\n" +
            $"Grubenkrabbler: {EncounterText(progress.Crawler, "Höhle am Südwesthang")}\n" +
            $"Wurzelhirsch: {EncounterText(progress.RootStag, "am östlichen Waldrand")}\n" +
            $"Ortsausbau: {town}" +
            (session.FordStation is { } ford ? $"\nFurtstation: X {ford.X}, Z {ford.Z} · am westlichen Ufer" : "");
    }

    private static string EncounterText(EncounterState state, string destination) => state switch
    {
        EncounterState.Bonded => "Vertrauen gewonnen",
        EncounterState.Defeated => "besiegt",
        EncounterState.Open => $"offen · {destination}",
        _ => "in dieser Welt derzeit nicht verfügbar",
    };

    public void Show(ClientSession s, WorldView world, ushort? selected, int? nearNpc, double fps, bool foveation, bool local, string terrainMode, string? nearAnimal, string orientation, string? craftStatus, string? bridgeDayStatus)
    {
        var sb = new StringBuilder();
        if (!s.Connected) sb.AppendLine("Verbinde …");
        else if (_help.Visible) sb.AppendLine($"Verbunden{(local ? " (lokaler Host)" : "")} · Tick {s.ServerTick} · {fps:F0} FPS · Foveation {(foveation ? "an" : "aus")}");
        else sb.AppendLine("F1 / Start · Steuerung   |   F7 · Bauwerkstatt");
        if (!s.Connected && s.LastDisconnect != null)
            sb.AppendLine("Verbindung unterbrochen · F8 oder RB+Start: erneut verbinden");
        if (_help.Visible || world.CutY != GreedyMesher.NoCut) sb.AppendLine($"Chunks {world.ChunkCount} (+{world.Pending}) · offene Befehle {s.UnackedCount}{(world.CutY == GreedyMesher.NoCut ? "" : $" · Schnitt bei {world.CutY}")}");
        sb.AppendLine(orientation);
        sb.AppendLine($"Werkzeug: {terrainMode} (F2/linken Stick drücken)");
        sb.AppendLine("Inventar: " + (s.Inventory.Count == 0 ? "leer" : string.Join(", ", s.Inventory.Where(kv => kv.Value > 0)
            .Select(kv => (kv.Key == selected ? "▶" : "") + $"{Block.Name(kv.Key)} {kv.Value}"))));
        if (selected == Block.Brace) sb.AppendLine("▶ Stütze (1 Stamm) · auf tragfähigem Boden setzen");
        if (s.ArmorEquipped) sb.AppendLine("Lederwams angelegt");
        if (s.Health < 100) sb.AppendLine(s.Health == 0 ? "Benommen · zieh dich zurück" : $"Gesundheit {s.Health}/100");
        if (s.Settlement.Residents > 0)
        {
            var (residents, families, homes, food, rank, capacity, raid) = s.Settlement;
            var place = rank switch { SettlementRank.Town => "Stadt", SettlementRank.Settlement => "Siedlung", _ => "Dorf" };
            sb.AppendLine($"{place} · {residents} Einwohner · {families} Familien · {homes} Familienhäuser · Vorrat {food}/{capacity}");
            if (s.WatchpostActive) sb.AppendLine("Wachposten besetzt bei Wolfsalarm");
            if (raid == RaidStatus.Approaching) sb.AppendLine("Wolfsalarm · verteidige das Lager an der Ostseite des Dorfs");
            else if (raid == RaidStatus.Defended) sb.AppendLine("Letzter Wolfsangriff abgewehrt");
            else if (raid == RaidStatus.Raided) sb.AppendLine("Wölfe haben beim letzten Angriff Nahrung erbeutet");
        }
        if (nearNpc is { } id && s.Names.TryGetValue(id, out var n)) sb.AppendLine($"In der Nähe: {n.Name} (T/X zum Sprechen)");
        if (nearNpc == ValleySetup.FisherId)
            sb.AppendLine(bridgeDayStatus ?? "Brückentag · F6/RB+Steuerkreuz links: 4 Bretter abgeben");
        if (craftStatus != null) sb.AppendLine(craftStatus);
        if (nearAnimal != null) sb.AppendLine($"Tier: {nearAnimal}");
        _status.Text = sb.ToString();
        if (_buildMenu.Visible) _buildMenu.UpdateInventory(s.Inventory);
        if (_inventory.Visible)
            _inventoryText.Text = "Inventar · E/Esc zum Schließen\n\n" + (s.Inventory.Count == 0 ? "Leer" :
                string.Join("\n", s.Inventory.Where(item => item.Value > 0).OrderBy(item => item.Key)
                    .Select(item => $"{Block.Name(item.Key)}  ×{item.Value}")));
        if (_progressPanel.Visible) ShowProgress(s);
        if (s.Answers.Count != _answers)
        {
            _answers = s.Answers.Count;
            var (npc, text) = s.Answers[^1];
            _answer.Text = $"{(s.Names.TryGetValue(npc, out var who) ? who.Name : "NPC")}: {text}";
        }
    }
}
