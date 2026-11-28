namespace NpcSim;

/// <summary>
/// Both simulation tiers over one list of NPC records.
/// Abstract: coarse economic tick (work, eat, trade) without positions or paths.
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

    /// <summary>Upper bound for active NPCs (CPU budget). The nearest candidates win.</summary>
    public int MaxActive { get; init; } = 100;
    /// <summary>A candidate replaces the farthest active NPC only if it is this much closer (no swap flapping).</summary>
    public int SwapMargin { get; init; } = 16;

    /// <summary>
    /// Promotes/demotes by distance to the nearest player, capped at <see cref="MaxActive"/>.
    /// Returns (promoted, demoted).
    /// </summary>
    public (int Promoted, int Demoted) UpdateTiers()
    {
        int promoted = 0, demoted = 0;
        var candidates = new List<(int D, NpcRecord Npc)>();
        var active = new List<(int D, NpcRecord Npc)>();
        foreach (var npc in Npcs)
        {
            var d = NearestPlayerDistance(npc.X, npc.Z);
            if (npc.Tier == Tier.Active)
            {
                if (d > DemoteRadius) { Demote(npc); demoted++; }
                else active.Add((d, npc));
            }
            else if (d <= PromoteRadius) candidates.Add((d, npc));
        }

        candidates.Sort((a, b) => a.D.CompareTo(b.D));
        active.Sort((a, b) => b.D.CompareTo(a.D)); // farthest first
        var evict = 0;
        foreach (var (d, npc) in candidates)
        {
            if (active.Count - evict + promoted >= MaxActive)
            {
                if (evict >= active.Count || active[evict].D <= d + SwapMargin) break;
                Demote(active[evict++].Npc);
                demoted++;
            }
            npc.Tier = Tier.Active; // path is built lazily by the active tick
            promoted++;
        }
        return (promoted, demoted);
    }

    private static void Demote(NpcRecord npc)
    {
        npc.Tier = Tier.Abstract;
        npc.Path = null; // transient state only; record data stays untouched
        npc.PathIndex = 0;
        npc.Goal = null;
    }

    /// <summary>Coarse tick for abstract NPCs: produce, consume, trade within the home settlement.</summary>
    public void AbstractTick()
    {
        foreach (var npc in Npcs)
        {
            if (npc.Tier != Tier.Abstract) continue;
            npc.Goods += npc.Job == Job.Trader ? 0 : 1;
            if (npc.Food > 0) npc.Food--; else npc.Goods = Math.Max(0, npc.Goods - 1);
            if (npc.Goods >= 3) { npc.Goods -= 3; npc.Food += 3; } // simplified barter, no money created
        }
    }

    /// <summary>Movement tick for active NPCs. Returns the number of path searches started.</summary>
    public int ActiveTick(int maxSearches = int.MaxValue)
    {
        var searches = 0;
        foreach (var npc in Npcs)
        {
            if (npc.Tier != Tier.Active) continue;
            if (npc.Path != null && npc.PathIndex >= npc.Path.Count)
            {
                npc.Path = null; // arrived
                npc.Goal = null;
            }
            if (npc.Path == null)
            {
                if (searches >= maxSearches) continue;
                npc.Goal ??= RandomWalkable(npc.X, npc.Z, 40);
                npc.Path = npc.Goal is { } g ? Pathfinder.Find(Grid, (npc.X, npc.Z), g) : null;
                npc.PathIndex = npc.Path is { Count: > 0 } && npc.Path[0] == (npc.X, npc.Z) ? 1 : 0;
                if (npc.Path == null) npc.Goal = null; // unreachable: pick another goal next time
                searches++;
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
        }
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

    /// <summary>Active NPCs within perception radius remember the event. Abstract NPCs hear about it later (not in S4).</summary>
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

    private int NearestPlayerDistance(int x, int z)
    {
        var best = int.MaxValue;
        foreach (var (px, pz) in Players) best = Math.Min(best, Math.Max(Math.Abs(px - x), Math.Abs(pz - z)));
        return best;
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
