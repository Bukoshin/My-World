using World.Core.Sim;
using World.Core.Voxel;
using World.Net;
using World.Persistence;
using Xunit;

namespace World.Tests;

public class VillageBuildingsTests
{
    [Fact]
    public void NewVillage_HasVisibleBuildingsAndClearSpawn()
    {
        var w = GameWorld.CreateNew(42);
        var center = ValleySetup.VillageCenter(w.World.Generator);
        Assert.Equal(center, ValleySetup.StartingPoint(w));
        Assert.True(w.Sim.VillageBuildingsSeeded);
        Assert.True(HasHouse(w, center.X + 11, center.Z + 21));
        Assert.True(HasHouse(w, center.X + 23, center.Z - 15));
        Assert.True(HasHouse(w, center.X - 12, center.Z + 15));
    }

    [Fact]
    public void EarlierWorld_SkipsEditedPlotAndDoesNotRebuildDestroyedHouse()
    {
        var seed = 42;
        var voxels = new VoxelWorld(new ValleyGenerator(seed));
        var center = ValleySetup.VillageCenter(voxels.Generator);
        var altered = new BlockPos(center.X + 11, voxels.Generator.SurfaceHeight(center.X + 11, center.Z + 21) + 1, center.Z + 21);
        voxels.SetBlock(altered.X, altered.Y, altered.Z, Block.Brace);
        var stored = voxels.Modified.Select(pos => voxels.GetChunk(pos)!);
        var w = StateCodec.Restore(seed, new SimState { CreaturesSeeded = true }, stored, [], [], []);
        Assert.True(VillageBuildings.Seed(w));
        Assert.Equal(Block.Brace, w.World.GetBlock(altered));
        Assert.False(HasHouse(w, altered.X, altered.Z));
        Assert.True(HasHouse(w, center.X + 23, center.Z - 15));

        var house = new Point(center.X + 23, center.Z - 15);
        for (var y = voxels.Generator.SurfaceHeight(house.X, house.Z) + 1; y < VoxelWorld.SizeY; y++)
            w.World.SetBlock(house.X, y, house.Z, Block.Air);
        Assert.False(VillageBuildings.Seed(w));
        Assert.False(HasHouse(w, house.X, house.Z));
    }

    [Fact]
    public void LocalHost_ReturnsOnePlayerToTheVillageAndKeepsTheirInventory()
    {
        using var dir = new TempDir();
        using var store = new SqliteWorldStore(dir.Db);
        var w = store.LoadOrCreate(42);
        var away = new Point(450, 560);
        w.AddPlayer(1, "Alex", away);
        w.AddPlayer(2, "Bea", away);
        w.Inventories.Add(1, Block.Log, 3);
        store.Commit(w);

        using var server = new GameServer(store, 42, returnToVillagePlayer: 1);
        var player = server.World.Player(1)!;
        Assert.Equal(ValleySetup.StartingPoint(server.World), new Point(player.X, player.Z));
        var guest = server.World.Player(2)!;
        Assert.Equal(away, new Point(guest.X, guest.Z));
        Assert.Equal(3, server.World.Inventories.Count(1, Block.Log));
    }

    private static bool HasHouse(GameWorld w, int x, int z)
    {
        var floor = w.World.Generator.SurfaceHeight(x, z);
        return Enumerable.Range(floor + 1, 12).Any(y => w.World.GetBlock(x, y, z) == Block.Log);
    }
}
