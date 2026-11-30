using World.Core.Nav;

namespace World.Core.Sim;

/// <summary>Wild adults can have offspring. An extinct population cannot reseed itself.</summary>
internal static class WildlifePopulation
{
    internal const int BirthInterval = 1800;
    internal const int MaturityAge = 1800;

    internal static void Step(GameWorld world)
    {
        if (world.Tick == 0 || world.Tick % BirthInterval != 0) return;
        Breed(world, Species.Deer, capacity: 12);
        Breed(world, Species.Wolf, capacity: 8);
    }

    private static void Breed(GameWorld world, Species species, int capacity)
    {
        var wild = world.Sim.Creatures.Where(c => c.Species == species && c.Owner == null).ToArray();
        if (wild.Length >= capacity) return;
        var adults = wild.Where(c => c.BornTick == 0 || world.Tick - c.BornTick >= MaturityAge)
            .OrderBy(c => c.Id).ToArray();
        foreach (var parent in adults)
        {
            if (!adults.Any(other => other.Id > parent.Id && parent.Pos.Chebyshev(other.Pos) <= 16)) continue;
            if (world.StandHeight(parent.Pos) == Walkability.NoGround) continue;

            world.Sim.Creatures.Add(new CreatureRecord
            {
                Id = world.Sim.NextCreatureId++, Species = species, Home = parent.Home,
                X = parent.X, Z = parent.Z, BornTick = world.Tick,
            });
            return;
        }
    }
}
