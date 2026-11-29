using World.Core.Sim;
using World.Core.Voxel;
using World.Net;
using Xunit;

namespace World.Tests;

public class TerrainToolTests
{
    [Fact]
    public void LowerRaiseAndLevel_MoveMaterialBetweenWorldAndInventory()
    {
        var world = GameWorld.CreateNew(42);
        world.Sim.Npcs.Clear();
        var player = world.AddPlayer(1, "Alex", new Point(450, 560));
        var x = player.X + 2;
        var z = player.Z;
        var top = world.World.Generator.SurfaceHeight(x, z);
        var p = new BlockPos(x, top, z);
        var material = world.World.GetBlock(p);
        var lower = new Command(1, 1, CommandKind.LowerGround, x, top - 2, z);
        Assert.True(world.Apply(lower).Applied);
        Assert.Equal(Block.Air, world.World.GetBlock(p));
        Assert.Equal(1, world.Inventories.Count(1, material));
        Assert.True(world.Apply(lower).Duplicate);
        Assert.Equal(1, world.Inventories.Count(1, material));

        Assert.True(world.Apply(lower with { Id = 2, Kind = CommandKind.LevelGround, Y = top, Block = material }).Applied);
        Assert.Equal(material, world.World.GetBlock(p));
        Assert.Equal(0, world.Inventories.Count(1, material));
        Assert.Equal(EditError.AlreadyLevel, world.Apply(lower with { Id = 3, Kind = CommandKind.LevelGround, Y = top }).Error);

        world.Inventories.Add(1, Block.Sand, 1);
        Assert.True(world.Apply(lower with { Id = 4, Kind = CommandKind.RaiseGround, Block = Block.Sand }).Applied);
        Assert.Equal(Block.Sand, world.World.GetBlock(p with { Y = top + 1 }));
        Assert.Equal(0, world.Inventories.Count(1, Block.Sand));
        Assert.True(world.Apply(lower with { Id = 5, Kind = CommandKind.LevelGround, Y = top }).Applied);
        Assert.Equal(1, world.Inventories.Count(1, Block.Sand));
    }

    [Fact]
    public void SurfaceTools_PreserveConstructionAndRespectReachAndInventory()
    {
        var world = GameWorld.CreateNew(42);
        world.Sim.Npcs.Clear();
        var player = world.AddPlayer(1, "Alex", new Point(450, 560));
        var x = player.X + 2;
        var z = player.Z;
        var top = world.World.Generator.SurfaceHeight(x, z);
        var raise = new Command(1, 1, CommandKind.RaiseGround, x, top, z, Block.Gravel);
        Assert.Equal(EditError.NoItem, world.Apply(raise).Error);
        Assert.Equal(EditError.NotPlaceable, world.Apply(raise with { Id = 2, Block = Block.Planks }).Error);
        Assert.Equal(EditError.OutOfReach, world.Apply(raise with { Id = 3, X = x + 20 }).Error);

        world.World.SetBlock(x, top + 1, z, Block.Planks);
        Assert.Equal(EditError.NoTerrainSurface, world.Apply(raise with { Id = 4, Kind = CommandKind.LowerGround }).Error);
        Assert.Equal(Block.Planks, world.World.GetBlock(x, top + 1, z));
    }

    [Fact]
    public void LowerGround_ReachesTwoClientsAndSurvivesRestart()
    {
        using var f = new NetFixture();
        var world = f.Server.World;
        world.Sim.Npcs.Clear();
        var player = world.AddPlayer(1, "Alex", new Point(450, 560));
        var a = f.Join(1, "Alex");
        var b = f.Join(2, "Bea");
        f.Run(until: () => a.Chunks.Count == 98 && b.Chunks.Count == 98);
        var x = player.X + 2;
        var z = player.Z;
        var top = world.World.Generator.SurfaceHeight(x, z);
        var edit = a.Edit(CommandKind.LowerGround, new BlockPos(x, top, z));
        f.Run(until: () => a.Acks.ContainsKey(edit));
        Assert.Equal((AckFlags.Applied, EditError.None), a.Acks[edit]);
        f.Run(until: () => a.GetBlock(x, top, z) == Block.Air && b.GetBlock(x, top, z) == Block.Air);
        f.CrashAndRestart();
        Assert.Equal(Block.Air, f.Server.World.World.GetBlock(x, top, z));
    }
}
