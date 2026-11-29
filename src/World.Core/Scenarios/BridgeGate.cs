using World.Core.Sim;
using World.Core.Voxel;

namespace World.Core.Scenarios;

/// <summary>
/// The gate scenario of the vertical slice (ROADMAP phase 2), scripted and deterministic:
/// player "Alex" destroys the middle of the bridge, the village notices, plans, fetches wood and
/// repairs, NPCs detour over the ford meanwhile. All player input goes through <see cref="GameWorld.Apply"/>.
/// The driver keeps no state of its own (everything is derived from the world), so it continues
/// correctly after a restart.
/// </summary>
public static class BridgeGate
{
    public const int Alex = 1;
    public const int Bea = 2;
    public const int DestroyTick = 60;

    public static void Setup(GameWorld w)
    {
        var g = w.World.Generator;
        w.AddPlayer(Alex, "Alex", new Point(g.BridgeMinX + 2, ValleyGenerator.BridgeZ));
        w.AddPlayer(Bea, "Bea", ValleySetup.VillageCenter(g));
    }

    /// <summary>The six planks Alex removes: two columns across the full width, so the bridge is impassable.</summary>
    public static IEnumerable<BlockPos> Targets(ValleyGenerator g)
    {
        var mid = (g.BridgeMinX + g.BridgeMaxX) / 2;
        for (var z = ValleyGenerator.BridgeZ - 1; z <= ValleyGenerator.BridgeZ + 1; z++)
        for (var x = mid; x <= mid + 1; x++)
            yield return new BlockPos(x, ValleyGenerator.BankTop, z);
    }

    /// <summary>Player input for this tick, then one simulation step.</summary>
    public static void Step(GameWorld w)
    {
        var alex = w.Player(Alex)!;
        var g = w.World.Generator;
        if (w.Tick >= DestroyTick && w.Inventories.Count(Alex, Block.Planks) < 6)
        {
            // One mine command per tick, like a player clicking. Occupied (an NPC on the plank) is simply retried later.
            var target = Targets(g).FirstOrDefault(p => w.World.GetBlock(p) == Block.Planks);
            if (target != default) w.Apply(new Command(Alex, w.Commands.LastId(Alex) + 1, CommandKind.Mine, target.X, target.Y, target.Z));
        }
        else if (w.Inventories.Count(Alex, Block.Planks) >= 6 && alex.X != g.BridgeMinX - 6)
            w.MovePlayer(Alex, new Point(g.BridgeMinX - 6, ValleyGenerator.BridgeZ - 4)); // steps off the bridge, keeps the planks
        w.Step();
    }

    /// <summary>All wood in the world (trees and bridge) and in inventories, in plank units. Constant: wood is only moved or sawn.</summary>
    public static long WoodUnits(GameWorld w)
    {
        long units = 0;
        foreach (var t in w.World.Generator.Trees())
            foreach (var (p, b) in w.World.Generator.TreeBlocks(t))
                if (b == Block.Log && w.World.GetBlock(p) == Block.Log) units += Village.PlanksPerLog;
        foreach (var tree in w.Sim.FelledTrees)
        foreach (var pos in tree.Segments)
            if (w.World.GetBlock(pos) == Block.FallenLog) units += Village.PlanksPerLog;
        foreach (var (p, _) in w.BlueprintOf(GameWorld.BridgeId).Blocks)
            if (w.World.GetBlock(p) == Block.Planks) units++;
        foreach (var (_, b, n) in w.Inventories.All())
            units += b == Block.Log ? (long)n * Village.PlanksPerLog : b == Block.Planks ? n : 0;
        return units;
    }
}
