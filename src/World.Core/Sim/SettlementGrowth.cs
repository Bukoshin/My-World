using World.Core.Voxel;

namespace World.Core.Sim;

public enum SettlementRank : byte { Village, Settlement, Town }

/// <summary>Population and completed civic buildings determine the settlement's current rank.</summary>
public static class SettlementGrowth
{
    public static bool HasWatchpost(GameWorld world) => HasRoof(world, world.Sim.WatchpostRoof, Block.Log);

    public static int FoodCapacity(GameWorld world) => HasGranary(world) ? 120 : 60;

    public static SettlementRank Rank(GameWorld world)
    {
        if (!HasGranary(world) || !MeetsSize(world, 28, 4)) return SettlementRank.Village;
        return HasRoof(world, world.Sim.TownHallRoof, Block.Log) && MeetsSize(world, 40, 10)
            ? SettlementRank.Town : SettlementRank.Settlement;
    }

    internal static void Step(GameWorld world)
    {
        if (world.Sim.GranaryRoof == null && MeetsSize(world, 28, 4))
            world.Sim.GranaryRoof = VillageBuildings.BuildService(world, townHall: false);

        if (world.Sim.TownHallRoof == null && HasGranary(world) &&
            MeetsSize(world, 40, 10))
            world.Sim.TownHallRoof = VillageBuildings.BuildService(world, townHall: true);

        if (world.Sim.WatchpostRoof == null && Rank(world) != SettlementRank.Village)
            world.Sim.WatchpostRoof = VillageBuildings.BuildWatchpost(world);

        world.Sim.StoredFood = Math.Min(world.Sim.StoredFood, FoodCapacity(world));
    }

    private static bool MeetsSize(GameWorld world, int residents, int homes) =>
        world.Sim.Npcs.Count >= residents && world.Sim.Households.Count(h => h.Home != null) >= homes;

    private static bool HasGranary(GameWorld world) => HasRoof(world, world.Sim.GranaryRoof, Block.Thatch);

    private static bool HasRoof(GameWorld world, BlockPos? marker, ushort material) =>
        marker is { } p && world.World.GetBlock(p) == material &&
        world.World.GetBlock(p with { Y = p.Y - 1 }) == Block.Log;
}
