using System;
using System.Linq;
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
    private Label _help = null!;
    private Label _answer = null!;
    private Label _aim = null!;
    private LineEdit _input = null!;
    private int _answers;

    public event Action<string>? Question;

    public bool Typing => _input.Visible;

    public override void _Ready()
    {
        _status = new Label { Position = new Vector2(16, 12) };
        _help = new Label
        {
            Position = new Vector2(16, 420), Visible = true,
            Text = "WASD/Linker Stick: gehen · Maus/Rechter Stick: umsehen · Mausrad/Trigger: Zoom\n" +
                   "F3/Back: Ansicht wechseln · Esc: Maus freigeben · Q/E oder LB/RB: 2,5D drehen\n" +
                   "Rechtsklick/B: abbauen · Linksklick/A: setzen · R/Steuerkreuz rechts: Block wählen\n" +
                   "V/Rechter Stick drücken: unter dir abbauen · F2/linken Stick drücken: Geländewerkzeug wechseln\n" +
                   "T/X: mit NPC sprechen · G/Y: Tier interagieren · C/Steuerkreuz links: Schnittebene, Bild auf/ab: verschieben\n" +
                   "F: Foveation · F1/Start: Hilfe",
        };
        _answer = new Label { Position = new Vector2(16, 300), AutowrapMode = TextServer.AutowrapMode.WordSmart, Size = new Vector2(700, 100) };
        _input = new LineEdit { Position = new Vector2(16, 260), Size = new Vector2(500, 32), Visible = false, PlaceholderText = DefaultQuestion };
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
        AddChild(_answer);
        AddChild(_input);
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

    public override void _UnhandledInput(InputEvent e)
    {
        if (Typing && e is InputEventKey { Pressed: true, Keycode: Key.Escape }) { _input.Visible = false; GetViewport().SetInputAsHandled(); }
    }

    public void Show(ClientSession s, WorldView world, ushort? selected, int? nearNpc, double fps, bool foveation, bool local, string terrainMode, string? nearAnimal, string orientation)
    {
        var sb = new StringBuilder();
        sb.AppendLine(s.Connected ? $"Verbunden{(local ? " (lokaler Host)" : "")} · Tick {s.ServerTick} · {fps:F0} FPS · Foveation {(foveation ? "an" : "aus")}" : "Verbinde …");
        sb.AppendLine($"Chunks {world.ChunkCount} (+{world.Pending}) · offene Befehle {s.UnackedCount}{(world.CutY == GreedyMesher.NoCut ? "" : $" · Schnitt bei {world.CutY}")}");
        sb.AppendLine(orientation);
        sb.AppendLine($"Werkzeug: {terrainMode} (F2/linken Stick drücken)");
        sb.AppendLine("Inventar: " + (s.Inventory.Count == 0 ? "leer" : string.Join(", ", s.Inventory.Where(kv => kv.Value > 0)
            .Select(kv => (kv.Key == selected ? "▶" : "") + $"{Block.Name(kv.Key)} {kv.Value}"))));
        if (selected == Block.Brace) sb.AppendLine("▶ Stütze (1 Stamm) · auf tragfähigem Boden setzen");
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
        if (nearAnimal != null) sb.AppendLine($"Tier: {nearAnimal}");
        _status.Text = sb.ToString();
        if (s.Answers.Count != _answers)
        {
            _answers = s.Answers.Count;
            var (npc, text) = s.Answers[^1];
            _answer.Text = $"{(s.Names.TryGetValue(npc, out var who) ? who.Name : "NPC")}: {text}";
        }
    }
}
