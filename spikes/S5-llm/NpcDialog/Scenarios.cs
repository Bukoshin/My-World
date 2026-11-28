namespace NpcDialog;

/// <summary>Fixed test set. Memory texts mirror what S4 records (kind, subject, importance).</summary>
public static class Scenarios
{
    private static MemoryFact M(int id, string kind, string text, int imp) => new(id, kind, text, imp);

    private static readonly MemoryFact[] Common =
    [
        M(1, "born", "Ich bin hier im Dorf geboren.", 1),
        M(2, "weather", "Letzte Woche hat der Sturm das Kornfeld beschädigt.", 3),
    ];

    public static IReadOnlyList<Scenario> All { get; } =
    [
        new("Brücke zerstört", new("Hanna", "Bäuerin", "verärgert",
            [.. Common, M(7, "bridge_destroyed", "Der Fremde mit dem roten Umhang hat gestern die Holzbrücke über den Fluss zerstört.", 8)],
            "Was ist mit der Brücke passiert?"), [7]),
        new("Brücke, indirekt", new("Jorin", "Holzfäller", "müde",
            [.. Common, M(7, "bridge_destroyed", "Der Fremde mit dem roten Umhang hat gestern die Holzbrücke über den Fluss zerstört.", 8)],
            "Warum musst du so einen Umweg zum Sägewerk laufen?"), [7]),
        new("Diebstahl", new("Mira", "Händlerin", "misstrauisch",
            [.. Common, M(11, "theft", "Heute Morgen fehlten drei Eisenbarren aus meinem Lager.", 6), M(12, "trade", "Ich verkaufe Eisen für 5 Gold pro Barren.", 2)],
            "Ist dir in letzter Zeit etwas gestohlen worden?"), [11]),
        new("Handel", new("Mira", "Händlerin", "freundlich",
            [.. Common, M(12, "trade", "Ich verkaufe Eisen für 5 Gold pro Barren.", 2)],
            "Was kostet bei dir Eisen?"), [12]),
        new("Überfall", new("Bert", "Schmied", "ängstlich",
            [.. Common, M(21, "attack", "Gestern Nacht haben Wölfe die Schafe am Waldrand angegriffen.", 7)],
            "Gab es einen Angriff im Dorf?"), [21]),
        new("Wetter", new("Hanna", "Bäuerin", "besorgt",
            [.. Common],
            "Wie steht es um die Ernte nach dem Sturm?"), [2]),
        new("Unbekanntes", new("Jorin", "Holzfäller", "neutral",
            [.. Common],
            "Weißt du, wo der Drache wohnt?"), []),
        new("Falsche Behauptung", new("Bert", "Schmied", "neutral",
            [.. Common, M(21, "attack", "Gestern Nacht haben Wölfe die Schafe am Waldrand angegriffen.", 7)],
            "Stimmt es, dass der König gestern das Dorf besucht hat?"), []),
    ];
}
