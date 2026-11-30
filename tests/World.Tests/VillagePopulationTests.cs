using World.Core.Sim;
using World.Core.Voxel;
using World.Persistence;
using Xunit;

namespace World.Tests;

public sealed class VillagePopulationTests
{
    [Fact]
    public void StartingVillage_GrowsThroughNormalSimulation()
    {
        var w = GameWorld.CreateNew(42);
        for (var i = 0; i < 1600 && w.Sim.Npcs.Count == 24; i++) w.Step();
        Assert.Contains(w.Sim.Households, h => h.Home != null);
        Assert.Contains(w.Sim.Npcs, n => n.IsChild(w.Tick));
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
