using World.Core.Voxel;

namespace World.Core.Sim;

public enum Job { Farmer, Woodcutter, Sawyer, Builder, Villager }

public enum Phase { Rest, ToWork, Work, ToHome }

/// <summary>
/// The single persistent record of an NPC. Everything here is saved, including the current path,
/// so a restarted server continues exactly where the committed state left off.
/// </summary>
public sealed class NpcRecord
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public People? People { get; set; }
    public Job Job { get; set; }
    public int X { get; set; }
    public int Z { get; set; }
    public Point Home { get; set; }
    public Point Work { get; set; }
    public Phase Phase { get; set; }
    public int Timer { get; set; }

    /// <summary>Current walking goal and path. Path is null while not walking or when it must be replanned.</summary>
    public Point? Goal { get; set; }
    public List<Point>? Path { get; set; }
    public int PathIndex { get; set; }
    public long RetryTick { get; set; }

    /// <summary>Job target: the tree a woodcutter fells.</summary>
    public Point? Target { get; set; }
    /// <summary>Where the NPC stands to work on its target.</summary>
    public Point? Spot { get; set; }

    public int? Partner { get; set; }
    public bool IsChild(long tick) => BornTick is { } birth && tick - birth < VillagePopulation.AdultAge;
    public int? BirthHousehold { get; set; }
    public long? BornTick { get; set; }
    public Dictionary<int, int> Encounters { get; set; } = new();

    public List<Memory> Memories { get; set; } = new();

    public Point Pos => new(X, Z);
}

public sealed class PlayerState
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int X { get; set; }
    public int Z { get; set; }
    public bool BridgeDayCompleted { get; set; }
    public bool ArmorEquipped { get; set; }
    public int Health { get; set; } = 100;
    public long NextBandageTick { get; set; }
    public long RecoveryTick { get; set; }
    public long NextHuntTick { get; set; }
    public int? FeetY { get; set; }
    /// <summary>Chosen once at the first login; saves from before the selection load as human with look 0.</summary>
    public People People { get; set; }
    public byte Look { get; set; }

    internal void TakeDamage(int damage, long tick)
    {
        Health = Math.Max(0, Health - Math.Max(1, damage - (ArmorEquipped ? 10 : 0)));
        RecoveryTick = tick + (Health == 0 ? 16 : 30);
    }
}

public sealed class RepairTask
{
    public int Id { get; set; }
    public int Structure { get; set; }
    public long CreatedTick { get; set; }
}

public sealed class StructureState
{
    public int Id { get; set; }
    public bool Damaged { get; set; }
    public long LastRepairedTick { get; set; } = -1;
}

/// <summary>Everything of the simulation that is not voxels, inventories, commands or events. Serialized as one document.</summary>
public sealed class FelledTree
{
    public Point Trunk { get; set; }
    public List<BlockPos> Segments { get; set; } = new();
}

public sealed class HouseholdRecord
{
    public int Id { get; set; }
    public int Partner { get; set; }
    public Point? Home { get; set; }
    public long NextBirthTick { get; set; }
}

public sealed class SimState
{
    public long Tick { get; set; }
    public ulong RngState { get; set; }
    public long NextEventId { get; set; } = 1;
    public int NextTaskId { get; set; } = 1;
    public List<PlayerState> Players { get; set; } = new();
    public List<HouseholdRecord> Households { get; set; } = new();
    public BlockPos? GranaryRoof { get; set; }
    public BlockPos? WatchpostRoof { get; set; }
    public BlockPos? TownHallRoof { get; set; }
    public long NextWolfRaidTick { get; set; } = 3600;
    public WolfRaidRecord? WolfRaid { get; set; }
    public RaidStatus LastRaidStatus { get; set; }
    public int StoredFood { get; set; }
    public List<NpcRecord> Npcs { get; set; } = new();
    public List<RepairTask> RepairTasks { get; set; } = new();
    public List<StructureState> Structures { get; set; } = new();
    public List<FelledTree> FelledTrees { get; set; } = new();
    public bool FordStationChecked { get; set; }
    public Point? FordStation { get; set; }
    public List<Point> FordGrove { get; set; } = new();
    public bool VillageBuildingsSeeded { get; set; }
    public bool AnimalPenChecked { get; set; }
    public bool AnimalPenBuilt { get; set; }
    public bool AnimalShelterChecked { get; set; }
    public bool CrawlerCaveChecked { get; set; }
    public bool CrawlerCaveBuilt { get; set; }
    public bool RootStagDefeated { get; set; }
    public bool CrawlerDefeated { get; set; }
    public bool RootStagSeeded { get; set; }
    public bool FieldWildlifeSeeded { get; set; }
    public bool CrawlerSeeded { get; set; }

    /// <summary>Animals (docs/KREATUREN.md). Old saves have none; they are added once on load.</summary>
    public List<CreatureRecord> Creatures { get; set; } = new();
    public int NextCreatureId { get; set; } = 1;
    public bool CreaturesSeeded { get; set; }
    /// <summary>Own random sequence for animals, so they do not change what the village does.</summary>
    public ulong CreatureRng { get; set; } = 0x5EED_C0FF_EE00_0001ul;
}
