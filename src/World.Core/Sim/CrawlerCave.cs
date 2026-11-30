using World.Core.Nav;
using World.Core.Voxel;

namespace World.Core.Sim;

/// <summary>A starter cave on the southwest hillside, added once without changing terrain generation.</summary>
public static class CrawlerCave
{
    private const int RampLength = 8;
    private const int ChamberDepth = 7;

    internal static Point Entrance(ValleyGenerator generator)
    {
        var village = ValleySetup.VillageCenter(generator);
        return new Point(village.X - 32, village.Z + 52);
    }

    public static int FloorHeight(ValleyGenerator generator)
    {
        var entrance = Entrance(generator);
        return generator.SurfaceHeight(entrance.X, entrance.Z - 1) - RampLength + 1;
    }

    private static Point ChamberCenter(ValleyGenerator generator)
    {
        var entrance = Entrance(generator);
        return entrance with { Z = entrance.Z + RampLength + ChamberDepth / 2 };
    }

    internal static bool SeedCreature(GameWorld w)
    {
        if (!w.Sim.CrawlerCaveBuilt || w.Sim.CrawlerSeeded) return false;
        w.Sim.CrawlerSeeded = true;
        var center = ChamberCenter(w.World.Generator);
        if (Walkability.CanStandAt(w.World, center.X, FloorHeight(w.World.Generator), center.Z))
            w.Sim.Creatures.Add(new CreatureRecord
            {
                Id = w.Sim.NextCreatureId++, Species = Species.Crawler,
                Home = center, X = center.X, Z = center.Z,
            });
        return true;
    }

    internal const int FeedingInterval = 20;
    private const int FeedingTrust = 25;

    internal static EditError Feed(GameWorld w, PlayerState player, CreatureRecord crawler)
    {
        var y = FloorHeight(w.World.Generator);
        if (crawler.Pos.Chebyshev(new Point(player.X, player.Z)) > Creatures.InteractReach ||
            Math.Abs((long)w.PlayerHeight(player) - y) > 1 ||
            !Walkability.CanStandAt(w.World, crawler.X, y, crawler.Z))
            return EditError.OutOfReach;
        if (crawler.Owner == player.Id) return EditError.AlreadyBonded;
        if (crawler.TrustVisitor is { } visitor && visitor != player.Id) return EditError.NotYours;
        if (crawler.Timer > 0 || crawler.Mood != CrawlerMood.Resting || Daylight(w.World, crawler.Pos, y))
            return EditError.CreatureAgitated;
        if (w.Tick < crawler.NextFeedingTick) return EditError.FeedingCooldown;
        if (w.Inventories.Count(player.Id, Block.Egg) == 0) return EditError.NoItem;

        w.Inventories.Add(player.Id, Block.Egg, -1);
        crawler.TrustVisitor = player.Id;
        crawler.NextFeedingTick = w.Tick + FeedingInterval;
        crawler.Bond = Math.Min(Creatures.MaxBond, crawler.Bond + FeedingTrust);
        if (crawler.Bond == Creatures.MaxBond) crawler.Owner = player.Id;
        return EditError.None;
    }

    internal static void HearExcavation(GameWorld w, BlockPos edit)
    {
        if (!w.Sim.CrawlerSeeded || Math.Abs(edit.Y - FloorHeight(w.World.Generator)) > 2) return;
        var center = ChamberCenter(w.World.Generator);
        var target = new Point(Math.Clamp(edit.X, center.X - 3, center.X + 3),
                               Math.Clamp(edit.Z, center.Z - 3, center.Z + 3));
        foreach (var crawler in w.Sim.Creatures.Where(c => c.Species == Species.Crawler))
        {
            if (crawler.Pos.Chebyshev(edit.Column) > 7) continue;
            crawler.NoiseTarget = target;
            crawler.Timer = 12;
        }
    }

    internal static void Step(GameWorld w, CreatureRecord crawler, IReadOnlySet<int>? activePlayers)
    {
        var y = FloorHeight(w.World.Generator);
        if (StepCombat(w, crawler, y, activePlayers)) return;
        var at = crawler.Pos;
        var options = new Point[] { new(at.X - 1, at.Z), new(at.X + 1, at.Z),
                                    new(at.X, at.Z - 1), new(at.X, at.Z + 1) };
        var dark = options.Where(p => p.Chebyshev(crawler.Home) <= 3 &&
            Walkability.CanStandAt(w.World, p.X, y, p.Z) && !Daylight(w.World, p, y)).ToArray();
        if (Daylight(w.World, at, y))
        {
            crawler.Mood = CrawlerMood.AvoidingLight;
            if (dark.Length > 0) (crawler.X, crawler.Z) = (dark[0].X, dark[0].Z);
        }
        else if (crawler.Timer > 0 && crawler.NoiseTarget is { } noise)
        {
            crawler.Mood = CrawlerMood.Investigating;
            var next = dark.Append(at).OrderBy(p => p.Manhattan(noise)).First();
            (crawler.X, crawler.Z) = (next.X, next.Z);
        }
        else crawler.Mood = CrawlerMood.Resting;

        if (crawler.Timer > 0 && --crawler.Timer == 0) crawler.NoiseTarget = null;
    }

    internal static EditError Counterattack(GameWorld w, PlayerState player, CreatureRecord crawler)
    {
        if (++crawler.HuntHits >= 4)
        {
            w.Sim.Creatures.Remove(crawler);
            w.Sim.CrawlerDefeated = true;
            w.Inventories.Add(player.Id, Block.CrawlerShell, 1);
            return EditError.None;
        }
        if (crawler.CombatTarget == null)
            Warn(w, crawler, player);
        return EditError.None;
    }

    private static bool StepCombat(GameWorld w, CreatureRecord crawler, int y, IReadOnlySet<int>? activePlayers)
    {
        if (crawler.CombatTarget is not { } id) return false;
        var player = w.Player(id);
        if (player == null || (activePlayers != null && !activePlayers.Contains(id)) ||
            !InChamber(w, crawler, player, y) || player.Health == 0 ||
            Daylight(w.World, crawler.Pos, y))
        {
            crawler.CombatTarget = null;
            return false;
        }
        if (w.Tick < crawler.NextAttackTick) return true;
        if (crawler.Mood == CrawlerMood.Recovering)
        {
            Warn(w, crawler, player);
            return true;
        }

        var at = new Point(player.X, player.Z);
        var dx = player.X - crawler.X;
        var dz = player.Z - crawler.Z;
        if (at.Chebyshev(crawler.StrikeAt) <= 1 && at.Chebyshev(crawler.Pos) <= 3 &&
            VoxelRaycast.Cast(w.World, crawler.X + 0.5, y + 0.5, crawler.Z + 0.5,
                dx, 0, dz, Math.Sqrt(dx * dx + dz * dz)) == null)
        {
            player.Health = Math.Max(0, player.Health - 25);
            player.RecoveryTick = w.Tick + (player.Health == 0 ? 16 : 30);
        }
        crawler.Mood = CrawlerMood.Recovering;
        crawler.NextAttackTick = w.Tick + 6;
        return true;
    }

    private static bool InChamber(GameWorld w, CreatureRecord crawler, PlayerState player, int y) =>
        new Point(player.X, player.Z).Chebyshev(crawler.Home) <= 3 &&
        Math.Abs((long)w.PlayerHeight(player) - y) <= 1;

    private static void Warn(GameWorld w, CreatureRecord crawler, PlayerState player)
    {
        crawler.CombatTarget = player.Id;
        crawler.StrikeAt = new Point(player.X, player.Z);
        crawler.Mood = CrawlerMood.Windup;
        crawler.NextAttackTick = w.Tick + 4;
    }

    internal static void RecoverPlayers(GameWorld w, IReadOnlySet<int>? activePlayers)
    {
        foreach (var player in w.Sim.Players)
        {
            if (player.Health >= 100 || w.Tick < player.RecoveryTick ||
                (activePlayers != null && !activePlayers.Contains(player.Id))) continue;
            if (player.Health != 0 && w.Sim.Creatures.Any(c => c.Species is (Species.Crawler or Species.RootStag) &&
                c.CombatTarget == player.Id)) continue;
            player.Health = player.Health == 0 ? 25 : Math.Min(100, player.Health + 5);
            player.RecoveryTick = w.Tick + 4;
        }
    }

    private static bool Daylight(VoxelWorld world, Point p, int feetY)
    {
        for (var y = feetY + 2; y < VoxelWorld.SizeY; y++)
            if (Block.IsOpaque(world.GetBlock(p.X, y, p.Z))) return false;
        return true;
    }

    internal static bool Seed(GameWorld w)
    {
        if (w.Sim.CrawlerCaveChecked) return false;
        w.Sim.CrawlerCaveChecked = true;
        var generator = w.World.Generator;
        var entrance = Entrance(generator);
        var rampTop = generator.SurfaceHeight(entrance.X, entrance.Z - 1);
        var chamberFloor = rampTop - RampLength;
        var changes = new List<BlockPos>();
        for (var dz = 0; dz < RampLength + ChamberDepth; dz++)
        {
            var ramp = dz < RampLength;
            var halfWidth = ramp ? 1 : 3;
            var targetFloor = rampTop - Math.Min(dz + 1, RampLength);
            for (var dx = -halfWidth; dx <= halfWidth; dx++)
            {
                var x = entrance.X + dx;
                var z = entrance.Z + dz;
                var top = generator.SurfaceHeight(x, z);
                if (top < targetFloor || (!ramp && top < chamberFloor + 4)) return true;
                var ceiling = ramp ? Math.Max(top, targetFloor + 3) : targetFloor + 3;
                for (var y = targetFloor + 1; y <= ceiling; y++)
                    changes.Add(new BlockPos(x, y, z));
            }
        }

        var template = new VoxelWorld(generator);
        var columns = changes.Select(p => p.Column).ToHashSet();
        if (w.Sim.Players.Any(p => columns.Contains(new Point(p.X, p.Z))) ||
            w.Sim.Npcs.Any(n => columns.Contains(n.Pos)) ||
            w.Sim.Creatures.Any(c => columns.Contains(c.Pos)) ||
            changes.Any(p => w.World.GetBlock(p) != template.GetBlock(p) ||
                w.World.GetBlock(p with { Y = p.Y - 1 }) != template.GetBlock(p with { Y = p.Y - 1 })))
            return true;

        foreach (var p in changes) w.World.SetBlock(p.X, p.Y, p.Z, Block.Air);
        foreach (var column in columns) w.Nav.UpdateColumn(column);
        foreach (var npc in w.Sim.Npcs)
            if (npc.Path?.Any(columns.Contains) == true) npc.Path = null;
        w.Sim.CrawlerCaveBuilt = true;
        return true;
    }
}
