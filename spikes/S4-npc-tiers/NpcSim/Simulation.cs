namespace NpcSim;

/// <summary>
/// Both simulation tiers over one list of NPC records.
/// Economy runs for all NPCs alike. Abstract NPCs stand still and perceive nothing.
/// Active: per-tick movement along A* paths on the nav grid, perception of nearby events.
/// The tier manager promotes NPCs near players and demotes them with hysteresis.
/// </summary>
public sealed class Simulation
{
    private readonly Random _rng;

    public Simulation(NavGrid grid, IReadOnlyList<NpcRecord> npcs, int seed)
    {
        Grid = grid;
        Npcs = npcs;
        _rng = new Random(seed);
    }

    public NavGrid Grid { get; }
    public IReadOnlyList<NpcRecord> Npcs { get; }
    public long Tick { get; private set; }
    public List<(int X, int Z)> Players { get; } = new();

    public int PromoteRadius { get; init; } = 64;
    public int DemoteRadius { get; init; } = 80; // hysteresis: no flapping at the border
    public int PerceptionRadius { get; init; } = 24;

    public int ActiveCount => Npcs.Count(n => n.Tier == Tier.Active);

    /// <summary>Upper bound for active NPCs (CPU budget).</summary>
    public int MaxActive { get; init; } = 100;
    /// <summary>A candidate replaces the farthest active NPC only if it is this much closer (no swap flapping).</summary>
    public int SwapMargin { get; init; } = 16;

    private int _searchCursor;

    /// <summary>
    /// Promotes/demotes by distance to the nearest player, capped at <see cref="MaxActive"/>.
    /// Fair share: each player is guaranteed up to MaxActive / players active NPCs around them
    /// (if that many are in range); capacity left over goes to the nearest candidates overall.
    /// Returns (promoted, demoted).
    /// </summary>
    public (int Promoted, int Demoted) UpdateTiers()
    {
        int promoted = 0, demoted = 0;
        var players = Math.Max(1, Players.Count);
        var quota = Math.Max(1, MaxActive / players);
        var perPlayer = new int[players];
        var candidates = new List<(int D, int P, NpcRecord Npc)>();
        var active = new List<(int D, int P, NpcRecord Npc)>();
        foreach (var npc in Npcs)
        {
            var (d, p) = NearestPlayer(npc.X, npc.Z);
            if (npc.Tier == Tier.Active)
            {
                if (d > DemoteRadius) { Demote(npc); demoted++; }
                else { active.Add((d, p, npc)); perPlayer[p]++; }
            }
            else if (d <= PromoteRadius) candidates.Add((d, p, npc));
        }
        candidates.Sort((a, b) => a.D.CompareTo(b.D));
        active.Sort((a, b) => b.D.CompareTo(a.D)); // farthest first
        var total = active.Count;

        void Promote((int D, int P, NpcRecord Npc) c) { c.Npc.Tier = Tier.Active; perPlayer[c.P]++; total++; promoted++; }
        bool TryEvict(Func<(int D, int P, NpcRecord Npc), bool> allowed)
        {
            var i = active.FindIndex(a => a.Npc.Tier == Tier.Active && allowed(a));
            if (i < 0) return false;
            Demote(active[i].Npc); perPlayer[active[i].P]--; total--; demoted++;
            return true;
        }

        // Pass 1: fair share per player. A player under quota may take a slot from a player over quota.
        var rest = new List<(int D, int P, NpcRecord Npc)>();
        foreach (var c in candidates)
        {
            if (perPlayer[c.P] >= quota) { rest.Add(c); continue; }
            if (total < MaxActive || TryEvict(a => perPlayer[a.P] > quota)) Promote(c);
            else rest.Add(c);
        }
        // Pass 2: leftover capacity by distance; swap only with a clear distance gain.
        foreach (var c in rest)
        {
            if (total < MaxActive) { Promote(c); continue; }
            if (!TryEvict(a => a.D > c.D + SwapMargin && (a.P == c.P || perPlayer[a.P] > quota))) break;
            Promote(c);
        }
        return (promoted, demoted);
    }

    private static void Demote(NpcRecord npc)
    {
        npc.Tier = Tier.Abstract;
        npc.Path = null; // transient state only; Destination and all other record data stay
        npc.PathIndex = 0;
        npc.Goal = null;
    }

    /// <summary>
    /// Economy for every NPC regardless of tier: produce, consume, trade within the settlement.
    /// Tiers differ in movement and perception, not in economic time.
    /// </summary>
    public void EconomyTick()
    {
        foreach (var npc in Npcs)
        {
            npc.Goods += npc.Job == Job.Trader ? 0 : 1;
            if (npc.Food > 0) npc.Food--; else npc.Goods = Math.Max(0, npc.Goods - 1);
            if (npc.Goods >= 3) { npc.Goods -= 3; npc.Food += 3; } // simplified barter, no money created
        }
    }

    /// <summary>
    /// Movement tick for active NPCs. Path searches are limited per tick and handed out round-robin,
    /// so NPCs with unreachable goals cannot starve the others. Returns the number of searches.
    /// </summary>
    public int ActiveTick(int maxSearches = int.MaxValue)
    {
        var searches = 0;
        var n = Npcs.Count;
        var start = n == 0 ? 0 : _searchCursor % n;
        var lastSearched = -1;
        for (var k = 0; k < n; k++)
        {
            var index = (start + k) % n;
            var npc = Npcs[index];
            if (npc.Tier != Tier.Active) continue;
            if (npc.Path != null && npc.PathIndex >= npc.Path.Count)
            {
                npc.Path = null;
                npc.Goal = null;
            }
            if (npc.Path == null)
            {
                if (searches >= maxSearches) continue;
                npc.Goal ??= npc.Destination ?? RandomWalkable(npc.X, npc.Z, 40);
                npc.Path = npc.Goal is { } g ? Pathfinder.Find(Grid, (npc.X, npc.Z), g) : null;
                npc.PathIndex = npc.Path is { Count: > 0 } && npc.Path[0] == (npc.X, npc.Z) ? 1 : 0;
                if (npc.Path == null) npc.Goal = null; // unreachable now: retry later (Destination stays)
                searches++;
                lastSearched = index;
                continue;
            }

            var next = npc.Path[npc.PathIndex];
            if (!Grid.CanStep(npc.X, npc.Z, next.X, next.Z))
            {
                npc.Path = null; // terrain changed under the path: replan to the same goal next tick
                continue;
            }
            (npc.X, npc.Z) = next;
            npc.PathIndex++;
            if (npc.Destination == next) npc.Destination = null; // errand done
        }
        if (lastSearched >= 0) _searchCursor = lastSearched + 1; // next tick starts after the last NPC served
        Tick++;
        return searches;
    }

    /// <summary>
    /// Call after voxel edits: refreshes the touched nav columns and drops every active path that
    /// still has to cross one of them. Those NPCs replan to their goal on their next tick,
    /// instead of walking up to the hole first. Returns the number of invalidated paths.
    /// </summary>
    public int TerrainChanged(IReadOnlyCollection<(int X, int Z)> columns)
    {
        foreach (var (x, z) in columns) Grid.UpdateColumn(x, z);
        var changed = columns as ISet<(int X, int Z)> ?? new HashSet<(int X, int Z)>(columns);
        var invalidated = 0;
        foreach (var npc in Npcs)
        {
            if (npc.Tier != Tier.Active || npc.Path == null) continue;
            for (var i = npc.PathIndex; i < npc.Path.Count; i++)
            {
                if (!changed.Contains(npc.Path[i])) continue;
                npc.Path = null;
                invalidated++;
                break;
            }
        }
        return invalidated;
    }

    /// <summary>
    /// Active NPCs within perception radius remember the event. Spike simplification: a radius, no
    /// line of sight; memories are unbounded and not persisted. Abstract NPCs hear about it later (not in S4).
    /// </summary>
    public int Witness(string kind, int x, int z, int subjectId, int importance)
    {
        var witnesses = 0;
        foreach (var npc in Npcs)
        {
            if (npc.Tier != Tier.Active) continue;
            if (Math.Abs(npc.X - x) + Math.Abs(npc.Z - z) > PerceptionRadius) continue;
            npc.Memories.Add(new Memory(Tick, kind, subjectId, importance));
            witnesses++;
        }
        return witnesses;
    }

    private (int Distance, int Player) NearestPlayer(int x, int z)
    {
        int best = int.MaxValue, player = 0;
        for (var i = 0; i < Players.Count; i++)
        {
            var d = Math.Max(Math.Abs(Players[i].X - x), Math.Abs(Players[i].Z - z));
            if (d < best) { best = d; player = i; }
        }
        return (best, player);
    }

    private (int X, int Z)? RandomWalkable(int x, int z, int radius)
    {
        for (var i = 0; i < 10; i++)
        {
            int gx = x + _rng.Next(-radius, radius + 1), gz = z + _rng.Next(-radius, radius + 1);
            if (Grid.StandHeight(gx, gz) != NavGrid.NoGround) return (gx, gz);
        }
        return null;
    }
}
