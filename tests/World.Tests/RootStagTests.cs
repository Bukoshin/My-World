using World.Core.Sim;
using World.Core.Voxel;
using World.Persistence;
using Xunit;

namespace World.Tests;

public sealed class RootStagTests
{
    [Fact]
    public void RestoredForageEnablesOnePersistentPact()
    {
        using var dir = new TempDir();
        using var store = new SqliteWorldStore(dir.Db);
        var w = store.LoadOrCreate(42);
        var boss = Assert.Single(w.Sim.Creatures, c => c.Species == Species.RootStag);
        w.AddPlayer(1, "Alex", boss.Pos);
        var talk = new Command(1, 1, CommandKind.Interact, boss.Id, 0, 0);
        Assert.Equal(EditError.NoSupport, w.Apply(talk).Error);
        var command = 1;
        foreach (var p in RootStag.ForagePlots(w, boss))
        {
            Assert.Equal(Block.Dirt, w.World.GetBlock(p));
            Assert.True(w.Apply(new Command(1, ++command, CommandKind.Mine, p.X, p.Y, p.Z)).Applied);
            w.Inventories.Add(1, Block.Grass, 1);
            Assert.True(w.Apply(new Command(1, ++command, CommandKind.Place, p.X, p.Y, p.Z, Block.Grass)).Applied);
        }

        Assert.True(w.Apply(talk with { Id = ++command }).Applied);
        Assert.Equal(EditError.AlreadyBonded, w.Apply(talk with { Id = ++command }).Error);
        store.Commit(w);
        w = store.LoadOrCreate(42);
        Assert.Equal(1, Assert.Single(w.Sim.Creatures, c => c.Species == Species.RootStag).Owner);
        Assert.Equal(1, w.Inventories.Count(1, Block.RootShard));
    }

    [Fact]
    public void StampCanBeDodgedBeforeWinningTheFight()
    {
        using var dir = new TempDir();
        using var store = new SqliteWorldStore(dir.Db);
        var w = store.LoadOrCreate(42);
        var boss = Assert.Single(w.Sim.Creatures, c => c.Species == Species.RootStag);
        var p = w.AddPlayer(1, "Alex", boss.Pos);
        var hit = new Command(1, 1, CommandKind.HuntAnimal, boss.Id, 0, 0);
        Assert.True(w.Apply(hit).Applied);
        Assert.Equal(CrawlerMood.Windup, boss.Mood);
        p.X += 3;
        for (var i = 0; i < 5; i++) w.Step();
        Assert.Equal(100, p.Health);
        Assert.Equal(CrawlerMood.Recovering, boss.Mood);
        p.X = boss.X;

        for (var i = 2; i <= 7; i++)
        {
            while (boss.Mood == CrawlerMood.Windup || w.Tick < p.NextHuntTick) w.Step();
            Assert.True(w.Apply(hit with { Id = i }).Applied);
        }
        Assert.DoesNotContain(boss, w.Sim.Creatures);
        store.Commit(w);
        w = store.LoadOrCreate(42);
        Assert.DoesNotContain(w.Sim.Creatures, c => c.Species == Species.RootStag);
        Assert.Equal(1, w.Inventories.Count(1, Block.RootShard));
    }
}
