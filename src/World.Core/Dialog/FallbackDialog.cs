using World.Core.Sim;

namespace World.Core.Dialog;

/// <summary>A memory as a structured fact (input for the LLM prompt of S5, and for the fallback text).</summary>
public sealed record MemoryFact(long EventId, MemoryKind Kind, string Text, int Importance);

/// <summary>
/// Answers without an LLM (gate step 6 fallback, and the Steam Frame without a model).
/// Texts are generated from structured memories only, so they cannot contradict the server state.
/// </summary>
public static class FallbackDialog
{
    public static List<MemoryFact> Facts(GameWorld w, NpcRecord npc) =>
        npc.Memories.OrderByDescending(m => m.Tick).ThenByDescending(m => m.EventId)
            .Select(m => new MemoryFact(m.EventId, m.Kind, Describe(w, m), m.Importance)).ToList();

    public static string Describe(GameWorld w, Memory m)
    {
        var what = w.BlueprintOf(m.Structure).Name;
        var who = m.Culprit is { } c ? w.ActorName(c) : null;
        return m.Kind switch
        {
            MemoryKind.WitnessedDamage => $"Ich habe gesehen, wie {who} die {what} beschädigt hat.",
            MemoryKind.FoundDamage => $"Die {what} war kaputt, als ich vorbeikam. Wer das war, weiß ich nicht.",
            MemoryKind.WitnessedRepair => $"{who} hat die {what} wieder repariert.",
            _ => "",
        };
    }

    /// <summary>"Was ist passiert?" and similar: the most recent damage memory, plus whether it is repaired now.</summary>
    public static string Answer(GameWorld w, NpcRecord npc, string question, int? playerId = null)
    {
        if (npc.Id == ValleySetup.FisherId && (question.Contains("brückentag", StringComparison.OrdinalIgnoreCase) ||
            question.Contains("auftrag", StringComparison.OrdinalIgnoreCase)))
            return playerId is { } id && w.Player(id)?.BridgeDayCompleted == true
                ? "Danke für die Bretter. Das Dorf hat sie für die Brücke eingelagert."
                : "Am Brückentag legen wir Bretter für Reparaturen zurück. Bring mir vier Bretter. Dafür bekommst du einen Verband.";

        if (question.Contains("kultur", StringComparison.OrdinalIgnoreCase) ||
            question.Contains("tradition", StringComparison.OrdinalIgnoreCase) || question.Contains("herkunft", StringComparison.OrdinalIgnoreCase))
            return Peoples.Culture(Peoples.OfResident(npc));

        var damage = npc.Memories.Where(m => m.Kind != MemoryKind.WitnessedRepair)
            .OrderByDescending(m => m.Culprit != null).ThenByDescending(m => m.Tick).FirstOrDefault();
        if (damage == null) return "Hier ist nichts Besonderes passiert.";
        var text = Describe(w, damage);
        var state = w.StructureStateOf(damage.Structure);
        return state.LastRepairedTick > damage.Tick ? text + " Inzwischen ist sie wieder repariert." : text + " Sie ist noch nicht repariert.";
    }
}
