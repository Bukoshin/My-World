using World.Core.Voxel;

namespace World.Core.Sim;

/// <summary>Relationships, homes and births for the starting settlement.</summary>
internal static class VillagePopulation
{
    internal const int CheckInterval = 20;
    internal const int BirthInterval = 600;
    internal const int AdultAge = 1200;
    private const int BirthFood = 6;

    internal static void Step(GameWorld world)
    {
        if (world.Tick % CheckInterval != 0) return;
        PairAdults(world);
        SettlementGrowth.Step(world);

        var hasBuilt = false;
        foreach (var family in world.Sim.Households)
        {
            if (family.Home == null && !hasBuilt && world.Sim.StoredFood >= BirthFood)
            {
                family.Home = VillageBuildings.BuildFamilyHome(world);
                if (family.Home is { } home)
                {
                    SetHome(world.Npc(family.Id)!, home);
                    SetHome(world.Npc(family.Partner)!, home);
                    hasBuilt = true;
                }
                else break;
            }

            if (family.Home is not { } doorstep || family.NextBirthTick > world.Tick ||
                world.Sim.StoredFood < BirthFood ||
                world.Sim.Npcs.Any(n => n.BirthHousehold == family.Id && n.IsChild(world.Tick))) continue;
            var id = world.Sim.Npcs.Max(n => n.Id) + 1;
            world.Sim.Npcs.Add(new NpcRecord
            {
                Id = id, Name = $"Kind {id - GameWorld.FirstNpcId + 1}", Job = Job.Villager,
                People = Peoples.OfResident(world.Npc(id % 2 == 0 ? family.Id : family.Partner)!),
                BornTick = world.Tick, BirthHousehold = family.Id, X = doorstep.X, Z = doorstep.Z,
                Home = doorstep, Work = doorstep, Timer = CheckInterval,
            });
            world.Sim.StoredFood -= BirthFood;
            family.NextBirthTick = world.Tick + BirthInterval;
        }
    }

    private static void PairAdults(GameWorld world)
    {
        var adults = world.Sim.Npcs.Where(n => n.Partner == null && !n.IsChild(world.Tick))
            .OrderBy(n => n.Id).ToArray();
        for (var i = 0; i < adults.Length; i++)
        {
            var a = adults[i];
            if (a.Partner != null) continue;
            for (var j = i + 1; j < adults.Length; j++)
            {
                var b = adults[j];
                if (b.Partner != null || a.Pos.Chebyshev(b.Pos) > 3 || CloseFamily(world, a, b)) continue;
                var meetings = a.Encounters.GetValueOrDefault(b.Id) + 1;
                a.Encounters[b.Id] = meetings;
                if (meetings < 4) continue;

                (a.Partner, b.Partner) = (b.Id, a.Id);
                a.Encounters.Clear();
                b.Encounters.Clear();
                world.Sim.Households.Add(new HouseholdRecord
                {
                    Id = a.Id, Partner = b.Id, NextBirthTick = world.Tick + BirthInterval,
                });
                break;
            }
        }
    }

    private static bool CloseFamily(GameWorld world, NpcRecord a, NpcRecord b) =>
        (a.BirthHousehold is { } family && family == b.BirthHousehold) ||
        IsParent(world, a, b) || IsParent(world, b, a);

    private static bool IsParent(GameWorld world, NpcRecord parent, NpcRecord child) =>
        child.BirthHousehold is { } family &&
        world.Sim.Households.Any(h => h.Id == family && (h.Id == parent.Id || h.Partner == parent.Id));

    private static void SetHome(NpcRecord resident, Point home)
    {
        resident.Home = home;
        resident.Path = null;
    }
}
