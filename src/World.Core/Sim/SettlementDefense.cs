using World.Core.Voxel;

namespace World.Core.Sim;

public enum RaidStatus : byte { None, Approaching, Defended, Raided }

public sealed class WolfRaidRecord
{
    public List<int> Wolves { get; set; } = new();
    public List<int> Guards { get; set; } = new();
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

            var guardCount = (int)SettlementGrowth.Rank(w);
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

        var goal = w.Village.StockpileSpot;
        foreach (var wolf in pack)
        {
            if (wolf.Pos.Chebyshev(goal) <= 2)
            {
                var height = w.StandHeight(wolf.Pos);
                var guarded = raid.Guards.Any(id => w.Npc(id) is { } n && n.Pos.Chebyshev(wolf.Pos) <= 4 &&
                    Math.Abs((long)w.StandHeight(n.Pos) - height) <= 2);
                var defended = guarded || w.Sim.Players.Any(p =>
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
            wolf.Fleeing = Creatures.FleeSteps;
            if (wolf.Pos.Chebyshev(wolf.Home) > Creatures.Range(Species.Wolf))
                wolf.RaidReturning = true;
        }

        w.Sim.WolfRaid = null;
        w.Sim.LastRaidStatus = outcome;
        w.Sim.NextWolfRaidTick = w.Tick + RaidInterval;
    }
}
