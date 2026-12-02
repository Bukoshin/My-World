using World.Core.Nav;

namespace World.Core.Sim;

/// <summary>Animals assigned to an intact pen can produce offspring under their shared owner.</summary>
internal static class LivestockPopulation
{
    internal const int BirthInterval = 600;
    internal const int MaturityAge = 600;

    internal static void Step(GameWorld world)
    {
        if (world.Tick == 0 || world.Tick % BirthInterval != 0 || !AnimalPen.IsIntact(world)) return;
        Breed(world, Species.Chicken, capacity: 8);
        Breed(world, Species.Sheep, capacity: 6);
    }

    private static void Breed(GameWorld world, Species species, int capacity)
    {
        var inPen = world.Sim.Creatures.Where(c => c.Species == species && AnimalPen.Contains(world, c.Pos)).ToArray();
        if (inPen.Length >= capacity) return;
        var parent = inPen.Where(c => c.Owner != null && c.PenResident && !c.Following && !c.IsJuvenile(world.Tick) &&
            world.StandHeight(c.Pos) != Walkability.NoGround)
            .OrderBy(c => c.Id).GroupBy(c => c.Owner).FirstOrDefault(group => group.Count() >= 2)?.First();
        if (parent == null) return;

        world.Sim.Creatures.Add(new CreatureRecord
        {
            Id = world.Sim.NextCreatureId++, Species = species, Owner = parent.Owner,
            Home = AnimalPen.Home(world), PenResident = true,
            X = parent.X, Z = parent.Z, BornTick = world.Tick, Bond = Creatures.ClaimBond,
        });
    }
}
