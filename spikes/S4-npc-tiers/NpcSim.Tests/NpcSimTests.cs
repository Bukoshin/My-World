using NpcSim;
using VoxelCore;
using Xunit;

public class NavAndPathTests
{
    [Fact]
    public void Trench_IsImpassable_BridgeIsWalkable()
    {
        var grid = new NavGrid(Worlds.Bridges(), 0, 0, 128, 31);
        Assert.Equal(NavGrid.NoGround, grid.StandHeight(61, 50));
        Assert.Equal(Worlds.GroundTop + 1, grid.StandHeight(61, Worlds.NearBridgeZ));
        Assert.False(grid.CanStep(59, 50, 60, 50));
    }

    [Fact]
    public void Path_UsesNearBridge_ThenFarBridgeAfterDestruction()
    {
        var world = Worlds.Bridges();
        var grid = new NavGrid(world, 0, 0, 128, 31);
        var path = Pathfinder.Find(grid, (30, 20), (90, 20));
        Assert.NotNull(path);
        Assert.Equal(61, path!.Count); // straight over the near bridge

        foreach (var (x, z) in Worlds.DestroyNearBridge(world)) grid.UpdateColumn(x, z);
        var detour = Pathfinder.Find(grid, (30, 20), (90, 20));
        Assert.NotNull(detour);
        Assert.Contains((61, Worlds.FarBridgeZ), detour!);
        Assert.Equal(60 + 2 * (Worlds.FarBridgeZ - 20) + 1, detour.Count);
    }

    [Fact]
    public void Step_LimitedToOneBlock()
    {
        var world = Worlds.Bridges();
        world.SetBlock(10, 10, 10, Block.Stone);                                       // 1 high: step
        world.SetBlock(20, 10, 10, Block.Stone); world.SetBlock(20, 11, 10, Block.Stone); // 2 high: wall
        var grid = new NavGrid(world, 0, 0, 128, 31);
        Assert.True(grid.CanStep(9, 10, 10, 10));
        Assert.False(grid.CanStep(19, 10, 20, 10));
    }

    [Fact]
    public void UnreachableGoal_ReturnsNullWithinBudget()
    {
        var world = Worlds.Bridges();
        Worlds.DestroyNearBridge(world);
        for (var x = Worlds.TrenchMinX; x <= Worlds.TrenchMaxX; x++) world.SetBlock(x, Worlds.GroundTop, Worlds.FarBridgeZ, Block.Air);
        var grid = new NavGrid(world, 0, 0, 128, 31);
        Assert.Null(Pathfinder.Find(grid, (30, 20), (90, 20)));
    }
}

public class TierTests
{
    private static (Simulation Sim, List<NpcRecord> Npcs) Create(int count, int maxActive)
    {
        var grid = new NavGrid(Worlds.Bridges(), 0, 0, 128, 31);
        var npcs = Population.Create(count, grid, 1);
        return (new Simulation(grid, npcs, 2) { MaxActive = maxActive }, npcs);
    }

    [Fact]
    public void TierSwitches_KeepEveryRecord()
    {
        var (sim, npcs) = Create(500, 50);
        var before = Population.Fingerprint(npcs);
        var rng = new Random(3);
        sim.Players.Add((10, 10));
        long witnessed = 0;
        for (var t = 0; t < 2000; t++)
        {
            sim.Players[0] = (Math.Clamp(sim.Players[0].X + rng.Next(-4, 5), 0, 127), Math.Clamp(sim.Players[0].Z + rng.Next(-4, 5), 0, 127));
            sim.UpdateTiers();
            sim.ActiveTick(5);
            if (t % 10 == 0) sim.EconomyTick();
            if (t % 100 == 0) witnessed += sim.Witness("seen", sim.Players[0].X, sim.Players[0].Z, -1, 1);
            Assert.True(sim.ActiveCount <= 50);
        }
        var after = Population.Fingerprint(npcs);
        Assert.Equal(before.Count, after.Count);
        Assert.Equal(before.Count, after.DistinctIds);
        Assert.Equal(before.Gold, after.Gold);
        Assert.Equal(before.Memories + witnessed, after.Memories);
        Assert.True(witnessed > 0);
    }

    [Fact]
    public void Hysteresis_NoFlappingBetweenRadii()
    {
        var (sim, npcs) = Create(1, 10);
        var npc = npcs[0];
        npc.X = 0; npc.Z = 0;
        sim.Players.Add((60, 0));
        sim.UpdateTiers();
        Assert.Equal(Tier.Active, npc.Tier);
        sim.Players[0] = (75, 0); // between promote 64 and demote 80
        sim.UpdateTiers();
        Assert.Equal(Tier.Active, npc.Tier);
        sim.Players[0] = (81, 0);
        sim.UpdateTiers();
        Assert.Equal(Tier.Abstract, npc.Tier);
        sim.Players[0] = (75, 0);
        sim.UpdateTiers();
        Assert.Equal(Tier.Abstract, npc.Tier);
    }

    [Fact]
    public void Cap_PrefersNearestAndSwapsOnlyWithMargin()
    {
        var (sim, npcs) = Create(3, 2);
        (npcs[0].X, npcs[1].X, npcs[2].X) = (10, 30, 50);
        foreach (var n in npcs) n.Z = 0;
        sim.Players.Add((0, 0));
        sim.UpdateTiers();
        Assert.Equal([Tier.Active, Tier.Active, Tier.Abstract], npcs.Select(n => n.Tier));

        npcs[2].X = 20; // 10 m closer than the farthest active: below the 16 m margin
        sim.UpdateTiers();
        Assert.Equal(Tier.Abstract, npcs[2].Tier);

        npcs[2].X = 5;  // 25 m closer: swap
        sim.UpdateTiers();
        Assert.Equal([Tier.Active, Tier.Abstract, Tier.Active], npcs.Select(n => n.Tier));
    }

    [Fact]
    public void BridgeDestroyed_InvalidatesPath_NpcArrivesViaDetour_AndRemembers()
    {
        var world = Worlds.Bridges();
        var grid = new NavGrid(world, 0, 0, 128, 31);
        var npc = new NpcRecord { Id = 1, Name = "Bauer", Job = Job.Farmer, Home = 0, X = 30, Z = 20, Tier = Tier.Active, Destination = (90, 20) };
        var sim = new Simulation(grid, [npc], 1) { PerceptionRadius = 40 };
        sim.Players.Add((61, 22));
        sim.ActiveTick();
        while (npc.X < 50) sim.ActiveTick();

        Assert.Equal(1, sim.TerrainChanged(Worlds.DestroyNearBridge(world)));
        Assert.Equal(1, sim.Witness("bridge_destroyed", 61, 20, -1, 8));
        sim.ActiveTick();
        Assert.NotNull(npc.Path);
        Assert.Contains((61, Worlds.FarBridgeZ), npc.Path!);

        for (var t = 0; t < 1000 && (npc.X, npc.Z) != (90, 20); t++) sim.ActiveTick();
        Assert.Equal((90, 20), (npc.X, npc.Z));

        sim.Players[0] = (1000, 1000); sim.UpdateTiers();
        sim.Players[0] = (90, 20); sim.UpdateTiers();
        Assert.Equal(Tier.Active, npc.Tier);
        Assert.Contains(npc.Memories, m => m.Kind == "bridge_destroyed" && m.SubjectId == -1);
    }

    [Fact]
    public void SearchBudget_IsRoundRobin_UnreachableGoalsDoNotStarveOthers()
    {
        var world = Worlds.Bridges();
        Worlds.DestroyNearBridge(world);
        for (var x = Worlds.TrenchMinX; x <= Worlds.TrenchMaxX; x++) world.SetBlock(x, Worlds.GroundTop, Worlds.FarBridgeZ, Block.Air);
        var grid = new NavGrid(world, 0, 0, 128, 31);
        var npcs = new List<NpcRecord>();
        for (var i = 0; i < 15; i++) // first in the list, goal on the other side of the trench: never reachable
            npcs.Add(new NpcRecord { Id = i, Name = $"U{i}", Job = Job.Farmer, Home = 0, X = 10, Z = 5 + i, Tier = Tier.Active, Destination = (100, 5 + i) });
        var late = new NpcRecord { Id = 99, Name = "Late", Job = Job.Farmer, Home = 0, X = 20, Z = 50, Tier = Tier.Active, Destination = (30, 50) };
        npcs.Add(late);
        var sim = new Simulation(grid, npcs, 1);
        for (var t = 0; t < 3; t++) sim.ActiveTick(maxSearches: 10);
        Assert.NotNull(late.Path); // served within two ticks despite 15 failing searches ahead of it
        Assert.All(npcs.Take(15), n => Assert.Equal((100, n.Z), n.Destination)); // unreachable errands are kept
    }

    [Fact]
    public void Economy_RunsForActiveAndAbstractAlike()
    {
        var grid = new NavGrid(Worlds.Bridges(), 0, 0, 128, 31);
        var a = new NpcRecord { Id = 1, Name = "A", Job = Job.Farmer, Home = 0, X = 10, Z = 10, Tier = Tier.Active };
        var b = new NpcRecord { Id = 2, Name = "B", Job = Job.Farmer, Home = 0, X = 12, Z = 10, Tier = Tier.Abstract };
        var sim = new Simulation(grid, [a, b], 1);
        for (var i = 0; i < 7; i++) sim.EconomyTick();
        Assert.Equal((b.Goods, b.Food), (a.Goods, a.Food));
        Assert.NotEqual(10, a.Food);
    }

    [Fact]
    public void Destination_SurvivesDemotion_PathDoesNot()
    {
        var grid = new NavGrid(Worlds.Bridges(), 0, 0, 128, 31);
        var npc = new NpcRecord { Id = 1, Name = "A", Job = Job.Farmer, Home = 0, X = 10, Z = 10, Destination = (40, 10) };
        var sim = new Simulation(grid, [npc], 1);
        sim.Players.Add((10, 10));
        sim.UpdateTiers();
        sim.ActiveTick();
        Assert.NotNull(npc.Path);
        sim.Players[0] = (1000, 1000);
        sim.UpdateTiers();
        Assert.Null(npc.Path);
        Assert.Equal((40, 10), npc.Destination);
        sim.Players[0] = (10, 10);
        sim.UpdateTiers();
        for (var t = 0; t < 100 && npc.Destination != null; t++) sim.ActiveTick();
        Assert.Equal((40, 10), (npc.X, npc.Z));
        Assert.Null(npc.Destination);
    }

    [Fact]
    public void Cap_GivesEveryPlayerAFairShare()
    {
        var grid = new NavGrid(Worlds.Bridges(), 0, 0, 128, 31);
        var npcs = new List<NpcRecord>();
        for (var i = 0; i < 50; i++) npcs.Add(new NpcRecord { Id = i, Name = $"T{i}", Job = Job.Farmer, Home = 0, X = 5 + i % 10, Z = 5 + i / 10 }); // crowd at player 0
        for (var i = 0; i < 3; i++) npcs.Add(new NpcRecord { Id = 100 + i, Name = $"F{i}", Job = Job.Farmer, Home = 0, X = 120, Z = 120 - i }); // few at player 1
        var sim = new Simulation(grid, npcs, 1) { MaxActive = 10 };
        sim.Players.Add((5, 5));
        sim.UpdateTiers(); // player 0 alone takes all 10 slots
        Assert.Equal(10, sim.ActiveCount);
        sim.Players.Add((120, 120));
        sim.UpdateTiers();
        Assert.Equal(10, sim.ActiveCount);
        Assert.Equal(3, npcs.Skip(50).Count(n => n.Tier == Tier.Active)); // share 5, only 3 in range
    }
}
