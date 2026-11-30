using World.Core.Sim;
using World.Core.Voxel;
using World.Persistence;
using Xunit;

namespace World.Tests;

public sealed class SettlementDefenseTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RealPackRaidsAcrossTheBridgeUnlessPlayerDefends(bool defended)
    {
        using var dir = new TempDir();
        using var store = new SqliteWorldStore(dir.Db);
        var w = store.LoadOrCreate(42);
        w.Sim.StoredFood = 20;
        w.Sim.Tick = SettlementDefense.RaidInterval;
        var pack = w.Sim.Creatures.Where(c => c.Species == Species.Wolf).ToArray();
        foreach (var wolf in pack) wolf.Timer = Creatures.WolfHungerSteps;
        if (defended) w.AddPlayer(1, "Alex", w.Village.StockpileSpot);

        SettlementDefense.Step(w, null);
        Assert.Equal(RaidStatus.Approaching, w.Sim.LastRaidStatus);
        Assert.Equal(pack.Select(c => c.Id).Order(), w.Sim.WolfRaid!.Wolves.Order());
        store.Commit(w);
        w = store.LoadOrCreate(42);
        while (w.Sim.WolfRaid != null && w.Tick <= SettlementDefense.RaidInterval + 500)
        {
            w.Sim.Tick++;
            SettlementDefense.Step(w, null);
        }
        Assert.Equal(defended ? RaidStatus.Defended : RaidStatus.Raided, w.Sim.LastRaidStatus);
        Assert.Equal(defended ? 20 : 12, w.Sim.StoredFood);
        Assert.Equal(2, w.Sim.Creatures.Count(c => c.Species == Species.Wolf));
    }

    [Fact]
    public void ASettlementAssignsAdultsToGuardItsStockpile()
    {
        var w = GameWorld.CreateNew(42);
        var post = w.Village.StockpileSpot;
        for (var i = 0; i < 4; i++)
        {
            w.Sim.Npcs.Add(new NpcRecord { Id = 1100 + i, X = post.X, Z = post.Z, Job = Job.Villager });
            w.Sim.Households.Add(new HouseholdRecord { Id = i, Home = post });
        }
        SettlementGrowth.Step(w);
        Assert.Equal(SettlementRank.Settlement, SettlementGrowth.Rank(w));
        var wolves = w.Sim.Creatures.Where(c => c.Species == Species.Wolf).ToArray();
        foreach (var wolf in wolves)
        {
            (wolf.X, wolf.Z) = (post.X, post.Z);
            wolf.Timer = Creatures.WolfHungerSteps;
        }

        w.Sim.StoredFood = 20;
        w.Sim.Tick = SettlementDefense.RaidInterval;
        SettlementDefense.Step(w, new HashSet<int>());
        Assert.True(SettlementGrowth.HasWatchpost(w));
        Assert.Equal(2, w.Sim.WolfRaid!.Guards.Count);
        w.Sim.Tick += 4;
        SettlementDefense.Step(w, new HashSet<int>());
        Assert.Equal(RaidStatus.Defended, w.Sim.LastRaidStatus);
        Assert.Equal(20, w.Sim.StoredFood);
        Assert.All(wolves, wolf => Assert.Equal(Creatures.FleeSteps, wolf.Fleeing));
    }

    [Fact]
    public void ExtinctPackCannotGenerateAnAttack()
    {
        var w = GameWorld.CreateNew(42);
        w.Sim.Creatures.RemoveAll(c => c.Species == Species.Wolf);
        w.Sim.StoredFood = 20;
        w.Sim.Tick = SettlementDefense.RaidInterval;
        SettlementDefense.Step(w, null);
        Assert.Null(w.Sim.WolfRaid);
        Assert.Equal(RaidStatus.None, w.Sim.LastRaidStatus);
    }
}
