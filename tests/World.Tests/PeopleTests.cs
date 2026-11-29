using World.Core.Sim;
using World.Core.Voxel;
using World.Net;
using Xunit;

namespace World.Tests;

/// <summary>First character selection (docs/ARBEITSPAKETE.md): five peoples, stable ids, server validated, same rules for all.</summary>
public class PeopleTests
{
    [Fact]
    public void StableIds_AndValidation()
    {
        Assert.Equal([0, 1, 2, 3, 4], Peoples.All.Select(p => (int)p));
        Assert.Equal(["Mensch", "Katzenmensch", "Elf", "Zwerg", "Ork"], Peoples.All.Select(Peoples.Name));
        Assert.True(Peoples.IsValid(4, 3));
        Assert.False(Peoples.IsValid(5, 0));
        Assert.False(Peoples.IsValid(0, Peoples.Looks));
    }

    [Fact]
    public void OldSave_LoadsPlayersAsHumans()
    {
        var json = """{"Tick":5,"Players":[{"Id":1,"Name":"Alex","X":10,"Z":20}]}""";
        var sim = StateCodec.Deserialize(json);
        Assert.Equal(People.Human, sim.Players[0].People);
        Assert.Equal(0, sim.Players[0].Look);
    }

    [Fact]
    public void ChoiceIsTakenOnce_InvalidChoiceIsNeverStored()
    {
        var w = GameWorld.CreateNew(42);
        var spawn = ValleySetup.VillageCenter(w.World.Generator);
        Assert.Throws<ArgumentOutOfRangeException>(() => w.AddPlayer(1, "Alex", spawn, (People)9));
        Assert.Null(w.Player(1));
        var p = w.AddPlayer(1, "Alex", spawn, People.Elf, 2);
        w.AddPlayer(1, "Alex", spawn, People.Orc, 1); // a later login with another choice
        Assert.Equal(People.Elf, p.People);
        Assert.Equal(2, p.Look);
        Assert.Contains("\"People\":2", StateCodec.Serialize(w.Sim));
    }

    [Fact]
    public void TwoClients_SeeTheSamePeopleAndLook_ChoiceSurvivesReconnectAndRestart()
    {
        using var f = new NetFixture();
        var alex = f.Join(1, "Alex", People.Elf, 2);
        var bea = f.Join(2, "Bea", People.Dwarf, 1);
        Assert.Equal((People.Elf, (byte)2), (alex.People, alex.Look));
        f.Run(until: () => alex.Looks.ContainsKey(2) && bea.Looks.ContainsKey(1));
        Assert.Equal((People.Dwarf, (byte)1), alex.Looks[2]);
        Assert.Equal((People.Elf, (byte)2), bea.Looks[1]);

        // Reconnecting with a different choice changes nothing: the saved one wins and comes back in Welcome.
        alex.Dispose();
        f.Clients.Remove(alex);
        f.Run(until: () => f.Server.ClientCount == 1);
        var again = f.Join(1, "Alex", People.Orc, 3);
        Assert.Equal((People.Elf, (byte)2), (again.People, again.Look));

        f.Run(ticks: 20); // commit
        f.CrashAndRestart();
        foreach (var c in f.Clients) c.Reconnect();
        f.Run(until: () => f.Clients.All(c => c.Connected), maxTicks: 2000);
        Assert.Equal(People.Elf, f.Server.World.Player(1)!.People);
        Assert.Equal(People.Dwarf, f.Server.World.Player(2)!.People);
        Assert.Equal((People.Dwarf, (byte)1), (bea.People, bea.Look)); // sent again in Welcome after the restart
    }

    [Fact]
    public void InvalidPeopleAtLogin_IsRefused_AndNothingIsSaved()
    {
        using var f = new NetFixture();
        using var bad = new ClientSession("127.0.0.1", f.Server.Port, 7, "Mallory", (People)42, 0);
        using var badLook = new ClientSession("127.0.0.1", f.Server.Port, 8, "Mallory", People.Elf, 200);
        for (var i = 0; i < 200; i++) { f.Server.Tick(); Thread.Sleep(1); bad.Poll(); badLook.Poll(); }
        Assert.False(bad.Connected);
        Assert.False(badLook.Connected);
        Assert.Null(f.Server.World.Player(7));
        Assert.Null(f.Server.World.Player(8));
    }

    /// <summary>Every people moves, builds, talks and uses the inventory through the same interfaces with the same results.</summary>
    [Theory]
    [InlineData(People.Human)]
    [InlineData(People.Catfolk)]
    [InlineData(People.Elf)]
    [InlineData(People.Dwarf)]
    [InlineData(People.Orc)]
    public void EveryPeople_MovesBuildsTalksAndUsesTheInventory(People people)
    {
        using var f = new NetFixture(stepEvery: 1_000_000); // NPCs stay where the test puts them
        var c = f.Join(1, "Tester", people, 1);
        var w = f.Server.World;
        var start = w.Player(1)!;
        var to = ValleySetup.Walkable(w, new Point(start.X + 3, start.Z));
        NetworkTests.Walk(f, c, to);
        Assert.Equal((to.X, to.Z), (w.Player(1)!.X, w.Player(1)!.Z));

        var feet = w.PlayerHeight(w.Player(1)!);
        var target = new BlockPos(to.X + 2, w.StandHeight(new Point(to.X + 2, to.Z)) - 1, to.Z);
        var before = w.World.GetBlock(target);
        var mine = c.Edit(CommandKind.Mine, target);
        f.Run(until: () => c.Acks.ContainsKey(mine));
        Assert.True(c.Acks[mine].Flags.HasFlag(AckFlags.Applied), $"mine: {c.Acks[mine].Error}");
        f.Run(until: () => c.Inventory.GetValueOrDefault(before) == 1);
        var place = c.Edit(CommandKind.Place, target, before);
        f.Run(until: () => c.Acks.ContainsKey(place));
        Assert.True(c.Acks[place].Flags.HasFlag(AckFlags.Applied), $"place: {c.Acks[place].Error}");
        Assert.Equal(before, w.World.GetBlock(target));
        Assert.True(feet > 0);

        var npc = w.Sim.Npcs[0];
        (npc.X, npc.Z) = (to.X + 1, to.Z);
        c.Ask(npc.Id, "Was ist passiert?");
        f.Run(until: () => c.Answers.Count > 0);
        Assert.Equal(npc.Id, c.Answers[0].Npc);
        f.AssertConsistent(c);
    }
}
