using World.Core.Sim;
using World.Core.Voxel;
using World.Net;
using Xunit;

namespace World.Tests;

public class ExcavationTests
{
    internal static (BlockPos Opening, BlockPos Brace) Prepare(GameWorld game, PlayerState player, bool covered)
    {
        game.Sim.Npcs.Clear();
        var x = player.X + 2;
        var z = player.Z;
        var surface = game.World.Generator.SurfaceHeight(x, z);
        var opening = new BlockPos(x, surface - 3, z);
        var brace = new BlockPos(x, opening.Y, z + 1);

        for (var y = opening.Y + 1; y <= (covered ? opening.Y + 1 : surface); y++)
            game.World.SetBlock(x, y, z, Block.Air);

        game.World.SetBlock(brace.X, brace.Y, brace.Z, Block.Air);
        game.World.SetBlock(brace.X, brace.Y - 1, brace.Z, Block.Stone);
        return (opening, brace);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeepOpening_CollapsesUnlessBraced(bool covered)
    {
        var w = GameWorld.CreateNew(42);
        var p = w.AddPlayer(1, "Alex", new Point(450, 560));
        var (opening, brace) = Prepare(w, p, covered);
        var original = w.World.GetBlock(opening);
        var roof = opening with { Y = opening.Y + 2 };
        var roofMaterial = w.World.GetBlock(roof);
        Assert.Equal(EditError.None, w.TryMine(p.Id, opening));
        Assert.True(Block.IsTerrain(w.World.GetBlock(opening)));
        if (covered)
        {
            Assert.Equal(Block.Air, w.World.GetBlock(roof));
            Assert.Equal(roofMaterial, w.World.GetBlock(opening));
        }
        Assert.Equal(1, w.Inventories.Count(p.Id, original));

        w = GameWorld.CreateNew(42);
        p = w.AddPlayer(1, "Alex", new Point(450, 560));
        (opening, brace) = Prepare(w, p, covered);
        w.Inventories.Add(p.Id, Block.Log, 1);
        Assert.Equal(EditError.None, w.TryPlace(p.Id, brace, Block.Brace));
        Assert.Equal(0, w.Inventories.Count(p.Id, Block.Log));
        Assert.Equal(EditError.None, w.TryMine(p.Id, opening));
        Assert.Equal(Block.Air, w.World.GetBlock(opening));
        Assert.Equal(EditError.None, w.TryMine(p.Id, brace));
        Assert.Equal(1, w.Inventories.Count(p.Id, Block.Log));
        Assert.True(Block.IsTerrain(w.World.GetBlock(opening)));
    }

    [Fact]
    public void PlayerTraversesCoveredPassageAtTheLowerFloor()
    {
        var w = GameWorld.CreateNew(42);
        var p = w.AddPlayer(1, "Alex", new Point(450, 560));
        var depth = w.PlayerHeight(p) - 5;
        for (var x = p.X; x <= p.X + 1; x++)
        {
            w.World.SetBlock(x, depth, p.Z, Block.Air);
            w.World.SetBlock(x, depth + 1, p.Z, Block.Air);
        }
        p.FeetY = depth;
        var next = new Point(p.X + 1, p.Z);
        Assert.True(w.TryStepPlayer(p.Id, next));
        Assert.Equal(next.X, p.X);
        Assert.Equal(depth, w.PlayerHeight(p));
        Assert.True(w.StandHeight(next) > depth);
    }

    [Fact]
    public void BraceAndCollapse_ReachBothClientsAndSurviveRestart()
    {
        using var f = new NetFixture();
        var game = f.Server.World;
        var player = game.AddPlayer(1, "Alex", new Point(450, 560));
        var (opening, brace) = Prepare(game, player, covered: true);
        game.Inventories.Add(1, Block.Log, 1);
        f.Store.Commit(game);
        var a = f.Join(1, "Alex");
        var b = f.Join(2, "Bea");
        f.Run(until: () => a.Chunks.Count == 98 && b.Chunks.Count == 98);

        var place = a.Edit(CommandKind.Place, brace, Block.Brace);
        f.Run(until: () => a.Acks.ContainsKey(place) && a.GetBlock(brace.X, brace.Y, brace.Z) == Block.Brace
            && b.GetBlock(brace.X, brace.Y, brace.Z) == Block.Brace);
        Assert.Equal(AckFlags.Applied, a.Acks[place].Flags);

        var dig = a.Edit(CommandKind.Mine, opening);
        f.Run(until: () => a.Acks.ContainsKey(dig) && a.GetBlock(opening.X, opening.Y, opening.Z) == Block.Air
            && b.GetBlock(opening.X, opening.Y, opening.Z) == Block.Air);
        Assert.Equal(AckFlags.Applied, a.Acks[dig].Flags);
        f.CrashAndRestart();
        game = f.Server.World;
        Assert.Equal(Block.Brace, game.World.GetBlock(brace));
        Assert.Equal(Block.Air, game.World.GetBlock(opening));

        a.Reconnect();
        b.Reconnect();
        f.Run(until: () => a.Connected && b.Connected && a.Chunks.Count == 98 && b.Chunks.Count == 98);
        var remove = a.Edit(CommandKind.Mine, brace);
        f.Run(until: () => a.Acks.ContainsKey(remove) && Block.IsTerrain(a.GetBlock(opening.X, opening.Y, opening.Z))
            && Block.IsTerrain(b.GetBlock(opening.X, opening.Y, opening.Z)));
        Assert.Equal(AckFlags.Applied, a.Acks[remove].Flags);
        f.AssertConsistent(a);
        f.AssertConsistent(b);
        f.CrashAndRestart();
        Assert.True(Block.IsTerrain(f.Server.World.World.GetBlock(opening)));
        Assert.Equal(Block.Air, f.Server.World.World.GetBlock(brace));
    }
}
