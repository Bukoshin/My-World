using World.Core.Nav;
using World.Core.Sim;
using World.Core.Voxel;
using World.Net;
using Xunit;

namespace World.Tests;

public class TreeFallNetworkTests
{
    [Fact]
    public void BlockedFall_LeavesTheTreeAndInventoryUnchanged()
    {
        var w = GameWorld.CreateNew(42);
        w.Sim.Npcs.Clear();
        var generator = w.World.Generator;
        var tree = generator.Trees().First();
        var source = generator.TreeBlocks(tree).ToList();
        var root = source[0].Pos;
        var at = Enumerable.Range(2, 5).Select(dx => new Point(tree.X - dx, tree.Z))
            .First(p => w.StandHeight(p) != Walkability.NoGround);
        w.AddPlayer(1, "Alex", at);

        Point[] directions = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];
        foreach (var direction in directions)
        {
            var column = new Point(root.X + direction.X, root.Z + direction.Z);
            w.World.SetBlock(column.X, root.Y + 3, column.Z, Block.Stone);
            w.Nav.UpdateColumn(column);
        }

        var before = StateCodec.Hash(w);
        var emitted = false;
        w.TreeFelled += (_, _, _) => emitted = true;
        Assert.Equal(EditError.NoSupport, w.TryMine(1, root));
        Assert.False(emitted);
        Assert.Equal(before, StateCodec.Hash(w));
        Assert.Empty(w.Sim.FelledTrees);
    }

    [Theory]
    [InlineData(false, 4)]
    [InlineData(true, 5)]
    public void FallCueAndSettledWood_ArePublishedOnlyAfterCommit(bool atFord, int expectedSegments)
    {
        using var f = new NetFixture();
        var w = f.Server.World;
        w.Sim.Npcs.Clear();
        var generator = w.World.Generator;
        var tree = atFord ? w.Sim.FordGrove.First() : generator.Trees().First();
        var root = generator.TreeBlocks(tree, layered: atFord).First().Pos;
        var at = Enumerable.Range(2, 5).Select(dx => new Point(tree.X - dx, tree.Z))
            .First(p => w.StandHeight(p) != Walkability.NoGround);
        w.AddPlayer(1, "Alex", at);
        w.AddPlayer(2, "Bea", at);
        var a = f.Join(1, "Alex");
        var b = f.Join(2, "Bea");
        f.Run(until: () => a.Chunks.Count == 98 && b.Chunks.Count == 98);
        var fallsA = new List<TreeFallView>();
        var fallsB = new List<TreeFallView>();
        a.TreeFell += fallsA.Add;
        b.TreeFell += fallsB.Add;

        f.Server.CommitFault = () => throw new IOException("simulated write error");
        var edit = a.Edit(CommandKind.Mine, root);
        f.Run(until: () => f.Server.CommitFailures > 0);
        Assert.Empty(fallsA);
        Assert.Empty(fallsB);
        Assert.False(a.Acks.ContainsKey(edit));
        Assert.Equal(Block.Log, a.GetBlock(root.X, root.Y, root.Z));

        f.Server.CommitFault = null;
        f.Run(until: () => a.Acks.ContainsKey(edit) && fallsA.Count > 0 && fallsB.Count > 0);
        Assert.Equal(AckFlags.Applied, a.Acks[edit].Flags);
        var fall = Assert.Single(fallsA);
        var otherFall = Assert.Single(fallsB);
        Assert.Equal((fall.Trunk, fall.Direction, fall.Tick), (otherFall.Trunk, otherFall.Direction, otherFall.Tick));
        Assert.Equal(fall.Landing.ToArray(), otherFall.Landing.ToArray());
        Assert.Equal(root, fall.Trunk);
        Assert.Equal(expectedSegments, fall.Landing.Count);
        Assert.Equal(1, Math.Abs(fall.Direction.X) + Math.Abs(fall.Direction.Z));
        Assert.Equal(Block.Air, b.GetBlock(root.X, root.Y, root.Z));
        Assert.Equal(0, a.Inventory.GetValueOrDefault(Block.Log));

        var segments = Assert.Single(w.Sim.FelledTrees).Segments;
        Assert.Equal(segments.ToArray(), fall.Landing.ToArray());
        Assert.All(segments, p => Assert.Equal(Block.FallenLog, w.World.GetBlock(p)));
        var harvested = segments[0];
        var harvest = a.Edit(CommandKind.Mine, harvested);
        f.Run(until: () => a.Acks.ContainsKey(harvest) && a.Inventory.GetValueOrDefault(Block.Log) == 1
            && b.GetBlock(harvested.X, harvested.Y, harvested.Z) == Block.Air);
        Assert.Equal(AckFlags.Applied, a.Acks[harvest].Flags);
        var repeated = a.Edit(CommandKind.Mine, harvested);
        f.Run(until: () => a.Acks.ContainsKey(repeated));
        Assert.Equal((AckFlags.None, EditError.NotMineable), a.Acks[repeated]);
        Assert.Equal(1, a.Inventory.GetValueOrDefault(Block.Log));

        f.Run(ticks: 20);
        f.AssertConsistent(a);
        f.AssertConsistent(b);
        var hash = StateCodec.Hash(w);
        f.CrashAndRestart();
        Assert.Equal(hash, StateCodec.Hash(f.Server.World));
    }
}
