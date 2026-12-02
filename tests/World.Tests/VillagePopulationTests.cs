using World.Core.Sim;
using World.Core.Voxel;
using World.Persistence;
using Xunit;

namespace World.Tests;

public sealed class VillagePopulationTests
{
    [Fact]
    public void SettlementRank_RequiresPopulationHousingAndRealBuildings()
    {
        using var dir = new TempDir();
        using var store = new SqliteWorldStore(dir.Db);
        var w = store.LoadOrCreate(42);
        var center = ValleySetup.StartingPoint(w);
        Assert.Equal(SettlementRank.Village, SettlementGrowth.Rank(w));
        for (var i = 0; i < 16; i++)
            w.Sim.Npcs.Add(new NpcRecord { Id = 1100 + i, X = center.X, Z = center.Z });

        w.Sim.StoredFood = 60;
        SettlementGrowth.Step(w);
        Assert.Null(w.Sim.GranaryRoof); // Population alone is insufficient.
        for (var i = 0; i < 4; i++)
            w.Sim.Households.Add(new HouseholdRecord { Id = i, Home = center with { X = center.X + i } });

        w.Sim.StoredFood = 20;
        SettlementGrowth.Step(w);
        Assert.Equal(SettlementRank.Settlement, SettlementGrowth.Rank(w));
        Assert.Equal(120, SettlementGrowth.FoodCapacity(w));
        Assert.Null(w.Sim.TownHallRoof);

        for (var i = 4; i < 10; i++)
            w.Sim.Households.Add(new HouseholdRecord { Id = i, Home = center with { X = center.X + i } });
        w.Sim.StoredFood = 70;
        SettlementGrowth.Step(w);
        Assert.Equal(SettlementRank.Town, SettlementGrowth.Rank(w));
        store.Commit(w);
        w = store.LoadOrCreate(42);
        Assert.Equal(SettlementRank.Town, SettlementGrowth.Rank(w));
        var roof = w.Sim.GranaryRoof!.Value;
        w.World.SetBlock(roof.X, roof.Y, roof.Z, Block.Air);
        SettlementGrowth.Step(w);
        Assert.Equal(SettlementRank.Village, SettlementGrowth.Rank(w));
        Assert.Equal(60, w.Sim.StoredFood);
    }

    [Fact]
    public void StartingVillage_GrowsThroughNormalSimulation()
    {
        var w = GameWorld.CreateNew(42);
        for (var i = 0; i < 1600 && w.Sim.Npcs.Count == 24; i++) w.Step();
        Assert.Contains(w.Sim.Households, h => h.Home != null);
        Assert.Contains(w.Sim.Npcs, n => n.IsChild(w.Tick));
        for (var i = 0; i < 7200 && SettlementGrowth.Rank(w) != SettlementRank.Town; i++) w.Step();
        Assert.True(SettlementGrowth.Rank(w) == SettlementRank.Town, $"Residents={w.Sim.Npcs.Count}, families={w.Sim.Households.Count}, homes={w.Sim.Households.Count(h => h.Home != null)}, food={w.Sim.StoredFood}, farmers={string.Join(',', w.Sim.Npcs.Where(n => n.Job == Job.Farmer).Select(n => n.Phase))}");
    }

    [Fact]
    public void Family_BuildsAroundPlayerEditsAndHasAChildAfterRestart()
    {
        using var dir = new TempDir();
        using var store = new SqliteWorldStore(dir.Db);
        var w = store.LoadOrCreate(42);
        var center = ValleySetup.VillageCenter(w.World.Generator);
        var a = w.Sim.Npcs[0];
        var b = w.Sim.Npcs[1];
        w.Sim.Npcs.RemoveRange(2, w.Sim.Npcs.Count - 2);
        (a.X, a.Z, b.X, b.Z) = (center.X, center.Z, center.X + 1, center.Z);

        var reserved = new Point(center.X - 25, center.Z - 27);
        var editedY = w.World.Generator.SurfaceHeight(reserved.X, reserved.Z);
        w.World.SetBlock(reserved.X, editedY, reserved.Z, Block.Planks);
        for (var i = 1; i <= 4; i++)
        {
            w.Sim.Tick = i * VillagePopulation.CheckInterval;
            VillagePopulation.Step(w);
        }

        var family = Assert.Single(w.Sim.Households);
        Assert.Equal(b.Id, a.Partner);
        Assert.Null(family.Home);
        w.Sim.StoredFood = 6;
        VillagePopulation.Step(w);
        Assert.NotNull(family.Home);
        Assert.Equal(Block.Planks, w.World.GetBlock(reserved.X, editedY, reserved.Z));
        Assert.Equal(family.Home, a.Home);
        Assert.Equal(family.Home, b.Home);

        store.Commit(w);
        w = store.LoadOrCreate(42);
        family = Assert.Single(w.Sim.Households);
        w.Sim.Tick = family.NextBirthTick;
        VillagePopulation.Step(w);
        var child = Assert.Single(w.Sim.Npcs, n => n.BornTick != null);
        Assert.Equal(family.Id, child.BirthHousehold);
        Assert.True(child.IsChild(w.Tick));
        Assert.False(child.IsChild(w.Tick + VillagePopulation.AdultAge));
        Assert.Equal(0, w.Sim.StoredFood);
        VillagePopulation.Step(w);
        Assert.Equal(3, w.Sim.Npcs.Count);
        store.Commit(w);
        Assert.Equal(child.Id, Assert.Single(store.LoadOrCreate(42).Sim.Npcs, n => n.BornTick != null).Id);
    }
}
