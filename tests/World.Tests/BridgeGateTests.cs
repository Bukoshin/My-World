using World.Core.Dialog;
using World.Core.Scenarios;
using World.Core.Sim;
using World.Core.Voxel;
using Xunit;

namespace World.Tests;

/// <summary>Runs the gate scenario once and records what happened, for the step-by-step tests below.</summary>
public sealed class GateRun
{
    public const int Ticks = 1600;

    public GateRun()
    {
        W = GameWorld.CreateNew(42);
        BridgeGate.Setup(W);
        var g = W.World.Generator;
        var wood = BridgeGate.WoodUnits(W);
        var farmers = W.Sim.Npcs.Where(n => n.Job == Job.Farmer).Select(n => n.Id).ToHashSet();
        var invalidated = new HashSet<int>();
        W.BlockChanged += (actor, pos, before, after) =>
        {
            if (actor == BridgeGate.Alex) Edits.Add((W.Tick, actor, pos, before, after));
            else if (W.Npc(actor) is { Job: Job.Builder } && after == Block.Planks) BuilderPlacements++;
        };
        for (var t = 0; t < Ticks; t++)
        {
            var wasDamaged = W.StructureStateOf(GameWorld.BridgeId).Damaged;
            var pathsBefore = W.Sim.Npcs.Where(n => n.Path != null).Select(n => n.Id).ToHashSet();
            BridgeGate.Step(W);
            var damaged = W.StructureStateOf(GameWorld.BridgeId).Damaged;
            if (damaged && !wasDamaged) BrokenTick = W.Tick;
            if (!damaged && wasDamaged) RepairedTick = W.Tick;

            // Invariants, every tick.
            Assert.Equal(wood, BridgeGate.WoodUnits(W));
            foreach (var n in W.Sim.Npcs)
            {
                Assert.True(W.Nav.IsWalkable(n.Pos), $"{n.Name} stands in an unwalkable column at tick {W.Tick}");
                if (!farmers.Contains(n.Id) || !g.IsRiver(n.X, n.Z)) continue;
                var crossing = g.IsFord(n.X, n.Z) ? "ford" : "bridge";
                Crossings.Add((W.Tick, n.Id, crossing, damaged));
            }
            if (ImpassableTick == 0 && !BridgePassable(W)) ImpassableTick = W.Tick;
            if (ImpassableTick > 0 && ReplannedTick == 0)
            {
                // Paths dropped when the bridge became impassable, and how long until all of them are replanned.
                if (W.Tick == ImpassableTick) invalidated = pathsBefore.Where(id => W.Npc(id)!.Path == null && W.Npc(id)!.Goal != null && W.Npc(id)!.Pos != W.Npc(id)!.Goal).ToHashSet();
                else if (invalidated.All(id => W.Npc(id)!.Path != null || W.Npc(id)!.Pos == W.Npc(id)!.Goal)) ReplannedTick = W.Tick;
                Invalidated = invalidated.Count;
            }
        }
    }

    /// <summary>Can one walk across the deck strip (BFS over the 3 rows)?</summary>
    private static bool BridgePassable(GameWorld w)
    {
        var g = w.World.Generator;
        var open = new Queue<Point>();
        var seen = new HashSet<Point>();
        for (var z = ValleyGenerator.BridgeZ - 1; z <= ValleyGenerator.BridgeZ + 1; z++) { open.Enqueue(new Point(g.BridgeMinX, z)); seen.Add(new Point(g.BridgeMinX, z)); }
        while (open.TryDequeue(out var p))
        {
            if (p.X == g.BridgeMaxX) return true;
            foreach (var q in new[] { p with { X = p.X + 1 }, p with { X = p.X - 1 }, p with { Z = p.Z + 1 }, p with { Z = p.Z - 1 } })
                if (q.X >= g.BridgeMinX && q.X <= g.BridgeMaxX && Math.Abs(q.Z - ValleyGenerator.BridgeZ) <= 1 && w.Nav.CanStep(p, q) && seen.Add(q)) open.Enqueue(q);
        }
        return false;
    }

    public GameWorld W { get; }
    public long ImpassableTick { get; private set; }
    public long BrokenTick { get; }
    public long RepairedTick { get; }
    public long ReplannedTick { get; }
    public int Invalidated { get; }
    public int BuilderPlacements { get; private set; }
    public List<(long Tick, int Actor, BlockPos Pos, ushort Before, ushort After)> Edits { get; } = new();
    public List<(long Tick, int Npc, string Where, bool WhileBroken)> Crossings { get; } = new();
}

public class BridgeGateTests(GateRun run) : IClassFixture<GateRun>
{
    private GameWorld W => run.W;

    [Fact]
    public void Builder_MinesReplacementBlockBeforeRestoringBlueprint()
    {
        var w = GameWorld.CreateNew(42);
        BridgeGate.Setup(w);
        var target = BridgeGate.Targets(w.World.Generator).First();
        w.Inventories.Add(BridgeGate.Alex, Block.Stone, 1);
        var mine = new Command(BridgeGate.Alex, 1, CommandKind.Mine, target.X, target.Y, target.Z);
        Assert.True(w.Apply(mine).Applied);
        Assert.True(w.Apply(mine with { Id = 2, Kind = CommandKind.Place, Block = Block.Stone }).Applied);
        w.MovePlayer(BridgeGate.Alex, new Point(430, 490));

        for (var i = 0; i < 4000 && w.World.GetBlock(target) != Block.Planks; i++)
            w.Step();

        Assert.Equal(Block.Planks, w.World.GetBlock(target));
        Assert.Empty(w.Sim.RepairTasks);
        Assert.Equal(1, w.Sim.Npcs.Where(n => n.Job == Job.Builder).Sum(n => w.Inventories.Count(n.Id, Block.Stone)));
    }

    [Fact]
    public void Step1_PlayerDestroysBridge_WithTheSameRulesAsEveryone()
    {
        Assert.Equal(6, run.Edits.Count(e => e.Before == Block.Planks && e.After == Block.Air));
        Assert.True(run.BrokenTick > BridgeGate.DestroyTick - 1);
        Assert.Equal(6, W.Inventories.Count(BridgeGate.Alex, Block.Planks)); // Alex kept the planks
        Assert.All(W.Commands.All().Where(c => c.Player == BridgeGate.Alex && c.Result.Applied), c => Assert.Equal(EditError.None, c.Result.Error));
    }

    [Fact]
    public void Step2_WitnessRemembersCulprit_WithStableEventId()
    {
        var fisher = W.Sim.Npcs.Single(n => n.Name.StartsWith("Fischer"));
        var memory = fisher.Memories.First(m => m.Kind == MemoryKind.WitnessedDamage);
        Assert.Equal(BridgeGate.Alex, memory.Culprit);
        var e = W.Events.Single(x => x.Id == memory.EventId);
        Assert.Equal(EventKind.StructureDamaged, e.Kind);
        Assert.Equal(BridgeGate.Alex, e.Actor);
        Assert.Single(fisher.Memories, m => m.Kind == MemoryKind.WitnessedDamage); // six blocks, one memory per incident
        // NPCs that only came by later know about the damage, but not who did it.
        Assert.Contains(W.Sim.Npcs, n => n.Memories.Any(m => m.Kind == MemoryKind.FoundDamage && m.Culprit == null));
    }

    [Fact]
    public void Step3_VillagePlansRepair_AndProcuresWood()
    {
        var g = W.World.Generator;
        var cutTrees = g.Trees().Count(t => W.Village.TreeRemaining(t).All(b => b.Block != Block.Log));
        Assert.True(cutTrees >= 1, "a woodcutter felled a tree");
        Assert.True(ValleySetup.StartPlanks < 6, "the stock alone was not enough, so the chain was needed");
        Assert.Empty(W.Sim.RepairTasks); // closed after the repair
        Assert.True(W.Sim.NextTaskId == 2, "exactly one repair task was created");
    }

    [Fact]
    public void Step4_NpcsDetourOverTheFord_AndReplanQuickly()
    {
        var whileBroken = run.Crossings.Where(c => c.Tick > run.ImpassableTick && c.Tick < run.RepairedTick).ToList();
        Assert.NotEmpty(whileBroken);
        Assert.All(whileBroken, c => Assert.Equal("ford", c.Where));
        Assert.True(run.Invalidated > 0, "some paths crossed the bridge when it broke");
        var seconds = (run.ReplannedTick - run.ImpassableTick) * Village.SecondsPerStep;
        Assert.True(seconds <= 1.0, $"replanning took {seconds} s of game time");
    }

    [Fact]
    public void Step5_BuilderRepairsWithPlayerRules_AndNpcsUseTheBridgeAgain()
    {
        Assert.True(run.RepairedTick > run.BrokenTick);
        Assert.Empty(W.MissingBlocks(GameWorld.BridgeId));
        Assert.Equal(6, run.BuilderPlacements); // every plank went through TryPlace
        var repaired = W.Events.Single(e => e.Kind == EventKind.StructureRepaired);
        Assert.Equal(Job.Builder, W.Npc(repaired.Actor)!.Job);
        Assert.Contains(run.Crossings, c => c.Tick > run.RepairedTick && c.Where == "bridge");
    }

    [Fact]
    public void Step6_FallbackDialog_MatchesTheStoredMemory()
    {
        var fisher = W.Sim.Npcs.Single(n => n.Name.StartsWith("Fischer"));
        var answer = FallbackDialog.Answer(W, fisher, "Was ist mit der Brücke passiert?");
        Assert.Contains("Alex", answer);
        Assert.Contains("Brücke", answer);
        Assert.Contains("repariert", answer);
        var stranger = W.Sim.Npcs.First(n => n.Memories.Count == 0);
        Assert.DoesNotContain("Alex", FallbackDialog.Answer(W, stranger, "Was ist passiert?"));
        Assert.All(FallbackDialog.Facts(W, fisher), f => Assert.Contains(W.Events, e => e.Id == f.EventId));
    }
}
