using World.Core.Nav;
using World.Core.Voxel;

namespace World.Core.Sim;

public enum Species : byte { Chicken, Sheep, Deer, Wolf, Crawler, RootStag, Boar, Hare }
public enum CrawlerMood : byte { Resting, Investigating, AvoidingLight, Windup, Recovering }

/// <summary>
/// One animal, persisted with the rest of <see cref="SimState"/>. The id never changes and is never
/// reused, so ownership and bond survive restarts and can be referenced by events later.
/// </summary>
public sealed class CreatureRecord
{
    public int Id { get; set; }
    public Species Species { get; set; }
    public int X { get; set; }
    public int Z { get; set; }
    /// <summary>Centre of its range: the farm yard, the pasture, the forest edge or the pack's territory.</summary>
    public Point Home { get; set; }
    /// <summary>Owning player, or null until claimed or bonded.</summary>
    public int? Owner { get; set; }
    /// <summary>Trust in its owner, 0..100.</summary>
    public int Bond { get; set; }
    /// <summary>Eggs or wool ready to collect.</summary>
    public int Produce { get; set; }
    /// <summary>Steps since the last produce (livestock) or since the last meal (wolf).</summary>
    public int Timer { get; set; }
    /// <summary>Steps it keeps fleeing after the threat is out of sight.</summary>
    public int Fleeing { get; set; }

    public int? TrustVisitor { get; set; }
    public Point TrustPosition { get; set; }
    public int TrustSteps { get; set; }

    public bool Following { get; set; }
    public bool PenResident { get; set; }

    public long BornTick { get; set; }
    public bool IsJuvenile(long tick) => BornTick > 0 && tick - BornTick <
        (Creatures.IsLivestock(Species) ? LivestockPopulation.MaturityAge : WildlifePopulation.MaturityAge);
    public int? CombatTarget { get; set; }
    public Point StrikeAt { get; set; }
    public long NextAttackTick { get; set; }
    public bool RaidReturning { get; set; }
    public int HuntHits { get; set; }
    public long NextFeedingTick { get; set; }
    public Point? NoiseTarget { get; set; }
    public CrawlerMood Mood { get; set; }

    public Point Pos => new(X, Z);
}

/// <summary>
/// Small server-side animal simulation for the slice (docs/KREATUREN.md, first package). Integer
/// only and with its own random sequence (<see cref="SimState.CreatureRng"/>), so the village keeps
/// behaving exactly as before and a restart continues identically. Animals move one column per
/// simulation step like NPCs (a hunting wolf two), only over walkable ground with at most one block
/// height difference, and never block building.
/// </summary>
public static class Creatures
{
    public const int InteractReach = 2;
    /// <summary>Most height difference between a player's feet and an animal for interacting: one step plus arm.</summary>
    public const int InteractHeight = 2;
    /// <summary>Players more than this below or above an animal (in a tunnel, on a tower) do not exist for it.</summary>
    public const int SenseHeight = 3;
    public const int MaxBond = 100;
    public const int ClaimBond = 10;
    public const int CareBond = 5;
    /// <summary>Steps between two eggs (60 s) and between two wool growths (60 s, two make a fleece).</summary>
    public const int ProduceEvery = 120;
    /// <summary>A wolf hunts again 5 minutes after a meal.</summary>
    public const int WolfHungerSteps = 600;
    public const int WolfPreyRadius = 10;
    public const int WolfShyRadius = 5;
    public const int DeerShyRadius = 7;
    private const int DeerTrustMinDistance = 5;
    internal const int DeerTrustInterval = 20;
    private const int DeerTrustGain = 25;
    public const int PredatorAlarmRadius = 6;
    public const int FleeSteps = 6;

    public static ushort ProduceItem(Species s) => s == Species.Chicken ? Block.Egg : Block.Wool;
    public static int ProduceCap(Species s) => s == Species.Chicken ? 3 : 2;
    public static bool IsHuntable(Species s) => s is Species.Deer or Species.Wolf or Species.Boar or Species.Hare;
    public static bool IsLivestock(Species s) => s is Species.Chicken or Species.Sheep;
    public static int Range(Species s) => s switch { Species.Chicken => 5, Species.Sheep => 10, Species.Deer => 14, Species.Hare => 9, Species.Boar => 13, _ => 25 };

    public static string Name(Species s) => s switch
    {
        Species.Chicken => "Huhn", Species.Sheep => "Schaf", Species.Deer => "Reh", Species.Crawler => "Grubenkrabbler", Species.RootStag => "Wurzelhirsch", Species.Boar => "Wildschwein", Species.Hare => "Feldhase", _ => "Wolf",
    };

    /// <summary>The first package: four chickens in the yard, four sheep on the east pasture, three deer at the forest edge, two wolves.</summary>
    internal static void EnsureSeeded(GameWorld w)
    {
        if (w.Sim.CreaturesSeeded) return;
        w.Sim.CreaturesSeeded = true;
        var g = w.World.Generator;
        var rx = g.RiverX(ValleyGenerator.BridgeZ);
        var center = ValleySetup.VillageCenter(g);
        var (fMinX, fMinZ, _, fMaxZ) = g.Forest;
        var fMidZ = (fMinZ + fMaxZ) / 2;
        Add(w, Species.Chicken, new Point(center.X - 10, center.Z + 22), 4);
        Add(w, Species.Sheep, new Point(rx + 45, ValleyGenerator.BridgeZ + 60), 4); // between the fields and the forest: wolves can reach them
        Add(w, Species.Deer, new Point(fMinX + 4, fMidZ - 30), 3);
        Add(w, Species.Wolf, new Point(fMinX + 20, fMidZ + 20), 2);
    }

    internal static bool SeedFieldWildlife(GameWorld w)
    {
        if (w.Sim.FieldWildlifeSeeded) return false;
        w.Sim.FieldWildlifeSeeded = true;
        var g = w.World.Generator;
        Add(w, Species.Hare, new Point(g.RiverX(585) + 35, 585), 3);
        Add(w, Species.Boar, new Point(g.Forest.MinX + 4, g.Forest.MaxZ + 5), 2);
        return true;
    }

    private static void Add(GameWorld w, Species s, Point home, int count)
    {
        home = ValleySetup.Walkable(w, home);
        for (var i = 0; i < count; i++)
        {
            var at = ValleySetup.Walkable(w, new Point(home.X + i % 2 * 2, home.Z + i / 2 * 2));
            w.Sim.Creatures.Add(new CreatureRecord
            {
                Id = w.Sim.NextCreatureId++, Species = s, X = at.X, Z = at.Z, Home = home,
                Timer = i * 17, // staggered: not every chicken lays in the same step
            });
        }
    }

    // ---- Simulation step. ----

    internal static void Step(GameWorld w, IReadOnlySet<int>? activePlayers)
    {
        var safePen = AnimalPen.IsIntact(w);
        // A fixed order (by id) keeps the result independent of how the list was built.
        foreach (var c in w.Sim.Creatures.OrderBy(c => c.Id).ToList())
        {
            if (!w.Sim.Creatures.Contains(c)) continue; // eaten earlier in this step
            if (IsLivestock(c.Species) && !c.IsJuvenile(w.Tick) && c.Produce < ProduceCap(c.Species) && ++c.Timer >= ProduceEvery)
                (c.Produce, c.Timer) = (c.Produce + 1, 0);
            switch (c.Species)
            {
                case Species.Chicken or Species.Sheep:
                    if (c.Following) { Follow(w, c); break; }
                    if (Nearest(w, c, Species.Wolf, PredatorAlarmRadius) is { } wolf)
                    {
                        if (!safePen || !c.PenResident || !AnimalPen.Contains(w, c.Pos) || !AnimalPen.SeekShelter(w, c))
                            Flee(w, c, wolf);
                    }
                    else Calm(w, c, everyOther: c.Species == Species.Chicken);
                    break;
                case Species.Hare:
                    if (Threat(w, c) is { } danger) Flee(w, c, danger);
                    else Calm(w, c, everyOther: true);
                    break;
                case Species.Boar:
                    StepBoar(w, c, activePlayers);
                    break;
                case Species.Deer:
                    if (BuildWildTrust(w, c, activePlayers)) break;
                    if (Threat(w, c) is { } t) Flee(w, c, t);
                    else Calm(w, c, everyOther: true);
                    break;
                case Species.RootStag:
                    RootStag.Step(w, c, activePlayers);
                    break;
                case Species.Crawler:
                    CrawlerCave.Step(w, c, activePlayers);
                    break;
                case Species.Wolf:
                    if (w.Sim.WolfRaid?.Wolves.Contains(c.Id) == true) break;
                    if (SettlementDefense.ReturnToTerritory(w, c)) break;
                    if (c.Following && c.Owner != null) Follow(w, c);
                    else if (!BuildWildTrust(w, c, activePlayers)) Wolf(w, c, safePen);
                    break;
            }
        }
    }

    private static void StepBoar(GameWorld w, CreatureRecord boar, IReadOnlySet<int>? activePlayers)
    {
        if (boar.CombatTarget is not { } id || w.Player(id) is not { } target ||
            target.Health == 0 || (activePlayers != null && !activePlayers.Contains(id)) ||
            !SameLevel(w, target, w.StandHeight(boar.Pos), 1) ||
            boar.Pos.Chebyshev(new Point(target.X, target.Z)) > 6)
        {
            boar.CombatTarget = null;
            boar.Mood = CrawlerMood.Resting;
            Calm(w, boar, everyOther: true);
            return;
        }

        if (w.Tick < boar.NextAttackTick) return;
        var targetPosition = new Point(target.X, target.Z);
        if (boar.Mood == CrawlerMood.Recovering)
        {
            WarnBoar(w, boar, target);
            return;
        }

        for (var i = 0; i < 3 && boar.Pos.Chebyshev(boar.StrikeAt) > 0; i++)
            Move(w, boar, boar.StrikeAt, toward: true, Range(Species.Boar) * 2);
        if (boar.Pos.Chebyshev(targetPosition) == 0 && targetPosition.Chebyshev(boar.StrikeAt) <= 1)
            target.TakeDamage(20, w.Tick);
        boar.Mood = CrawlerMood.Recovering;
        boar.NextAttackTick = w.Tick + 6;
    }

    private static void WarnBoar(GameWorld w, CreatureRecord boar, PlayerState player)
    {
        boar.CombatTarget = player.Id;
        boar.StrikeAt = new Point(player.X, player.Z);
        boar.Mood = CrawlerMood.Windup;
        boar.NextAttackTick = w.Tick + 4;
    }

    private static bool BuildWildTrust(GameWorld w, CreatureRecord animal, IReadOnlySet<int>? activePlayers)
    {
        if (animal.Owner != null) return false;
        var isDeer = animal.Species == Species.Deer;
        var minimum = isDeer ? DeerTrustMinDistance : WolfShyRadius + 1;
        var maximum = isDeer ? DeerShyRadius : WolfShyRadius + 3;
        var player = FindNearestPlayer(w, animal.Pos, maximum, activePlayers: activePlayers);
        if (animal.Fleeing > 0 || player == null ||
            Dist2(new Point(player.X, player.Z), animal.Pos) < minimum * minimum ||
            (isDeer && Nearest(w, animal, Species.Wolf, DeerShyRadius + 1) != null))
        {
            animal.TrustSteps = 0;
            return false;
        }

        var at = new Point(player.X, player.Z);
        if (animal.TrustVisitor != player.Id)
        {
            animal.TrustVisitor = player.Id;
            animal.Bond = 0;
            animal.TrustSteps = 0;
        }
        else if (animal.TrustPosition != at)
        {
            animal.TrustSteps = 0;
            animal.TrustPosition = at;
            return false;
        }

        animal.TrustPosition = at;
        animal.Fleeing = 0;
        if (++animal.TrustSteps >= DeerTrustInterval)
        {
            animal.TrustSteps = 0;
            animal.Bond = Math.Min(MaxBond, animal.Bond + DeerTrustGain);
            if (animal.Bond == MaxBond) animal.Owner = player.Id;
        }
        return true;
    }

    /// <summary>Deer flee from players and wolves early.</summary>
    private static Point? Threat(GameWorld w, CreatureRecord c)
    {
        var player = NearestPlayer(w, c.Pos, DeerShyRadius, c.Owner);
        var wolf = Nearest(w, c, Species.Wolf, DeerShyRadius + 1);
        if (player is { } p && (wolf is not { } q || Dist2(p, c.Pos) <= Dist2(q, c.Pos))) return p;
        return wolf;
    }

    private static void Wolf(GameWorld w, CreatureRecord c, bool safePen)
    {
        c.Timer++;
        // Keeps its distance to people, with a margin once it has turned away (no dithering at the edge).
        if (NearestPlayer(w, c.Pos, c.Fleeing > 0 ? WolfShyRadius + 3 : WolfShyRadius, c.Owner) is { } player) { Flee(w, c, player); return; }
        c.Fleeing = 0;
        var prey = c.Owner == null && c.Timer >= WolfHungerSteps ? NearestPrey(w, c, safePen) : null;
        if (prey == null) { Wander(w, c); return; }
        for (var i = 0; i < 2 && c.Pos.Chebyshev(prey.Pos) > 1; i++) Move(w, c, prey.Pos, toward: true, Range(Species.Wolf) * 2);
        if (c.Pos.Chebyshev(prey.Pos) > 1) return;
        w.Sim.Creatures.Remove(prey); // the owner loses it: a reason to guard the flock
        c.Timer = 0;
    }

    private static CreatureRecord? NearestPrey(GameWorld w, CreatureRecord wolf, bool safePen) =>
        w.Sim.Creatures.Where(o => IsLivestock(o.Species) && Dist2(o.Pos, wolf.Pos) <= WolfPreyRadius * WolfPreyRadius &&
                                   !(safePen && AnimalPen.Contains(w, o.Pos)) && NearestPlayer(w, o.Pos, WolfShyRadius + 1) == null) // a guarded animal is safe
            .OrderBy(o => Dist2(o.Pos, wolf.Pos)).ThenBy(o => o.Id).FirstOrDefault();

    private static void Follow(GameWorld w, CreatureRecord c)
    {
        if (c.Owner is not { } owner || w.Player(owner) is not { } p ||
            !SameLevel(w, p, w.StandHeight(c.Pos), SenseHeight)) return;
        var goal = new Point(p.X, p.Z);
        if (w.Paths.Find(c.Pos, goal, maxNodes: 2048) is not { Count: > 3 } path) return;
        var next = path[Math.Min(2, path.Count - 3)];
        (c.X, c.Z, c.Fleeing) = (next.X, next.Z, 0);
    }

    private static void Flee(GameWorld w, CreatureRecord c, Point from)
    {
        c.Fleeing = FleeSteps;
        Move(w, c, from, toward: false, Range(c.Species) * 2);
    }

    /// <summary>No threat: a fleeing animal keeps running a few steps, then it grazes and drifts home.</summary>
    private static void Calm(GameWorld w, CreatureRecord c, bool everyOther)
    {
        if (c.Fleeing > 0) { c.Fleeing--; return; }
        if (everyOther && (w.Tick + c.Id) % 2 == 0) return;
        Wander(w, c);
    }

    private static void Wander(GameWorld w, CreatureRecord c)
    {
        var range = Range(c.Species);
        if (Dist2(c.Pos, c.Home) > range * range) { Move(w, c, c.Home, toward: true, range * 2); return; }
        var rng = w.Sim.CreatureRng;
        var roll = Rng.Next(ref rng, 12);
        w.Sim.CreatureRng = rng;
        if (roll >= Neighbours.Length) return; // a third of the time it stays and grazes
        var to = new Point(c.X + Neighbours[roll].X, c.Z + Neighbours[roll].Z);
        if (Dist2(to, c.Home) <= range * range && CanStep(w, c, to)) (c.X, c.Z) = (to.X, to.Z);
    }

    /// <summary>One column toward or away from a point: the walkable neighbour with the best distance, within the leash.</summary>
    private static void Move(GameWorld w, CreatureRecord c, Point target, bool toward, int leash)
    {
        Point? best = null;
        var bestScore = toward ? Dist2(c.Pos, target) : -Dist2(c.Pos, target);
        foreach (var n in Neighbours)
        {
            var to = new Point(c.X + n.X, c.Z + n.Z);
            if (Dist2(to, c.Home) > leash * leash || !CanStep(w, c, to)) continue;
            var score = toward ? Dist2(to, target) : -Dist2(to, target);
            if (score < bestScore) (best, bestScore) = (to, score);
        }
        if (best is { } b) (c.X, c.Z) = (b.X, b.Z);
    }

    private static readonly Point[] Neighbours = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1), new(1, 1), new(-1, -1), new(1, -1), new(-1, 1)];

    private static bool CanStep(GameWorld w, CreatureRecord c, Point to)
    {
        var from = c.Pos;
        if (c.PenResident && AnimalPen.Contains(w, from) && !AnimalPen.Contains(w, to)) return false;
        if (!VoxelWorld.InBounds(to.X, 0, to.Z)) return false;
        var h = w.StandHeight(to);
        if (h == Walkability.NoGround) return false;
        var f = w.StandHeight(from);
        return f == Walkability.NoGround || Math.Abs(h - f) <= 1;
    }

    private static Point? NearestPlayer(GameWorld w, Point at, int radius, int? ignore = null)
    {
        var player = FindNearestPlayer(w, at, radius, ignore);
        return player == null ? null : new Point(player.X, player.Z);
    }

    private static PlayerState? FindNearestPlayer(GameWorld w, Point at, int radius, int? ignore = null,
        IReadOnlySet<int>? activePlayers = null)
    {
        PlayerState? best = null;
        var bestDistance = radius * radius;
        var y = w.StandHeight(at);
        foreach (var p in w.Sim.Players)
        {
            if (p.Id == ignore || (activePlayers != null && !activePlayers.Contains(p.Id))) continue;
            var distance = Dist2(new Point(p.X, p.Z), at);
            if (distance > bestDistance || (best != null && distance == bestDistance) || !SameLevel(w, p, y, SenseHeight)) continue;
            (best, bestDistance) = (p, distance);
        }
        return best;
    }

    /// <summary>Player feet and the animal's ground within the height limit (the animal stands on the surface it walks on).</summary>
    private static bool SameLevel(GameWorld w, PlayerState p, int animalY, int limit)
    {
        var feet = w.PlayerHeight(p);
        return feet != Walkability.NoGround && animalY != Walkability.NoGround && Math.Abs(feet - animalY) <= limit;
    }

    private static Point? Nearest(GameWorld w, CreatureRecord c, Species s, int radius) =>
        w.Sim.Creatures.Where(o => o.Species == s && o != c && Dist2(o.Pos, c.Pos) <= radius * radius)
            .OrderBy(o => Dist2(o.Pos, c.Pos)).ThenBy(o => o.Id).Select(o => (Point?)o.Pos).FirstOrDefault();

    private static int Dist2(Point a, Point b) => (a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z);

    // ---- Player interaction (through the command journal, so it is idempotent). ----

    /// <summary>
    /// "Interact" with an animal next to the player: an ownerless farm animal becomes the player's,
    /// the own animal hands over its eggs or wool and trusts its owner a little more. Wild animals
    /// and other players' animals refuse, except for the crawler's separate feeding rules.
    /// </summary>
    internal static EditError Interact(GameWorld w, int player, int creatureId)
    {
        var p = w.Player(player);
        if (p == null) return EditError.UnknownActor;
        var c = w.Sim.Creatures.FirstOrDefault(x => x.Id == creatureId);
        if (c == null) return EditError.NoCreature;
        if (c.Species == Species.Crawler) return CrawlerCave.Feed(w, p, c);
        if (c.Species == Species.RootStag) return RootStag.MakePact(w, p, c);
        if (c.Pos.Chebyshev(new Point(p.X, p.Z)) > InteractReach || !SameLevel(w, p, w.StandHeight(c.Pos), InteractHeight))
            return EditError.OutOfReach; // also a player in a tunnel right under the animal
        if (!IsLivestock(c.Species)) return EditError.Wild;
        if (c.Owner is { } owner && owner != player) return EditError.NotYours;
        if (c.Owner == null) { c.Owner = player; c.Bond = Math.Min(MaxBond, c.Bond + ClaimBond); }
        else c.Bond = Math.Min(MaxBond, c.Bond + CareBond);
        if (c.Produce > 0)
        {
            w.Inventories.Add(player, ProduceItem(c.Species), c.Produce);
            c.Produce = 0;
        }
        return EditError.None;
    }

    internal static EditError Hunt(GameWorld w, int player, int creatureId)
    {
        var p = w.Player(player);
        if (p == null) return EditError.UnknownActor;
        var c = w.Sim.Creatures.FirstOrDefault(x => x.Id == creatureId);
        if (c == null) return EditError.NoCreature;
        if ((!IsHuntable(c.Species) && c.Species is not (Species.Crawler or Species.RootStag)) || c.Owner != null) return EditError.ProtectedAnimal;
        if (p.Health == 0) return EditError.HuntCooldown;
        if (c.Species is (Species.Crawler or Species.RootStag or Species.Boar) && c.Mood == CrawlerMood.Windup) return EditError.HuntCooldown;

        var origin = new Point(p.X, p.Z);
        var animalY = c.Species == Species.Crawler ? CrawlerCave.FloorHeight(w.World.Generator) : w.StandHeight(c.Pos);
        if (Dist2(c.Pos, origin) > InteractReach * InteractReach || !SameLevel(w, p, animalY, 1))
            return EditError.OutOfReach;
        var dx = c.X - p.X;
        var dz = c.Z - p.Z;
        var dy = animalY - w.PlayerHeight(p) - 0.5;
        if (VoxelRaycast.Cast(w.World, p.X + 0.5, w.PlayerHeight(p) + 1, p.Z + 0.5,
                dx, dy, dz, Math.Sqrt(dx * dx + dy * dy + dz * dz)) != null)
            return EditError.OutOfReach;
        if (w.Tick < p.NextHuntTick) return EditError.HuntCooldown;
        p.NextHuntTick = w.Tick + 2;
        if (c.Species == Species.RootStag) return RootStag.Hit(w, p, c);
        if (c.Species == Species.Crawler) return CrawlerCave.Counterattack(w, p, c);
        var hitsToWin = c.Species switch { Species.Hare => 1, Species.Boar or Species.Wolf => 3, _ => 2 };
        if (++c.HuntHits < hitsToWin)
        {
            if (c.Species == Species.Boar && c.CombatTarget == null) WarnBoar(w, c, p);
            else c.Fleeing = FleeSteps;
            c.TrustSteps = 0;
            return EditError.None;
        }

        w.Sim.Creatures.Remove(c);
        var reward = c.Species switch { Species.Wolf => Block.WolfPelt, Species.Boar => Block.BoarHide, Species.Hare => Block.HareFur, _ => Block.DeerHide };
        w.Inventories.Add(player, reward, 1);
        return EditError.None;
    }

    internal static EditError Herd(GameWorld w, int player, int creatureId)
    {
        var p = w.Player(player);
        if (p == null) return EditError.UnknownActor;
        var c = w.Sim.Creatures.FirstOrDefault(x => x.Id == creatureId);
        if (c == null) return EditError.NoCreature;
        var at = new Point(p.X, p.Z);
        if (c.Pos.Chebyshev(at) > InteractReach || !SameLevel(w, p, w.StandHeight(c.Pos), InteractHeight))
            return EditError.OutOfReach;
        if (!IsLivestock(c.Species) && (c.Species != Species.Wolf || c.Owner == null)) return EditError.Wild;
        if (c.Owner != player) return EditError.NotYours;

        c.Following = !c.Following;
        c.PenResident = IsLivestock(c.Species) && !c.Following && AnimalPen.Contains(w, at) &&
            AnimalPen.Contains(w, c.Pos) && AnimalPen.IsIntact(w);
        if (!c.Following) c.Home = c.PenResident ? AnimalPen.Home(w) : c.Pos;
        return EditError.None;
    }
}
