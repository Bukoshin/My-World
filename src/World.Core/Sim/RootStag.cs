using World.Core.Nav;
using World.Core.Voxel;

namespace World.Core.Sim;

/// <summary>The forest encounter has two persistent outcomes: victory or a pact.</summary>
internal static class RootStag
{
    private const int HitsToWin = 7;

    internal static bool Seed(GameWorld w)
    {
        if (w.Sim.RootStagSeeded) return false;
        w.Sim.RootStagSeeded = true;
        var g = w.World.Generator;
        var home = ValleySetup.Walkable(w, new Point(g.Forest.MaxX + 8, 530));
        if (w.StandHeight(home) == Walkability.NoGround) return true;

        var boss = new CreatureRecord
        {
            Id = w.Sim.NextCreatureId++, Species = Species.RootStag,
            Home = home, X = home.X, Z = home.Z,
        };
        w.Sim.Creatures.Add(boss);
        var modified = w.World.Modified.ToHashSet();
        foreach (var p in ForagePlots(w, boss))
        {
            // Older worlds keep any changes on the restoration plots.
            if (w.World.GetBlock(p) != Block.Grass || w.World.GetBlock(p with { Y = p.Y + 1 }) != Block.Air) continue;
            if (modified.Contains(ChunkPos.FromWorld(p.X, p.Y, p.Z))) continue;
            w.World.SetBlock(p.X, p.Y, p.Z, Block.Dirt);
        }
        return true;
    }

    internal static IEnumerable<BlockPos> ForagePlots(GameWorld w, CreatureRecord boss)
    {
        var g = w.World.Generator;
        foreach (var dx in new[] { -2, 2 })
        {
            var (x, z) = (boss.Home.X + dx, boss.Home.Z + 2);
            yield return new BlockPos(x, g.SurfaceHeight(x, z), z);
        }
    }

    internal static EditError MakePact(GameWorld w, PlayerState player, CreatureRecord boss)
    {
        if (!Nearby(w, boss, player, 2)) return EditError.OutOfReach;
        if (boss.Owner != null) return EditError.AlreadyBonded;
        if (boss.CombatTarget != null) return EditError.CreatureAgitated;
        if (ForagePlots(w, boss).Any(p => w.World.GetBlock(p) != Block.Grass ||
            w.World.GetBlock(p with { Y = p.Y + 1 }) != Block.Air))
            return EditError.NoSupport;

        boss.Owner = player.Id;
        boss.Bond = Creatures.MaxBond;
        w.Inventories.Add(player.Id, Block.RootShard, 1);
        return EditError.None;
    }

    internal static EditError Hit(GameWorld w, PlayerState player, CreatureRecord boss)
    {
        if (++boss.HuntHits >= HitsToWin)
        {
            w.Sim.Creatures.Remove(boss);
            w.Sim.RootStagDefeated = true;
            w.Inventories.Add(player.Id, Block.RootShard, 1);
        }
        else if (boss.CombatTarget == null) Warn(w, boss, player);
        return EditError.None;
    }

    internal static void Step(GameWorld w, CreatureRecord boss, IReadOnlySet<int>? activePlayers)
    {
        if (boss.CombatTarget is not { } id) return;
        var player = w.Player(id);
        if (player == null || player.Health == 0 ||
            (activePlayers != null && !activePlayers.Contains(id)) || !Nearby(w, boss, player, 7))
        {
            boss.CombatTarget = null;
            boss.Mood = CrawlerMood.Resting;
            return;
        }

        if (w.Tick < boss.NextAttackTick) return;
        if (boss.Mood == CrawlerMood.Recovering)
        {
            Warn(w, boss, player);
            return;
        }

        var radius = boss.HuntHits >= 4 ? 2 : 1;
        if (new Point(player.X, player.Z).Chebyshev(boss.StrikeAt) <= radius && Nearby(w, boss, player, 5))
        {
            player.Health = Math.Max(0, player.Health - (radius == 2 ? 40 : 30));
            player.RecoveryTick = w.Tick + (player.Health == 0 ? 16 : 30);
        }
        boss.Mood = CrawlerMood.Recovering;
        boss.NextAttackTick = w.Tick + 6;
    }

    private static void Warn(GameWorld w, CreatureRecord boss, PlayerState player)
    {
        boss.CombatTarget = player.Id;
        boss.StrikeAt = new Point(player.X, player.Z);
        boss.Mood = CrawlerMood.Windup;
        boss.NextAttackTick = w.Tick + 5;
    }

    private static bool Nearby(GameWorld w, CreatureRecord boss, PlayerState player, int reach) =>
        boss.Pos.Chebyshev(new Point(player.X, player.Z)) <= reach &&
        Math.Abs((long)w.PlayerHeight(player) - w.StandHeight(boss.Pos)) <= 2;
}
