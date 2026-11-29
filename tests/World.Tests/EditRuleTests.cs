using World.Core.Sim;
using World.Core.Voxel;
using Xunit;

namespace World.Tests;

public class EditRuleTests
{
    private static (GameWorld W, PlayerState P, int Y) Setup()
    {
        var w = GameWorld.CreateNew(42);
        w.Sim.Npcs.Clear(); // no NPCs in the way
        var g = w.World.Generator;
        var at = new Point(g.BridgeMinX - 20, 560);
        var p = w.AddPlayer(1, "Alex", at);
        return (w, p, w.StandHeight(at));
    }

    [Fact]
    public void Mine_ThenPlace_MovesTheBlock()
    {
        var (w, p, y) = Setup();
        var target = new BlockPos(p.X + 2, y - 1, p.Z);
        var before = w.World.GetBlock(target);
        Assert.Equal(EditError.None, w.TryMine(1, target));
        Assert.Equal(1, w.Inventories.Count(1, before));
        Assert.Equal(EditError.None, w.TryPlace(1, target, before));
        Assert.Equal(0, w.Inventories.Count(1, before));
        Assert.Equal(before, w.World.GetBlock(target));
    }

    [Fact]
    public void MineOwnGround_LowersStandingHeightAndGrantsBlock()
    {
        var (w, p, y) = Setup();
        var ground = new BlockPos(p.X, y - 1, p.Z);
        var block = w.World.GetBlock(ground);
        Assert.True(w.Apply(new Command(1, 1, CommandKind.Mine, ground.X, ground.Y, ground.Z)).Applied);
        Assert.Equal(Block.Air, w.World.GetBlock(ground));
        Assert.Equal(y - 1, w.StandHeight(new Point(p.X, p.Z)));
        Assert.Equal(1, w.Inventories.Count(1, block));
    }

    [Fact]
    public void Rules_RejectInvalidEdits()
    {
        var (w, p, y) = Setup();
        Assert.Equal(EditError.OutOfReach, w.TryMine(1, new BlockPos(p.X + 9, y - 1, p.Z)));
        Assert.Equal(EditError.OutOfReach, w.TryMine(1, new BlockPos(p.X, y - 8, p.Z + 1)));
        w.AddPlayer(2, "Bea", new Point(p.X + 1, p.Z));
        var otherGround = new BlockPos(p.X + 1, w.StandHeight(new Point(p.X + 1, p.Z)) - 1, p.Z);
        Assert.Equal(EditError.Occupied, w.TryMine(1, otherGround));
        w.MovePlayer(2, new Point(p.X + 4, p.Z));
        Assert.Equal(EditError.NotMineable, w.TryMine(1, new BlockPos(p.X + 1, y + 3, p.Z))); // air
        Assert.Equal(EditError.NoItem, w.TryPlace(1, new BlockPos(p.X + 1, y, p.Z), Block.Planks));
        w.Inventories.Add(1, Block.Planks, 1);
        w.Inventories.Add(1, Block.Water, 1);
        Assert.Equal(EditError.NotPlaceable, w.TryPlace(1, new BlockPos(p.X + 1, y, p.Z), Block.Water));
        Assert.Equal(EditError.NoSupport, w.TryPlace(1, new BlockPos(p.X + 1, y + 3, p.Z), Block.Planks)); // floating
        Assert.Equal(EditError.Occupied, w.TryPlace(1, new BlockPos(p.X, y, p.Z), Block.Planks)); // own feet
        Assert.Equal(EditError.NotEmpty, w.TryPlace(1, new BlockPos(p.X + 1, y - 1, p.Z), Block.Planks));
        Assert.Equal(EditError.None, w.TryPlace(1, new BlockPos(p.X + 1, y, p.Z), Block.Planks));
    }

    [Fact]
    public void Commands_AreIdempotent_AndRejectInvalidIds()
    {
        var (w, p, y) = Setup();
        var mine = new Command(1, 1, CommandKind.Mine, p.X + 2, y - 1, p.Z);
        Assert.True(w.Apply(mine).Applied);
        var again = w.Apply(mine);
        Assert.True(again.Duplicate && again.Applied);
        Assert.Equal(1, w.Inventories.Of(1).Values.Sum()); // no second effect
        Assert.True(w.Apply(mine with { Id = 0 }).Invalid);
        Assert.True(w.Apply(mine with { Player = -3 }).Invalid);
        Assert.Equal(EditError.UnknownActor, w.Apply(mine with { Player = 7 }).Error);
        for (var id = 2; id < 2 + CommandLog.Window + 5; id++) w.Apply(new Command(1, id, CommandKind.Mine, p.X + 9, y, p.Z));
        Assert.True(w.Apply(mine).Expired); // outside the journal window: resync, no invented result
    }
}
