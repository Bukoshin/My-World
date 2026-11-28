namespace NpcSim;

public enum Tier { Abstract, Active }

public enum Job { Farmer, Woodcutter, Smith, Trader }

public readonly record struct Memory(long Tick, string Kind, int SubjectId, int Importance);

/// <summary>
/// The single persistent record of an NPC. Every tier reads and writes this same object;
/// the tier is only a field, so switching can neither duplicate an NPC nor drop its data.
/// </summary>
public sealed class NpcRecord
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required Job Job { get; init; }
    public required int Home { get; set; } // settlement id
    public int X { get; set; }
    public int Z { get; set; }
    public long Gold { get; set; }
    public int Goods { get; set; }
    public int Food { get; set; } = 10;
    public List<Memory> Memories { get; } = new();
    public Tier Tier { get; set; } = Tier.Abstract;

    /// <summary>Only set while active: the current path. Never persisted, rebuilt on promotion.</summary>
    public List<(int X, int Z)>? Path { get; set; }
    public int PathIndex { get; set; }

    /// <summary>
    /// Durable travel target (an errand, a job site). Part of the record: survives demotion and
    /// promotion. Cleared only on arrival. Abstract NPCs do not travel yet (not in S4).
    /// </summary>
    public (int X, int Z)? Destination { get; set; }

    /// <summary>Only set while active: the current target (Destination or an idle walk). Transient like Path.</summary>
    public (int X, int Z)? Goal { get; set; }
}
