namespace World.Core.Sim;

/// <summary>
/// Playable peoples (docs/VOELKER.md, first five). The numbers are stable ids: they are saved and
/// sent over the network, so they never change and are never reused. New peoples get new numbers.
/// </summary>
public enum People : byte { Human = 0, Catfolk = 1, Elf = 2, Dwarf = 3, Orc = 4 }

/// <summary>
/// What the first character selection needs: names, a body height for the placeholder silhouette and
/// the number of looks. Peoples share every rule (movement, building, dialog, inventory); there are
/// no bonuses yet. Home, job and faction are separate data and deliberately not part of this.
/// </summary>
public static class Peoples
{
    public const int Looks = 4;

    public static readonly People[] All = [People.Human, People.Catfolk, People.Elf, People.Dwarf, People.Orc];

    public static bool IsValid(byte people, byte look) => Enum.IsDefined(typeof(People), people) && look < Looks;

    public static string Name(People p) => p switch
    {
        People.Human => "Mensch", People.Catfolk => "Katzenmensch", People.Elf => "Elf",
        People.Dwarf => "Zwerg", People.Orc => "Ork", _ => $"Volk {(byte)p}",
    };

    public static People OfResident(NpcRecord resident) => resident.People ?? All[Math.Max(0, resident.Id - GameWorld.FirstNpcId) % All.Length];

    public static string Culture(People people) => people switch
    {
        People.Human => "In den Flussstädten stiften mehrere Gemeinden gemeinsam Brücken und Märkte.",
        People.Catfolk => "Familien aus den Auen richten Fährtage aus und wechseln das gastgebende Ufer.",
        People.Elf => "Gemeinden an Wald und Küste pflegen gemeinsame Wege und beraten über neue Trassen.",
        People.Dwarf => "Gebirgsstädte teilen Quellen über Wasserordnungen, die auch für die Unterstadt gelten.",
        People.Orc => "Weideverbände und sesshafte Orte vereinbaren jedes Jahr, welche Winterwege offen bleiben.",
        _ => "",
    };

    /// <summary>Height of the placeholder figure in metres (visual only; collision and reach are the same for all).</summary>
    public static float Height(People p) => p switch
    {
        People.Catfolk => 1.65f, People.Elf => 1.9f, People.Dwarf => 1.3f, People.Orc => 1.85f, _ => 1.75f,
    };
}
