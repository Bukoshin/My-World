using World.Core.Sim;
using World.Core.Voxel;
using World.Net;
using Xunit;

namespace World.Tests;

public sealed class CraftingTests
{
    [Theory]
    [InlineData(Block.BoarHide, 1)]
    [InlineData(Block.HareFur, 3)]
    public void NewHuntingLootCanBeMadeIntoAVest(ushort material, int count)
    {
        var world = GameWorld.CreateNew(42);
        world.AddPlayer(1, "Alex", ValleySetup.StartingPoint(world));
        world.Inventories.Add(1, material, count);
        Assert.True(world.Apply(new Command(1, 1, CommandKind.Craft, 0, 0, 0, Block.LeatherVest)).Applied);
        Assert.Equal(0, world.Inventories.Count(1, material));
        Assert.Equal(1, world.Inventories.Count(1, Block.LeatherVest));
    }

    [Fact]
    public void LeatherVestPrefersDeerAndPersistsTheEquippedState()
    {
        using var f = new NetFixture(stepEvery: 1_000_000);
        var client = f.Join(1, "Alex");
        var w = f.Server.World;
        var noVest = client.ToggleArmor();
        f.Run(until: () => client.Acks.ContainsKey(noVest));
        Assert.Equal(EditError.NoItem, client.Acks[noVest].Error);
        w.Inventories.Add(1, Block.DeerHide, 2);
        w.Inventories.Add(1, Block.WolfPelt, 1);
        var craft = client.Craft(Block.LeatherVest);
        f.Run(until: () => client.Acks.ContainsKey(craft));
        Assert.True(client.Acks[craft].Flags.HasFlag(AckFlags.Applied));
        Assert.Equal(0, w.Inventories.Count(1, Block.DeerHide));
        Assert.Equal(1, w.Inventories.Count(1, Block.WolfPelt));
        var equip = client.ToggleArmor();
        f.Run(until: () => client.Acks.ContainsKey(equip) && client.ArmorEquipped);
        Assert.True(w.Apply(new Command(1, equip, CommandKind.ToggleArmor, 0, 0, 0)).Duplicate);

        w.Player(1)!.TakeDamage(40, w.Tick);
        Assert.Equal(70, w.Player(1)!.Health);
        var fallback = client.Craft(Block.LeatherVest);
        f.Run(until: () => client.Acks.ContainsKey(fallback));
        Assert.True(client.Acks[fallback].Flags.HasFlag(AckFlags.Applied));
        Assert.Equal(0, w.Inventories.Count(1, Block.WolfPelt));
        f.CrashAndRestart(stepEvery: 1_000_000);
        Assert.True(f.Server.World.Player(1)!.ArmorEquipped);
        Assert.Equal(70, f.Server.World.Player(1)!.Health);
    }

    [Fact]
    public void BandageHealsOnceAndDoesNotConsumeAtFullHealth()
    {
        using var f = new NetFixture(stepEvery: 1_000_000);
        var client = f.Join(1, "Alex");
        var w = f.Server.World;
        w.Inventories.Add(1, Block.Wool, 2);
        for (var i = 0; i < 2; i++)
        {
            var id = client.Craft(Block.Bandage);
            f.Run(until: () => client.Acks.ContainsKey(id));
            Assert.True(client.Acks[id].Flags.HasFlag(AckFlags.Applied));
        }

        var healthy = client.UseBandage();
        f.Run(until: () => client.Acks.ContainsKey(healthy));
        Assert.Equal(EditError.NoInjury, client.Acks[healthy].Error);

        w.Player(1)!.Health = 45;
        var heal = client.UseBandage();
        f.Run(until: () => client.Acks.ContainsKey(heal) && client.Health == 80);
        Assert.True(client.Acks[heal].Flags.HasFlag(AckFlags.Applied));
        Assert.True(w.Apply(new Command(1, heal, CommandKind.UseBandage, 0, 0, 0)).Duplicate);
        var early = client.UseBandage();
        f.Run(until: () => client.Acks.ContainsKey(early));
        Assert.Equal(EditError.CannotBandage, client.Acks[early].Error);
        f.CrashAndRestart(stepEvery: 1_000_000);
        Assert.Equal(80, f.Server.World.Player(1)!.Health);
        Assert.Equal(1, f.Server.World.Inventories.Count(1, Block.Bandage));
    }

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
