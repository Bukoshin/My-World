using World.Core.Voxel;

namespace World.Core.Sim;

public enum RaidStatus : byte { None, Approaching, Defended, Raided }

public sealed class WolfRaidRecord
{
    public List<int> Wolves { get; set; } = new();
    public List<int> Guards { get; set; } = new();
    public Dictionary<int, long> GuardReadyAt { get; set; } = new();
    public long EndsAt { get; set; }
}

/// <summary>Hungry wild wolves travel to the actual village stockpile.</summary>
internal static class SettlementDefense
{
    internal const int RaidInterval = 3600;
    private const int RaidDuration = 480;

    internal static void Step(GameWorld w, IReadOnlySet<int>? activePlayers)
    {
        if (w.Sim.WolfRaid == null)
        {
            if (w.Tick < w.Sim.NextWolfRaidTick || w.Tick % 20 != 0 || w.Sim.StoredFood == 0) return;
            var wolves = w.Sim.Creatures.Where(c => c.Species == Species.Wolf && c.Owner == null &&
                !c.RaidReturning && c.Timer >= Creatures.WolfHungerSteps && c.TrustSteps == 0 && c.Fleeing == 0)
                .OrderBy(c => c.Pos.Chebyshev(w.Village.StockpileSpot)).ThenBy(c => c.Id).Take(3).ToArray();
            if (wolves.Length < 2) return;

            var guardCount = (int)SettlementGrowth.Rank(w) + (SettlementGrowth.HasWatchpost(w) ? 1 : 0);
            w.Sim.WolfRaid = new WolfRaidRecord
            {
                Wolves = wolves.Select(c => c.Id).ToList(),
                Guards = w.Sim.Npcs.Where(n => n.Job == Job.Villager && !n.IsChild(w.Tick))
                    .OrderBy(n => n.Pos.Chebyshev(w.Village.StockpileSpot)).ThenBy(n => n.Id)
                    .Take(guardCount).Select(n => n.Id).ToList(),
                EndsAt = w.Tick + RaidDuration,
            };
            w.Sim.LastRaidStatus = RaidStatus.Approaching;
            return;
        }

        var raid = w.Sim.WolfRaid;
        var pack = w.Sim.Creatures.Where(c => raid.Wolves.Contains(c.Id) && c.Owner == null).ToArray();
        if (pack.Length == 0 || w.Tick >= raid.EndsAt)
        {
            Finish(w, pack, RaidStatus.Defended);
            return;
        }
        if (w.Tick % 4 != 0) return;

        RepelWolves(w, raid, pack);
        pack = pack.Where(wolf => raid.Wolves.Contains(wolf.Id)).ToArray();
        if (pack.Length == 0) { Finish(w, pack, RaidStatus.Defended); return; }

        var goal = w.Village.StockpileSpot;
        foreach (var wolf in pack)
        {
            if (wolf.Pos.Chebyshev(goal) <= 2)
            {
                var height = w.StandHeight(wolf.Pos);
                var defended = w.Sim.Players.Any(p =>
                    (activePlayers == null || activePlayers.Contains(p.Id)) &&
                    new Point(p.X, p.Z).Chebyshev(wolf.Pos) <= 4 &&
                    Math.Abs((long)w.PlayerHeight(p) - height) <= 2);
                if (defended || w.Sim.StoredFood == 0) Finish(w, pack, RaidStatus.Defended);
                else
                {
                    w.Sim.StoredFood = Math.Max(0, w.Sim.StoredFood - 4 * pack.Length);
                    Finish(w, pack, RaidStatus.Raided);
                }
                return;
            }

            if (w.Paths.Find(wolf.Pos, goal, maxNodes: 12_000) is { Count: > 1 } path)
            {
                var next = path[Math.Min(2, path.Count - 1)];
                (wolf.X, wolf.Z) = (next.X, next.Z);
            }
        }
    }

    private static void RepelWolves(GameWorld w, WolfRaidRecord raid, CreatureRecord[] pack)
    {
        var reach = SettlementGrowth.HasWatchpost(w) ? 6 : 3;
        foreach (var id in raid.Guards)
        {
            if (raid.GuardReadyAt.GetValueOrDefault(id) > w.Tick || w.Npc(id) is not { } guard) continue;
            var target = pack.Where(c => raid.Wolves.Contains(c.Id) && c.Pos.Chebyshev(guard.Pos) <= reach)
                .OrderBy(c => c.Pos.Manhattan(guard.Pos)).ThenBy(c => c.Id)
                .FirstOrDefault(c => HasClearShot(w, guard.Pos, c.Pos));
            if (target == null) continue;

            raid.GuardReadyAt[id] = w.Tick + 8;
            raid.Wolves.Remove(target.Id);
            Retreat(target);
        }
    }

    private static bool HasClearShot(GameWorld w, Point guard, Point target)
    {
        var y = w.StandHeight(guard);
        var targetY = w.StandHeight(target);
        if (Math.Abs((long)y - targetY) > 2 || y < 1 || targetY < 1) return false;
        var dx = target.X - guard.X;
        var dy = targetY - y - 0.5;
        var dz = target.Z - guard.Z;
        return VoxelRaycast.Cast(w.World, guard.X + 0.5, y + 1, guard.Z + 0.5,
            dx, dy, dz, Math.Sqrt(dx * dx + dy * dy + dz * dz)) == null;
    }

    private static void Retreat(CreatureRecord wolf)
    {
        wolf.Fleeing = Creatures.FleeSteps;
        wolf.RaidReturning = wolf.Pos.Chebyshev(wolf.Home) > Creatures.Range(Species.Wolf);
    }

    internal static bool ReturnToTerritory(GameWorld w, CreatureRecord wolf)
    {
        if (!wolf.RaidReturning) return false;
        if (wolf.Owner != null || wolf.Pos.Chebyshev(wolf.Home) <= 5)
        {
            wolf.RaidReturning = false;
            return false;
        }
        if (w.Tick % 4 == 0 && w.Paths.Find(wolf.Pos, wolf.Home, maxNodes: 12_000) is { Count: > 1 } path)
        {
            var next = path[Math.Min(2, path.Count - 1)];
            (wolf.X, wolf.Z) = (next.X, next.Z);
        }
        return true;
    }

    private static void Finish(GameWorld w, CreatureRecord[] pack, RaidStatus outcome)
    {
        foreach (var wolf in pack)
        {
            if (outcome == RaidStatus.Raided) wolf.Timer = 0;
            Retreat(wolf);
        }

        w.Sim.WolfRaid = null;
        w.Sim.LastRaidStatus = outcome;
        w.Sim.NextWolfRaidTick = w.Tick + RaidInterval;
    }
}
