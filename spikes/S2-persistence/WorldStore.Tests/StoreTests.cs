using VoxelCore;
using WorldStore;
using Xunit;

public sealed class StoreTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("s2").FullName;
    private string Db => Path.Combine(_dir, "world.db");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void CodecRoundTripsAChunk()
    {
        var chunk = new TerrainGenerator(1).Generate(new ChunkPos(0, 1, 0));
        var back = ChunkCodec.Decode(chunk.Position, ChunkCodec.Encode(chunk));
        Assert.Equal(chunk.Snapshot(), back.Snapshot());
    }

    [Fact]
    public void UnmodifiedWorldStoresNoChunks()
    {
        using var store = new SqliteWorldStore(Db);
        var state = store.LoadOrCreate(5);
        store.Commit(state);
        Assert.Equal(0, store.StoredChunkCount());
    }

    [Fact]
    public void ChangesAndInventorySurviveReopen()
    {
        int x = 10, z = 10, y;
        using (var store = new SqliteWorldStore(Db))
        {
            var state = store.LoadOrCreate(5);
            y = state.Generator.SurfaceHeight(x, z);
            Assert.True(state.Mine(player: 1, x, y, z));
            state.Tick = 42;
            store.Commit(state);
        }

        using (var store = new SqliteWorldStore(Db))
        {
            var state = store.LoadOrCreate(seed: 999); // stored seed wins
            Assert.Equal(5, state.Seed);
            Assert.Equal(42, state.Tick);
            Assert.Equal(Block.Air, state.World.GetBlock(x, y, z));
            Assert.Equal(1, state.Inventories[1][Block.Grass]);
            Assert.Equal(1, store.StoredChunkCount());
        }
    }

    [Fact]
    public void MineAndPlaceKeepTotalsConstant()
    {
        using var store = new SqliteWorldStore(Db);
        var state = store.LoadOrCreate(5);
        var before = state.CountTotals();
        var y = state.Generator.SurfaceHeight(3, 3);
        state.Mine(0, 3, y, 3);
        state.Place(0, 3, y + 1, 3, Block.Grass);
        Assert.False(state.Place(0, 4, 90, 4, Block.Grass)); // inventory empty now
        Assert.Equal(before, state.CountTotals());
    }

    [Fact]
    public void UncommittedChangesAreNotVisibleAfterReopen()
    {
        using (var store = new SqliteWorldStore(Db))
        {
            var state = store.LoadOrCreate(5);
            state.Mine(0, 3, state.Generator.SurfaceHeight(3, 3), 3); // never committed
        }

        using (var store = new SqliteWorldStore(Db))
            Assert.Empty(store.LoadOrCreate(5).Inventories);
    }
}
