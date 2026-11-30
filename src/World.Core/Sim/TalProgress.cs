using World.Core.Voxel;

namespace World.Core.Sim;

public enum EncounterState : byte { Unavailable, Open, Bonded, Defeated }

public readonly record struct TalProgress(bool BridgeIntact, EncounterState Crawler, EncounterState RootStag)
{
    public static TalProgress Read(GameWorld world) => new(
        world.BlueprintOf(GameWorld.BridgeId).Blocks.All(b => world.World.GetBlock(b.Pos) == b.Block),
        Encounter(world, Species.Crawler, world.Sim.CrawlerDefeated, Block.CrawlerShell),
        Encounter(world, Species.RootStag, world.Sim.RootStagDefeated, Block.RootShard));

    private static EncounterState Encounter(GameWorld world, Species species, bool defeated, ushort reward)
    {
        var creature = world.Sim.Creatures.FirstOrDefault(c => c.Species == species);
        if (creature != null) return creature.Owner == null ? EncounterState.Open : EncounterState.Bonded;
        // Previous previews already saved these unique rewards but had no explicit victory marker.
        return defeated || world.Inventories.All().Any(item => item.Block == reward && item.Count > 0)
            ? EncounterState.Defeated : EncounterState.Unavailable;
    }
}
