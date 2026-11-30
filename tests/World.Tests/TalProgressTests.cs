using World.Core.Sim;
using World.Core.Voxel;
using Xunit;

namespace World.Tests;

public sealed class TalProgressTests
{
    [Fact]
    public void LanClientsSeeRealDamageAndEncounterOutcomes()
    {
        using var f = new NetFixture(stepEvery: 1_000_000);
        var a = f.Join(1, "Alex");
        var b = f.Join(2, "Bea");
        f.Run(until: () => a.Progress.RootStag == EncounterState.Open && b.Progress.BridgeIntact);
        Assert.Equal(new TalProgress(true, EncounterState.Open, EncounterState.Open), a.Progress);
        Assert.Equal(a.Progress, b.Progress);

        var w = f.Server.World;
        var bridge = w.BlueprintOf(GameWorld.BridgeId).Blocks[0].Pos;
        w.World.SetBlock(bridge.X, bridge.Y, bridge.Z, Block.Air);
        w.Sim.Creatures.Single(c => c.Species == Species.Crawler).Owner = 1;
        w.Sim.Creatures.RemoveAll(c => c.Species == Species.RootStag);
        w.Inventories.Add(1, Block.RootShard, 1); // Save from before the explicit victory marker.
        var expected = new TalProgress(false, EncounterState.Bonded, EncounterState.Defeated);
        f.Run(until: () => a.Progress == expected && b.Progress == expected);
        f.Store.Commit(w);

        f.CrashAndRestart(stepEvery: 1_000_000);
        Assert.Equal(expected, TalProgress.Read(f.Server.World));
    }
}
