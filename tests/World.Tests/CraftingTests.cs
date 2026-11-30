using World.Core.Sim;
using World.Core.Voxel;
using World.Net;
using Xunit;

namespace World.Tests;

public sealed class CraftingTests
{
    [Fact]
    public void CraftCommitsOnlyOnceAndPersistsAcrossRestart()
    {
        using var f = new NetFixture(stepEvery: 1_000_000);
        var client = f.Join(1, "Alex");
        var w = f.Server.World;
        w.Inventories.Add(1, Block.Log, 1);
        w.Inventories.Add(1, Block.Leaves, 3);

        var id = client.Craft(Block.Planks);
        f.Run(until: () => client.Acks.ContainsKey(id) && client.Inventory.GetValueOrDefault(Block.Planks) == 4);
        Assert.True(client.Acks[id].Flags.HasFlag(AckFlags.Applied));
        Assert.True(w.Apply(new Command(1, id, CommandKind.Craft, 0, 0, 0, Block.Planks)).Duplicate);
        Assert.Equal(4, w.Inventories.Count(1, Block.Planks));
        Assert.Equal(0, w.Inventories.Count(1, Block.Log));

        var roof = client.Craft(Block.Thatch);
        f.Run(until: () => client.Acks.ContainsKey(roof));
        Assert.True(client.Acks[roof].Flags.HasFlag(AckFlags.Applied));
        var insufficient = client.Craft(Block.Thatch);
        f.Run(until: () => client.Acks.ContainsKey(insufficient));
        Assert.Equal(EditError.NoItem, client.Acks[insufficient].Error);
        var invalid = client.Craft(Block.RootShard);
        f.Run(until: () => client.Acks.ContainsKey(invalid));
        Assert.Equal(EditError.UnknownRecipe, client.Acks[invalid].Error);

        f.CrashAndRestart(stepEvery: 1_000_000);
        Assert.Equal(4, f.Server.World.Inventories.Count(1, Block.Planks));
        Assert.Equal(1, f.Server.World.Inventories.Count(1, Block.Thatch));
        Assert.Equal(1, f.Server.World.Inventories.Count(1, Block.Leaves));
    }
}
