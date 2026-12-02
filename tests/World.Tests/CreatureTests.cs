using World.Core.Nav;
using World.Core.Sim;
using World.Core.Voxel;
using World.Net;
using World.Persistence;
using Xunit;

namespace World.Tests;

/// <summary>First creature package (docs/KREATUREN.md): behaviour, produce, ownership, restart, two LAN clients.</summary>
public class CreatureTests
{
    private static GameWorld NewWorld() => GameWorld.CreateNew(42);

    private static CreatureRecord First(GameWorld w, Species s) => w.Sim.Creatures.Where(c => c.Species == s).OrderBy(c => c.Id).First();

    private static int Dist2(Point a, Point b) => (a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z);

    /// <summary>A walkable column near a point (for placing players and animals in tests).</summary>
    private static Point Near(GameWorld w, Point p) => ValleySetup.Walkable(w, p);

    [Fact]
    public void Seeded_FourChickens_FourSheep_ThreeDeer_TwoWolves_OnWalkableGround()
    {
        var w = NewWorld();
        Assert.Equal(4, w.Sim.Creatures.Count(c => c.Species == Species.Chicken));
        Assert.Equal(4, w.Sim.Creatures.Count(c => c.Species == Species.Sheep));
        Assert.Equal(3, w.Sim.Creatures.Count(c => c.Species == Species.Deer));
        Assert.Equal(2, w.Sim.Creatures.Count(c => c.Species == Species.Wolf));
        Assert.Equal(w.Sim.Creatures.Count, w.Sim.Creatures.Select(c => c.Id).Distinct().Count());
        Assert.All(w.Sim.Creatures, c => Assert.NotEqual(Walkability.NoGround, w.StandHeight(c.Pos)));
        Assert.All(w.Sim.Creatures, c => Assert.Null(c.Owner));
    }

    [Fact]
    public void Animals_StayOnWalkableGround_AndInTheirRange_OverTenMinutes()
    {
        var w = NewWorld();
        for (var t = 0; t < 1200; t++)
        {
            w.Step();
            foreach (var c in w.Sim.Creatures)
            {
                Assert.NotEqual(Walkability.NoGround, w.StandHeight(c.Pos));
                Assert.True(Dist2(c.Pos, c.Home) <= 4 * Creatures.Range(c.Species) * Creatures.Range(c.Species), $"{c.Species} {c.Id} strayed to {c.Pos}");
            }
        }
        Assert.True(w.Sim.Creatures.Count(c => c.Species == Species.Deer) == 3, "nobody hunts deer");
    }

    [Fact]
    public void Deer_FleesFromAPlayer()
    {
        var w = NewWorld();
        var deer = First(w, Species.Deer);
        var spot = Near(w, new Point(deer.X + 3, deer.Z));
        w.AddPlayer(1, "Alex", spot);
        var before = Dist2(deer.Pos, spot);
        for (var t = 0; t < 8; t++) w.Step();
        Assert.True(Dist2(deer.Pos, spot) > before, $"deer at {deer.Pos}, player at {spot}");
        Assert.True(Dist2(deer.Pos, spot) >= Creatures.DeerShyRadius * Creatures.DeerShyRadius);
    }

    [Fact]
    public void DeerTrust_SynchronizesAndContinuesAfterRestart()
    {
        using var f = new NetFixture(stepEvery: 1_000_000);
        var alex = f.Join(1, "Alex");
        var bea = f.Join(2, "Bea");
        var w = f.Server.World;
        var deer = First(w, Species.Deer);
        var start = AnimalPen.Home(w);
        (deer.X, deer.Z, deer.Home) = (start.X, start.Z, start);
        var p = w.Player(1)!;
        (p.X, p.Z, p.FeetY) = (start.X + 6, start.Z, null);

        for (var i = 0; i < Creatures.DeerTrustInterval * 2; i++) w.Step(new HashSet<int> { 1, 2 });
        Assert.Equal(50, deer.Bond);
        Assert.Null(deer.Owner);
        f.Run(until: () => alex.Creatures.GetValueOrDefault(deer.Id).Bond == 50 &&
            bea.Creatures.GetValueOrDefault(deer.Id).Bond == 50);
        f.Store.Commit(w);

        f.CrashAndRestart(stepEvery: 1_000_000);
        w = f.Server.World;
        deer = w.Sim.Creatures.Single(c => c.Id == deer.Id);
        Assert.Equal(50, deer.Bond);
        Assert.Null(deer.Owner);
        for (var i = 0; i < Creatures.DeerTrustInterval * 2; i++) w.Step(new HashSet<int> { 1, 2 });
        Assert.Equal(1, deer.Owner);
        Assert.Equal(Creatures.MaxBond, deer.Bond);
        var owner = w.Player(1)!;
        (owner.X, owner.Z, owner.FeetY) = (deer.X, deer.Z, null);
        w.Step();
        Assert.Equal(0, deer.Fleeing);
    }

    [Fact]
    public void DeerTrust_DoesNotAccumulateForAnOfflineVisitor()
    {
        var w = NewWorld();
        var deer = First(w, Species.Deer);
        var at = AnimalPen.Home(w);
        (deer.X, deer.Z, deer.Home) = (at.X, at.Z, at);
        w.AddPlayer(1, "Alex", new Point(at.X + 6, at.Z));
        w.Step(new HashSet<int> { 1 });
        Assert.Equal(1, deer.TrustSteps);
        w.Step(new HashSet<int>());
        Assert.Equal(0, deer.TrustSteps);
        Assert.Equal(0, deer.Bond);
    }

    [Fact]
    public void WolfTrust_LetsOwnerApproachAndLead()
    {
        var w = NewWorld();
        var wolf = First(w, Species.Wolf);
        var home = AnimalPen.Home(w);
        (wolf.X, wolf.Z, wolf.Home, wolf.Timer) = (home.X, home.Z, home, Creatures.WolfHungerSteps);
        var p = w.AddPlayer(1, "Alex", home with { X = home.X + 7 });
        for (var i = 0; i < 4 * Creatures.DeerTrustInterval; i++) w.Step();
        Assert.Equal(1, wolf.Owner);
        Assert.Equal(100, wolf.Bond);

        (p.X, p.Z, p.FeetY) = (wolf.X, wolf.Z, null);
        Assert.True(w.Apply(new Command(1, 1, CommandKind.HerdAnimal, wolf.Id, 0, 0)).Applied);
        Assert.True(wolf.Following);
        var start = wolf.Pos;
        p.Z -= 3;
        w.Step();
        Assert.NotEqual(start, wolf.Pos);
        Assert.True(w.Apply(new Command(1, 2, CommandKind.HerdAnimal, wolf.Id, 0, 0)).Applied);
        Assert.False(wolf.Following);

        var sheep = First(w, Species.Sheep);
        (sheep.X, sheep.Z, sheep.Home) = (wolf.X, wolf.Z, wolf.Pos);
        (p.X, p.Z) = (home.X + 30, home.Z);
        for (var i = 0; i < 3; i++) w.Step();
        Assert.Contains(sheep, w.Sim.Creatures);
    }

    [Fact]
    public void LivestockBirthNeedsIntactFenceWalkableGroundAndRoom()
    {
        var w = NewWorld();
        var home = AnimalPen.Home(w);
        var hens = w.Sim.Creatures.Where(c => c.Species == Species.Chicken).ToArray();
        foreach (var hen in hens)
        {
            (hen.X, hen.Z, hen.Home) = (home.X, home.Z, home);
            hen.Owner = 1;
            hen.PenResident = true;
        }

        var edge = new Point(home.X - 1, home.Z - 4);
        var fenceY = w.World.Generator.SurfaceHeight(edge.X, edge.Z) + 2;
        w.World.SetBlock(edge.X, fenceY, edge.Z, Block.Air);
        w.Sim.Tick = LivestockPopulation.BirthInterval;
        LivestockPopulation.Step(w);
        Assert.Equal(4, w.Sim.Creatures.Count(c => c.Species == Species.Chicken));

        w.World.SetBlock(edge.X, fenceY, edge.Z, Block.Planks);
        var ground = w.StandHeight(home);
        w.World.SetBlock(home.X, ground, home.Z, Block.Log);
        w.Nav.UpdateColumn(home);
        w.Sim.Tick += LivestockPopulation.BirthInterval;
        LivestockPopulation.Step(w);
        Assert.Equal(4, w.Sim.Creatures.Count(c => c.Species == Species.Chicken));

        w.World.SetBlock(home.X, ground, home.Z, Block.Air);
        w.Nav.UpdateColumn(home);
        for (var i = 0; i < 6; i++)
        {
            w.Sim.Tick += LivestockPopulation.BirthInterval;
            LivestockPopulation.Step(w);
        }
        Assert.Equal(8, w.Sim.Creatures.Count(c => c.Species == Species.Chicken));
    }

    [Fact]
    public void LivestockOffspringKeepsItsOwnerAndMaturesAfterReload()
    {
        using var f = new NetFixture(stepEvery: 1_000_000);
        var viewer = f.Join(1, "Alex");
        var guest = f.Join(2, "Bea");
        var w = f.Server.World;
        var home = AnimalPen.Home(w);
        var hens = w.Sim.Creatures.Where(c => c.Species == Species.Chicken).Take(2).ToArray();
        foreach (var hen in hens)
        {
            (hen.X, hen.Z, hen.Home) = (home.X, home.Z, home);
            hen.Owner = 1;
            hen.PenResident = true;
        }
        hens[1].Owner = 2;
        w.Sim.Tick = LivestockPopulation.BirthInterval;
        LivestockPopulation.Step(w);
        Assert.DoesNotContain(w.Sim.Creatures, c => c.IsJuvenile(w.Tick));

        hens[1].Owner = 1;
        w.Sim.Tick += LivestockPopulation.BirthInterval;
        LivestockPopulation.Step(w);
        var chick = Assert.Single(w.Sim.Creatures, c => c.Species == Species.Chicken && c.IsJuvenile(w.Tick));
        Assert.Equal(1, chick.Owner);
        Assert.True(chick.PenResident);
        f.Run(until: () => viewer.Creatures.GetValueOrDefault(chick.Id).Juvenile &&
            guest.Creatures.GetValueOrDefault(chick.Id).Juvenile);
        Assert.Equal(viewer.Creatures[chick.Id], guest.Creatures[chick.Id]);
        chick.Timer = Creatures.ProduceEvery - 1;
        w.Step();
        Assert.Equal(0, chick.Produce);
        f.Store.Commit(w);

        f.CrashAndRestart(stepEvery: 1_000_000);
        w = f.Server.World;
        var saved = w.Sim.Creatures.Single(c => c.Id == chick.Id);
        Assert.True(saved.IsJuvenile(w.Tick));
        w.Sim.Tick = saved.BornTick + LivestockPopulation.MaturityAge - 1;
        w.Step();
        Assert.False(saved.IsJuvenile(w.Tick));
        Assert.Equal(1, saved.Produce);
    }

    [Fact]
    public void Wildlife_ReproducesInPairsAndExtinctionSurvivesReload()
    {
        using var dir = new TempDir();
        using var store = new SqliteWorldStore(dir.Db);
        var w = store.LoadOrCreate(42);
        var site = ValleySetup.StartingPoint(w);
        var p = w.AddPlayer(1, "Alex", site);
        foreach (var wolf in w.Sim.Creatures.Where(c => c.Species == Species.Wolf))
            (wolf.X, wolf.Z, wolf.Home) = (site.X, site.Z, site);
        w.Sim.Tick = WildlifePopulation.BirthInterval;
        WildlifePopulation.Step(w);
        Assert.Equal(3, w.Sim.Creatures.Count(c => c.Species == Species.Wolf));

        var command = 0;
        foreach (var wolf in w.Sim.Creatures.Where(c => c.Species == Species.Wolf).ToArray())
        {
            for (var hit = 0; hit < 3; hit++)
            {
                var strike = new Command(1, ++command, CommandKind.HuntAnimal, wolf.Id, 0, 0);
                p.FeetY = w.StandHeight(site);
                Assert.True(w.Apply(strike).Applied);
                Assert.True(w.Apply(strike).Duplicate);
                w.Sim.Tick += 2;
            }
        }
        Assert.Equal(3, w.Inventories.Count(1, Block.WolfPelt));
        store.Commit(w);
        var restored = store.LoadOrCreate(42);
        restored.Sim.Tick = 2 * WildlifePopulation.BirthInterval;
        WildlifePopulation.Step(restored);
        Assert.DoesNotContain(restored.Sim.Creatures, c => c.Species == Species.Wolf);
    }

    [Fact]
    public void Wildlife_AJuvenileCannotRepopulateWithOneAdult()
    {
        var w = NewWorld();
        var deer = w.Sim.Creatures.Where(c => c.Species == Species.Deer).ToArray();
        w.Sim.Creatures.Remove(deer[2]);
        (deer[1].X, deer[1].Z) = (deer[0].X, deer[0].Z);
        deer[1].BornTick = 1;
        w.Sim.Tick = WildlifePopulation.BirthInterval;
        WildlifePopulation.Step(w);
        Assert.Equal(2, w.Sim.Creatures.Count(c => c.Species == Species.Deer));
        w.Sim.Tick += WildlifePopulation.BirthInterval;
        WildlifePopulation.Step(w);
        Assert.Equal(3, w.Sim.Creatures.Count(c => c.Species == Species.Deer));
    }

    [Fact]
    public void WildBoarWarnsAndChargesAfterBeingHit()
    {
        var w = NewWorld();
        var boar = First(w, Species.Boar);
        var p = w.AddPlayer(1, "Alex", boar.Pos);
        var hit = new Command(1, 1, CommandKind.HuntAnimal, boar.Id, 0, 0);
        Assert.True(w.Apply(hit).Applied);
        Assert.Equal(CrawlerMood.Windup, boar.Mood);
        for (var i = 0; i < 4; i++) w.Step();
        Assert.Equal(80, p.Health);
        Assert.Equal(CrawlerMood.Recovering, boar.Mood);
        Assert.True(w.Apply(hit with { Id = 2 }).Applied);
        w.Step();
        w.Step();
        Assert.True(w.Apply(hit with { Id = 3 }).Applied);
        Assert.Equal(1, w.Inventories.Count(1, Block.BoarHide));
    }

    [Fact]
    public void HungryWolf_CatchesASheep_AndTheSheepIsGone()
    {
        var w = NewWorld();
        var wolf = First(w, Species.Wolf);
        var sheep = First(w, Species.Sheep);
        wolf.Timer = Creatures.WolfHungerSteps;
        var at = Near(w, new Point(wolf.X + 5, wolf.Z));
        (sheep.X, sheep.Z, sheep.Owner) = (at.X, at.Z, 1);
        for (var t = 0; t < 60 && w.Sim.Creatures.Contains(sheep); t++) w.Step();
        Assert.DoesNotContain(sheep, w.Sim.Creatures);
        Assert.True(wolf.Timer < 60, "the wolf ate and is not hungry for a while");
    }

    [Fact]
    public void Wolf_KeepsItsDistanceToPlayers_AndLeavesAGuardedSheepAlone()
    {
        var w = NewWorld();
        var wolf = First(w, Species.Wolf);
        var sheep = First(w, Species.Sheep);
        wolf.Timer = Creatures.WolfHungerSteps;
        var at = Near(w, new Point(wolf.X + 4, wolf.Z));
        (sheep.X, sheep.Z) = (at.X, at.Z);
        var guard = Near(w, new Point(wolf.X + 2, wolf.Z));
        w.AddPlayer(1, "Alex", guard); // stands between wolf and sheep
        for (var t = 0; t < 40; t++)
        {
            w.Step();
            if (Dist2(sheep.Pos, guard) > 9) (sheep.X, sheep.Z) = (at.X, at.Z); // the shepherd keeps the sheep close
        }
        Assert.Contains(sheep, w.Sim.Creatures);
        Assert.True(Dist2(wolf.Pos, guard) > Creatures.WolfShyRadius * Creatures.WolfShyRadius - 1, $"wolf {wolf.Pos}, player {guard}");
    }

    [Fact]
    public void Chicken_LaysEggs_PlayerClaimsAndCollects_Idempotently()
    {
        var w = NewWorld();
        var hen = First(w, Species.Chicken);
        for (var t = 0; t < Creatures.ProduceEvery * 2 + 20; t++) w.Step();
        Assert.True(hen.Produce >= 2, $"produce {hen.Produce}");
        var eggs = hen.Produce;
        w.AddPlayer(1, "Alex", Near(w, new Point(hen.X + 1, hen.Z)));
        w.AddPlayer(2, "Bea", Near(w, new Point(hen.X - 1, hen.Z)));

        var r = w.Apply(new Command(1, 1, CommandKind.Interact, hen.Id, 0, 0));
        Assert.True(r.Applied);
        Assert.Equal(1, hen.Owner);
        Assert.Equal(Creatures.ClaimBond, hen.Bond);
        Assert.Equal(eggs, w.Inventories.Count(1, Block.Egg));
        Assert.Equal(0, hen.Produce);

        var again = w.Apply(new Command(1, 1, CommandKind.Interact, hen.Id, 0, 0)); // resent after a reconnect
        Assert.True(again.Duplicate);
        Assert.Equal(eggs, w.Inventories.Count(1, Block.Egg));
        Assert.Equal(Creatures.ClaimBond, hen.Bond);

        Assert.Equal(EditError.NotYours, w.Apply(new Command(2, 1, CommandKind.Interact, hen.Id, 0, 0)).Error);
        Assert.Equal(0, w.Inventories.Count(2, Block.Egg));
        Assert.True(w.Apply(new Command(1, 2, CommandKind.Interact, hen.Id, 0, 0)).Applied);
        Assert.Equal(Creatures.ClaimBond + Creatures.CareBond, hen.Bond);
    }

    [Fact]
    public void Sheep_GrowsWool_WildAnimalsAndFarAnimalsRefuse()
    {
        var w = NewWorld();
        var sheep = First(w, Species.Sheep);
        var deer = First(w, Species.Deer);
        for (var t = 0; t < Creatures.ProduceEvery * 2 + 20; t++) w.Step();
        Assert.Equal(Creatures.ProduceCap(Species.Sheep), sheep.Produce);
        w.AddPlayer(1, "Alex", Near(w, new Point(sheep.X + 1, sheep.Z)));
        Assert.True(w.Apply(new Command(1, 1, CommandKind.Interact, sheep.Id, 0, 0)).Applied);
        Assert.Equal(2, w.Inventories.Count(1, Block.Wool));

        Assert.Equal(EditError.OutOfReach, w.Apply(new Command(1, 2, CommandKind.Interact, deer.Id, 0, 0)).Error);
        w.MovePlayer(1, Near(w, new Point(deer.X + 1, deer.Z)));
        Assert.Equal(EditError.Wild, w.Apply(new Command(1, 3, CommandKind.Interact, deer.Id, 0, 0)).Error);
        Assert.Equal(EditError.NoCreature, w.Apply(new Command(1, 4, CommandKind.Interact, 9999, 0, 0)).Error);
    }

    [Fact]
    public void IdOwnerBondAndProduce_SurviveARestart_AndTheSimulationContinuesIdentically()
    {
        using var dir = new TempDir();
        string hashAfter;
        int henId;
        using (var store = new SqliteWorldStore(dir.Db))
        {
            var w = store.LoadOrCreate(42);
            var hen = First(w, Species.Chicken);
            henId = hen.Id;
            w.AddPlayer(1, "Alex", Near(w, new Point(hen.X + 1, hen.Z)));
            w.Apply(new Command(1, 1, CommandKind.Interact, hen.Id, 0, 0));
            for (var t = 0; t < 150; t++) w.Step();
            store.Commit(w);
            for (var t = 0; t < 100; t++) w.Step(); // the run that never crashed
            hashAfter = StateCodec.Hash(w);
        } // crash: the 100 steps after the commit are lost

        using (var store = new SqliteWorldStore(dir.Db))
        {
            var w = store.LoadOrCreate(42);
            var hen = w.Sim.Creatures.Single(c => c.Id == henId);
            Assert.Equal(1, hen.Owner);
            Assert.Equal(Creatures.ClaimBond, hen.Bond);
            Assert.Equal(20, w.Sim.Creatures.Count);
            for (var t = 0; t < 100; t++) w.Step();
            Assert.Equal(hashAfter, StateCodec.Hash(w));
        }
    }

    [Fact]
    public void OldSaveWithoutAnimals_GetsThemOnceOnLoad()
    {
        var w = NewWorld();
        var json = StateCodec.Serialize(w.Sim);
        var old = StateCodec.Deserialize(json);
        old.Creatures.Clear();
        old.CreaturesSeeded = false;
        old.NextCreatureId = 1;
        var loaded = StateCodec.Restore(42, old, [], [], [], []);
        Assert.Equal(13, loaded.Sim.Creatures.Count);
        var again = StateCodec.Restore(42, StateCodec.Deserialize(StateCodec.Serialize(loaded.Sim)), [], [], [], []);
        Assert.Equal(13, again.Sim.Creatures.Count); // not seeded twice
    }

    [Fact]
    public void TwoLanClients_SeeTheSameAnimals_AndTheSameResult()
    {
        using var f = new NetFixture(stepEvery: 1_000_000); // frozen: animals stay where the test puts them
        var alex = f.Join(1, "Alex");
        var bea = f.Join(2, "Bea");
        var w = f.Server.World;
        var me = w.Player(1)!;
        var hen = First(w, Species.Chicken);
        var spot = Near(w, new Point(me.X + 1, me.Z));
        (hen.X, hen.Z, hen.Produce) = (spot.X, spot.Z, 2);

        f.Run(until: () => alex.Creatures.TryGetValue(hen.Id, out var a) && a.X == hen.X && bea.Creatures.ContainsKey(hen.Id));
        Assert.Equal(alex.Creatures.Keys.Order(), bea.Creatures.Keys.Order());
        Assert.All(alex.Creatures, kv => Assert.Equal(kv.Value, bea.Creatures[kv.Key]));

        var id = alex.Interact(hen.Id);
        f.Run(until: () => alex.Acks.ContainsKey(id) && bea.Creatures.TryGetValue(hen.Id, out var b) && b.Owner == 1);
        Assert.True(alex.Acks[id].Flags.HasFlag(AckFlags.Applied));
        f.Run(until: () => alex.Inventory.GetValueOrDefault(Block.Egg) == 2 && alex.Creatures[hen.Id].Owner == 1);
        Assert.Equal(new CreatureView(Species.Chicken, hen.X, hen.Z, 1, Creatures.ClaimBond, 0), bea.Creatures[hen.Id]);
        Assert.Equal(alex.Creatures[hen.Id], bea.Creatures[hen.Id]);
        Assert.Equal(0, bea.Inventory.GetValueOrDefault(Block.Egg));
    }

    [Fact]
    public void Herding_UsesTheEntranceAndPersistsAcrossLanRestart()
    {
        using var f = new NetFixture(stepEvery: 1_000_000);
        var alex = f.Join(1, "Alex");
        var bea = f.Join(2, "Bea");
        var w = f.Server.World;
        Assert.True(AnimalPen.IsIntact(w));
        var home = AnimalPen.Home(w);
        var start = new Point(home.X - 3, home.Z - 5);
        var hen = First(w, Species.Chicken);
        var player = w.Player(1)!;
        (hen.X, hen.Z) = (start.X, start.Z);
        (player.X, player.Z, player.FeetY) = (start.X, start.Z, null);

        var claim = alex.Interact(hen.Id);
        f.Run(until: () => alex.Acks.ContainsKey(claim));
        Assert.True(alex.Acks[claim].Flags.HasFlag(AckFlags.Applied));
        (w.Player(2)!.X, w.Player(2)!.Z, w.Player(2)!.FeetY) = (start.X, start.Z, null);
        var denied = bea.Herd(hen.Id);
        f.Run(until: () => bea.Acks.ContainsKey(denied));
        Assert.Equal(EditError.NotYours, bea.Acks[denied].Error);

        var follow = alex.Herd(hen.Id);
        f.Run(until: () => alex.Acks.ContainsKey(follow) && bea.Creatures[hen.Id].Following);
        Assert.True(alex.Acks[follow].Flags.HasFlag(AckFlags.Applied));
        (player.X, player.Z) = (home.X, home.Z);
        for (var i = 0; i < 12; i++) w.Step();
        Assert.True(AnimalPen.Contains(w, hen.Pos));
        Assert.True(hen.Pos.Chebyshev(home) <= Creatures.InteractReach);

        var settle = alex.Herd(hen.Id);
        f.Run(until: () => alex.Acks.ContainsKey(settle) && bea.Creatures[hen.Id].PenResident);
        Assert.True(alex.Acks[settle].Flags.HasFlag(AckFlags.Applied));
        Assert.False(bea.Creatures[hen.Id].Following);
        f.CrashAndRestart(stepEvery: 1_000_000);
        var saved = f.Server.World.Sim.Creatures.Single(c => c.Id == hen.Id);
        Assert.True(AnimalPen.IsIntact(f.Server.World));
        Assert.True(saved.PenResident);
        Assert.Equal(home, saved.Home);
    }

    [Fact]
    public void Crawler_WarnsBeforeStrikingAndCanBeDefeatedAfterDodging()
    {
        var w = NewWorld();
        var crawler = First(w, Species.Crawler);
        var at = crawler.Pos;
        var p = w.AddPlayer(1, "Alex", at);
        var y = CrawlerCave.FloorHeight(w.World.Generator);
        p.FeetY = y;
        var attack = new Command(1, 1, CommandKind.HuntAnimal, crawler.Id, 0, 0);

        Assert.True(w.Apply(attack).Applied);
        Assert.Equal(CrawlerMood.Windup, crawler.Mood);
        Assert.Equal(EditError.HuntCooldown, w.Apply(attack with { Id = 2 }).Error);
        p.X += 2;
        for (var i = 0; i < 4; i++) w.Step();
        Assert.Equal(100, p.Health);
        Assert.Equal(CrawlerMood.Recovering, crawler.Mood);
        p.X = at.X;
        Assert.True(w.Apply(attack with { Id = 3 }).Applied);
        for (var i = 0; i < 10; i++) w.Step();
        Assert.Equal(75, p.Health);
        Assert.True(w.Apply(attack with { Id = 4 }).Applied);
        for (var i = 0; i < 2; i++) w.Step();
        var final = attack with { Id = 5 };
        Assert.True(w.Apply(final).Applied);
        Assert.True(w.Apply(final).Duplicate);
        Assert.DoesNotContain(crawler, w.Sim.Creatures);
        Assert.Equal(1, w.Inventories.Count(1, Block.CrawlerShell));
    }

    [Fact]
    public void Crawler_FeedingConsumesOneEggPerAcceptedOfferAndPersistsTrust()
    {
        using var dir = new TempDir();
        int id;
        using (var store = new SqliteWorldStore(dir.Db))
        {
            var w = store.LoadOrCreate(42);
            var c = First(w, Species.Crawler);
            id = c.Id;
            var p = w.AddPlayer(1, "Alex", c.Pos);
            var other = w.AddPlayer(2, "Bea", c.Pos);
            var y = CrawlerCave.FloorHeight(w.World.Generator);
            var offer = new Command(1, 2, CommandKind.Interact, id, 0, 0);
            Assert.Equal(EditError.OutOfReach, w.Apply(offer with { Id = 1 }).Error);
            p.FeetY = other.FeetY = y;
            Assert.Equal(EditError.NoItem, w.Apply(offer).Error);
            w.Inventories.Add(1, Block.Egg, 4);
            w.Inventories.Add(2, Block.Egg, 1);
            c.Timer = 1;
            Assert.Equal(EditError.CreatureAgitated, w.Apply(offer with { Id = 3 }).Error);
            c.Timer = 0;

            offer = offer with { Id = 4 };
            Assert.True(w.Apply(offer).Applied);
            Assert.True(w.Apply(offer).Duplicate);
            Assert.Equal(EditError.FeedingCooldown, w.Apply(offer with { Id = 5 }).Error);
            Assert.Equal(EditError.NotYours, w.Apply(offer with { Player = 2, Id = 1 }).Error);
            Assert.Equal(3, w.Inventories.Count(1, Block.Egg));
            Assert.Equal(1, w.Inventories.Count(2, Block.Egg));
            store.Commit(w);
        }
        using var restored = new SqliteWorldStore(dir.Db);
        var loaded = restored.LoadOrCreate(42);
        var crawler = First(loaded, Species.Crawler);
        Assert.Equal(25, crawler.Bond);
        Assert.Equal(EditError.FeedingCooldown, loaded.Apply(new Command(1, 6, CommandKind.Interact, id, 0, 0)).Error);
        for (var offerId = 7; offerId <= 9; offerId++)
        {
            for (var i = 0; i < CrawlerCave.FeedingInterval; i++) loaded.Step();
            Assert.True(loaded.Apply(new Command(1, offerId, CommandKind.Interact, id, 0, 0)).Applied);
        }
        Assert.Equal(1, crawler.Owner);
        Assert.Equal(100, crawler.Bond);
        Assert.Equal(0, loaded.Inventories.Count(1, Block.Egg));
        Assert.Equal(EditError.AlreadyBonded, loaded.Apply(new Command(1, 10, CommandKind.Interact, id, 0, 0)).Error);
    }

    [Fact]
    public void Crawler_FollowsExcavationNoiseAndAvoidsDaylight()
    {
        var w = NewWorld();
        var crawler = First(w, Species.Crawler);
        var start = crawler.Pos;
        var y = CrawlerCave.FloorHeight(w.World.Generator);
        var p = w.AddPlayer(1, "Alex", start with { X = start.X + 2 });
        p.FeetY = y;
        var wall = new BlockPos(start.X + 4, y, start.Z);
        Assert.True(w.Apply(new Command(1, 1, CommandKind.Mine, wall.X, wall.Y, wall.Z)).Applied);
        w.Step();
        Assert.Equal(CrawlerMood.Investigating, crawler.Mood);
        Assert.Equal(start.X + 1, crawler.X);
        var lit = crawler.Pos;
        for (var blockY = y + 2; blockY < VoxelWorld.SizeY; blockY++)
            w.World.SetBlock(lit.X, blockY, lit.Z, Block.Air);
        w.Step();
        Assert.Equal(CrawlerMood.AvoidingLight, crawler.Mood);
        Assert.NotEqual(lit, crawler.Pos);
        Assert.True(Walkability.CanStandAt(w.World, crawler.X, y, crawler.Z));
    }

    [Fact]
    public void Crawler_LanClientsSeeUndergroundHeightAndOneInstanceAfterRestart()
    {
        using var f = new NetFixture(stepEvery: 1_000_000);
        var a = f.Join(1, "Alex");
        var b = f.Join(2, "Bea");
        var w = f.Server.World;
        var crawler = First(w, Species.Crawler);
        var y = CrawlerCave.FloorHeight(w.World.Generator);
        foreach (var p in w.Sim.Players)
            (p.X, p.Z, p.FeetY) = (crawler.X, crawler.Z, y);
        f.Run(until: () => a.Creatures.ContainsKey(crawler.Id) && b.Creatures.ContainsKey(crawler.Id));
        Assert.Equal((short)y, a.Creatures[crawler.Id].FeetY);
        Assert.Equal(a.Creatures[crawler.Id], b.Creatures[crawler.Id]);
        f.Store.Commit(w);
        f.CrashAndRestart(stepEvery: 1_000_000);
        Assert.Equal(crawler.Id, Assert.Single(f.Server.World.Sim.Creatures, c => c.Species == Species.Crawler).Id);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(42)]
    [InlineData(2026)]
    public void CrawlerCave_RampCanBeWalkedInBothDirections(int seed)
    {
        var w = GameWorld.CreateNew(seed);
        Assert.True(w.Sim.CrawlerCaveBuilt);
        var at = CrawlerCave.Entrance(w.World.Generator);
        var heights = new List<int> { w.StandHeight(at with { Z = at.Z - 1 }) };
        for (var z = at.Z; z < at.Z + 12; z++)
        {
            var height = Walkability.StepHeight(w.World, at.X, z, heights[^1]);
            Assert.NotEqual(Walkability.NoGround, height);
            heights.Add(height);
        }
        Assert.Equal(8, heights[0] - heights[^1]);
        Assert.True(Block.IsTerrain(w.World.GetBlock(at.X, heights[^1] + 3, at.Z + 11)));
        for (var i = heights.Count - 2; i >= 0; i--)
            Assert.Equal(heights[i], Walkability.StepHeight(w.World, at.X, at.Z + i - 1, heights[i + 1]));
    }

    [Fact]
    public void CrawlerCave_OldSavePreservesEditedEntrance()
    {
        using var dir = new TempDir();
        var generator = new ValleyGenerator(42);
        var entrance = CrawlerCave.Entrance(generator);
        var y = generator.SurfaceHeight(entrance.X, entrance.Z);
        using (var store = new SqliteWorldStore(dir.Db))
        {
            var old = store.LoadOrCreate(42);
            var terrain = new VoxelWorld(generator);
            for (var x = entrance.X - 3; x <= entrance.X + 3; x++)
            for (var z = entrance.Z; z < entrance.Z + 15; z++)
            for (var height = y - 10; height <= y + 3; height++)
                old.World.SetBlock(x, height, z, terrain.GetBlock(x, height, z));
            old.Sim.CrawlerCaveChecked = false;
            old.Sim.CrawlerCaveBuilt = false;
            old.World.SetBlock(entrance.X, y, entrance.Z, Block.Planks);
            store.Commit(old);
        }

        using var saved = new SqliteWorldStore(dir.Db);
        var world = saved.LoadOrCreate(42);
        Assert.True(world.Sim.CrawlerCaveChecked);
        Assert.False(world.Sim.CrawlerCaveBuilt);
        Assert.Equal(Block.Planks, world.World.GetBlock(entrance.X, y, entrance.Z));
    }

    [Fact]
    public void PennedSheep_RetreatsUnderTheRoof()
    {
        var w = NewWorld();
        var center = AnimalPen.ShelterCenter(w);
        var floor = w.World.Generator.SurfaceHeight(center.X, center.Z) + 1;
        Assert.Equal(floor, w.StandHeight(center));
        var roof = Enumerable.Range(floor + 2, 8)
            .First(y => w.World.GetBlock(center.X, y, center.Z) == Block.Thatch);
        var home = AnimalPen.Home(w);
        var sheep = First(w, Species.Sheep);
        var wolf = First(w, Species.Wolf);
        (sheep.X, sheep.Z, sheep.Home, sheep.PenResident) = (home.X, home.Z, home, true);
        (wolf.X, wolf.Z, wolf.Home) = (home.X, home.Z, home);
        for (var i = 0; i < 8; i++) w.Step();
        Assert.Equal(center, sheep.Pos);

        w.World.SetBlock(center.X, roof, center.Z, Block.Air);
        Assert.False(AnimalPen.SeekShelter(w, sheep));
    }

    [Fact]
    public void OldPen_PreservesAnEditedShelterSiteAcrossReload()
    {
        using var dir = new TempDir();
        var center = AnimalPen.ShelterCenter(NewWorld());
        var floor = 0;
        using (var store = new SqliteWorldStore(dir.Db))
        {
            var w = store.LoadOrCreate(42);
            floor = w.StandHeight(center);
            for (var x = center.X - 2; x <= center.X + 2; x++)
            for (var z = center.Z - 1; z <= center.Z + 1; z++)
            for (var y = w.World.Generator.SurfaceHeight(x, z) + 1; y < VoxelWorld.SizeY; y++)
                if (w.World.GetBlock(x, y, z) is Block.Thatch or Block.Log)
                    w.World.SetBlock(x, y, z, Block.Air);
            w.World.SetBlock(center.X, floor, center.Z, Block.Stone);
            w.Sim.AnimalShelterChecked = false;
            store.Commit(w);
        }
        using var saved = new SqliteWorldStore(dir.Db);
        var restored = saved.LoadOrCreate(42);
        Assert.True(restored.Sim.AnimalShelterChecked);
        Assert.Equal(Block.Stone, restored.World.GetBlock(center.X, floor, center.Z));
        Assert.All(Enumerable.Range(floor, 8),
            y => Assert.NotEqual(Block.Thatch, restored.World.GetBlock(center.X, y, center.Z)));
    }

    [Fact]
    public void Pen_ProtectsLivestockUntilFenceIsDamaged()
    {
        var w = NewWorld();
        Assert.True(AnimalPen.IsIntact(w));
        var at = AnimalPen.Home(w);
        var sheep = First(w, Species.Sheep);
        var wolf = First(w, Species.Wolf);
        w.Sim.Creatures.RemoveAll(c => c != sheep && c != wolf);
        (sheep.X, sheep.Z, sheep.Home, sheep.Fleeing, sheep.PenResident) = (at.X, at.Z, at, 10, true);
        (wolf.X, wolf.Z, wolf.Home, wolf.Timer) = (at.X, at.Z, at, Creatures.WolfHungerSteps);
        w.Step();
        Assert.Contains(sheep, w.Sim.Creatures);

        var fence = new Point(at.X - 1, at.Z - 4);
        var surface = w.World.Generator.SurfaceHeight(fence.X, fence.Z);
        w.World.SetBlock(fence.X, surface + 2, fence.Z, Block.Air);
        Assert.False(AnimalPen.IsIntact(w));
        w.Step();
        Assert.DoesNotContain(sheep, w.Sim.Creatures);
    }

    /// <summary>A player in a tunnel five blocks under the surface, directly below an animal's column.</summary>
    private static PlayerState PlayerInTunnelUnder(GameWorld w, Point column)
    {
        var p = w.AddPlayer(1, "Alex", column);
        var depth = w.PlayerHeight(p) - 5;
        w.World.SetBlock(column.X, depth, column.Z, Block.Air);
        w.World.SetBlock(column.X, depth + 1, column.Z, Block.Air);
        p.FeetY = depth;
        return p;
    }

    [Fact]
    public void PlayerInTunnelBelow_CannotInteractThroughTheCeiling()
    {
        var w = NewWorld();
        var hen = First(w, Species.Chicken);
        hen.Produce = 2;
        var p = PlayerInTunnelUnder(w, hen.Pos);
        Assert.True(w.StandHeight(hen.Pos) > w.PlayerHeight(p) + Creatures.InteractHeight);

        Assert.Equal(EditError.OutOfReach, w.Apply(new Command(1, 1, CommandKind.Interact, hen.Id, 0, 0)).Error);
        Assert.Null(hen.Owner);
        Assert.Equal(0, w.Inventories.Count(1, Block.Egg));

        p.FeetY = null; // back up on the surface at the same column
        Assert.True(w.Apply(new Command(1, 2, CommandKind.Interact, hen.Id, 0, 0)).Applied);
        Assert.Equal(2, w.Inventories.Count(1, Block.Egg));
    }

    [Fact]
    public void PlayerInTunnelBelow_NeitherScaresDeerNorGuardsSheep()
    {
        var w = NewWorld();
        var deer = First(w, Species.Deer);
        var start = deer.Pos;
        PlayerInTunnelUnder(w, new Point(deer.X + 2, deer.Z));
        for (var t = 0; t < 4; t++) w.Step();
        Assert.True(deer.Fleeing == 0, $"deer fled from a player in the rock: {start} -> {deer.Pos}");

        var w2 = NewWorld();
        var wolf = First(w2, Species.Wolf);
        var sheep = First(w2, Species.Sheep);
        wolf.Timer = Creatures.WolfHungerSteps;
        var at = Near(w2, new Point(wolf.X + 5, wolf.Z));
        (sheep.X, sheep.Z) = (at.X, at.Z);
        PlayerInTunnelUnder(w2, sheep.Pos); // right below the sheep, but under five blocks of ground
        for (var t = 0; t < 60 && w2.Sim.Creatures.Contains(sheep); t++) w2.Step();
        Assert.DoesNotContain(sheep, w2.Sim.Creatures);
    }
}
