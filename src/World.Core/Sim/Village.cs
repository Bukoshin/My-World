using World.Core.Voxel;

namespace World.Core.Sim;

/// <summary>
/// Behaviour of the village NPCs and the repair planning. Deliberately simple rules instead of a
/// general planner (that is phase 3/4): every decision is derived from the current state, so a
/// restart can never lose a plan, and the chain "damage known → repair task → planks needed →
/// logs needed → woodcutter, sawyer, builder" is visible in the code.
/// </summary>
public sealed class Village
{
    public const int PlanksPerLog = 4;
    /// <summary>
    /// A* nodes per step for all NPCs together (about 30 ms). Counted in nodes, not milliseconds, so the
    /// simulation stays deterministic. A detour around the river costs about 40,000 nodes; the hierarchical
    /// planner of phase 5 removes that cost.
    /// </summary>
    public const int NodeBudgetPerStep = 80_000;
    /// <summary>Game time per <see cref="GameWorld.Step"/>: NPCs walk one block per step, i.e. 2 m/s.</summary>
    public const double SecondsPerStep = 0.5;
    public const int WorkTicks = 40;
    public const int RestTicks = 40;
    public const int SawTicks = 20;
    public const int FellTicks = 4;
    public const int PlaceTicks = 3;
    public const int LogsPerTree = 4;

    private readonly GameWorld _w;
    private int _nodes;

    internal Village(GameWorld w) => _w = w;

    /// <summary>Path searches done in total (for measurements).</summary>
    public long SearchCount { get; private set; }

    /// <summary>Slowest path search so far (measurement only, not part of the state).</summary>
    public double MaxSearchMs { get; private set; }
    public int MaxSearchNodes { get; private set; }

    public Point StockpileSpot { get; internal set; }

    // ---- Planning: derived quantities, recomputed every tick. ----

    public int Stock(ushort block) => _w.Inventories.Count(GameWorld.Stockpile, block);

    /// <summary>Planks still to be provided for open repairs (minus what builders already carry).</summary>
    public int PlankDemand()
    {
        var missing = _w.Sim.RepairTasks.Sum(t => _w.MissingBlocks(t.Structure).Count(m => m.Block == Block.Planks));
        var carried = _w.Sim.Npcs.Where(n => n.Job == Job.Builder).Sum(n => _w.Inventories.Count(n.Id, Block.Planks));
        return Math.Max(0, missing - carried);
    }

    /// <summary>Logs still to be felled: what the sawmill needs, minus stock, carried logs and logs still standing in claimed trees.</summary>
    public int LogsNeeded()
    {
        var planksShort = Math.Max(0, PlankDemand() - Stock(Block.Planks));
        var logs = (planksShort + PlanksPerLog - 1) / PlanksPerLog;
        logs -= Stock(Block.Log);
        foreach (var n in _w.Sim.Npcs.Where(n => n.Job == Job.Woodcutter))
        {
            logs -= _w.Inventories.Count(n.Id, Block.Log);
            if (n.Target is { } t) logs -= TreeRemaining(t).Count(b => b.Block is Block.Log or Block.FallenLog);
        }
        return Math.Max(0, logs);
    }

    /// <summary>A structure gets a repair task as soon as one villager knows it is damaged.</summary>
    internal void Plan()
    {
        foreach (var s in _w.Sim.Structures)
        {
            var task = _w.Sim.RepairTasks.FirstOrDefault(t => t.Structure == s.Id);
            if (!s.Damaged)
            {
                if (task != null) _w.Sim.RepairTasks.Remove(task);
                continue;
            }
            if (task == null && _w.Sim.Npcs.Any(n => _w.KnowsOpenDamage(n, s.Id)))
                _w.Sim.RepairTasks.Add(new RepairTask { Id = _w.Sim.NextTaskId++, Structure = s.Id, CreatedTick = _w.Tick });
        }
    }

    // ---- Behaviour. ----

    internal void Tick()
    {
        _nodes = 0;
        var npcs = _w.Sim.Npcs;
        if (npcs.Count == 0) return;
        var start = (int)(_w.Tick % npcs.Count); // rotating order: path searches are shared fairly
        for (var k = 0; k < npcs.Count; k++)
        {
            var n = npcs[(start + k) % npcs.Count];
            if (_w.Sim.WolfRaid?.Guards.Contains(n.Id) == true)
            {
                WalkTo(n, StockpileSpot);
                continue;
            }
            switch (n.Job)
            {
                case Job.Farmer: Commute(n); break;
                case Job.Woodcutter: if (!Woodcut(n)) Idle(n); break;
                case Job.Sawyer: if (!Saw(n)) Idle(n); break;
                case Job.Builder: if (!Build(n)) Idle(n); break;
                default: Idle(n); break;
            }
        }
    }

    /// <summary>Home → work spot → work → home → rest, forever.</summary>
    private void Commute(NpcRecord n)
    {
        switch (n.Phase)
        {
            case Phase.Rest:
                if (--n.Timer <= 0) n.Phase = Phase.ToWork;
                break;
            case Phase.ToWork:
                if (WalkTo(n, n.Work)) { n.Phase = Phase.Work; n.Timer = WorkTicks; }
                break;
            case Phase.Work:
                if (--n.Timer <= 0)
                {
                    _w.Sim.StoredFood = Math.Min(SettlementGrowth.FoodCapacity(_w), _w.Sim.StoredFood + 1);
                    n.Phase = Phase.ToHome;
                }
                break;
            case Phase.ToHome:
                if (WalkTo(n, n.Home)) { n.Phase = Phase.Rest; n.Timer = RestTicks; }
                break;
        }
    }

    /// <summary>Strolls around home (and walks back there first if far away).</summary>
    private void Idle(NpcRecord n)
    {
        if (n.Phase == Phase.ToWork && n.Goal is { } g)
        {
            if (WalkTo(n, g) || n.RetryTick > _w.Tick) { n.Phase = Phase.Rest; n.Timer = RestTicks / 2; }
            return;
        }
        if (n.Phase != Phase.Rest) { n.Phase = Phase.Rest; n.Timer = 0; }
        if (--n.Timer > 0) return;
        var goal = n.Home;
        if (n.Pos.Chebyshev(n.Home) <= 8)
        {
            var state = _w.Sim.RngState;
            goal = new Point(n.Home.X + Rng.Next(ref state, 11) - 5, n.Home.Z + Rng.Next(ref state, 11) - 5);
            _w.Sim.RngState = state;
        }
        if (_w.Nav.IsWalkable(goal)) { n.Goal = goal; n.Path = null; n.Phase = Phase.ToWork; }
        else n.Timer = 5;
    }

    private bool Woodcut(NpcRecord n)
    {
        var carrying = _w.Inventories.Count(n.Id, Block.Log) + _w.Inventories.Count(n.Id, Block.Leaves);
        if (n.Target is { } tree)
        {
            var remaining = TreeRemaining(tree);
            if (remaining.Count == 0) { n.Target = null; n.Spot = null; return true; }
            if (!WalkTo(n, n.Spot!.Value)) return true;
            if (--n.Timer > 0) return true;
            n.Timer = FellTicks;
            var top = remaining
                .OrderBy(b => b.Block == Block.Log ? 0 : b.Block == Block.FallenLog ? 1 : 2)
                .ThenBy(b => b.Block == Block.Log ? b.Pos.Y : 0)
                .ThenBy(b => b.Pos.Column.Manhattan(n.Pos))
                .First();
            if (_w.TryMine(n.Id, top.Pos) != EditError.None) { n.Target = null; n.Spot = null; } // give up this tree
            return true;
        }
        if (carrying > 0)
        {
            if (!WalkTo(n, StockpileSpot)) return true;
            _w.Inventories.Transfer(n.Id, GameWorld.Stockpile, Block.Log, carrying);
            _w.Inventories.Transfer(n.Id, GameWorld.Stockpile, Block.Leaves, carrying);
            return true;
        }
        if (LogsNeeded() <= 0) return false;
        var claimed = _w.Sim.Npcs.Where(o => o.Target != null).Select(o => o.Target!.Value).ToHashSet();
        var next = _w.World.Generator.Trees()
            .Where(t => !claimed.Contains(t) && TreeRemaining(t).Any(b => b.Block is Block.Log or Block.FallenLog))
            .OrderBy(t => t.Manhattan(n.Pos)).ThenBy(t => t.X).ThenBy(t => t.Z)
            .Cast<Point?>().FirstOrDefault();
        if (next is not { } chosen) return false;
        var spot = SpotNear(chosen, 2, 2, n.Pos);
        if (spot == null) return false;
        n.Target = chosen;
        n.Spot = spot;
        n.Timer = FellTicks;
        return true;
    }

    private bool Saw(NpcRecord n)
    {
        var saw = new Point(StockpileSpot.X + 2, StockpileSpot.Z);
        if (n.Phase == Phase.Work)
        {
            if (--n.Timer > 0) return true;
            _w.Inventories.Craft(GameWorld.Stockpile, Block.Log, 1, Block.Planks, PlanksPerLog);
            n.Phase = Phase.Rest;
            n.Timer = 0;
            return true;
        }
        var sawing = _w.Sim.Npcs.Count(o => o.Job == Job.Sawyer && o.Phase == Phase.Work) * PlanksPerLog;
        if (Stock(Block.Planks) + sawing >= PlankDemand() || Stock(Block.Log) == 0) return false;
        if (!WalkTo(n, saw)) { n.Phase = Phase.ToWork; return true; }
        n.Phase = Phase.Work;
        n.Timer = SawTicks;
        return true;
    }

    private bool Build(NpcRecord n)
    {
        var carry = _w.Inventories.Count(n.Id, Block.Planks);
        var task = _w.Sim.RepairTasks.OrderBy(t => t.Id).FirstOrDefault();
        if (task == null)
        {
            if (carry == 0) return false;
            if (WalkTo(n, StockpileSpot)) _w.Inventories.Transfer(n.Id, GameWorld.Stockpile, Block.Planks, carry);
            return true;
        }

        var demand = PlankDemand();
        if (n.Pos == StockpileSpot && demand > 0 && Stock(Block.Planks) > 0)
        {
            _w.Inventories.Transfer(GameWorld.Stockpile, n.Id, Block.Planks, demand);
            return true;
        }
        if (carry == 0) { WalkTo(n, StockpileSpot); return true; } // fetch planks, or wait for the sawmill there

        var feetY = _w.StandHeight(n.Pos);
        var candidates = _w.MissingBlocks(task.Structure)
            .Where(m => m.Block == Block.Planks)
            .Where(m => _w.World.GetBlock(m.Pos) == Block.Air
                ? EditRules.HasSupport(_w.World, m.Pos)
                : EditRules.IsMineable(_w.World.GetBlock(m.Pos)))
            .OrderBy(m => m.Pos.Column.Manhattan(n.Pos)).ThenBy(m => m.Pos.X).ThenBy(m => m.Pos.Z).ToList();
        if (candidates.Count == 0) return true;
        var target = candidates[0];
        if (!EditRules.InReach(n.X, feetY, n.Z, target.Pos) || target.Pos.Column.Chebyshev(n.Pos) > 4)
        {
            if (n.Spot is not { } s || s.Chebyshev(target.Pos.Column) > 4) n.Spot = SpotNear(target.Pos.Column, 1, 4, n.Pos);
            if (n.Spot is { } spot) WalkTo(n, spot);
            return true;
        }
        if (--n.Timer > 0) return true;
        n.Timer = PlaceTicks;
        if (_w.World.GetBlock(target.Pos) == Block.Air)
            _w.TryPlace(n.Id, target.Pos, Block.Planks);
        else
            _w.TryMine(n.Id, target.Pos);
        return true;
    }

    // ---- Helpers. ----

    public List<(BlockPos Pos, ushort Block)> TreeRemaining(Point trunk)
    {
        var fallen = _w.Sim.FelledTrees.FirstOrDefault(tree => tree.Trunk == trunk);
        return fallen == null
            ? _w.World.Generator.TreeBlocks(trunk).Where(b => _w.World.GetBlock(b.Pos) == b.Block).ToList()
            : fallen.Segments.Where(p => _w.World.GetBlock(p) == Block.FallenLog)
                .Select(p => (p, Block.FallenLog)).ToList();
    }

    /// <summary>Nearest (to <paramref name="from"/>) walkable column at Chebyshev distance minR..maxR from the target.</summary>
    private Point? SpotNear(Point target, int minR, int maxR, Point from)
    {
        Point? best = null;
        var bestD = int.MaxValue;
        for (var dz = -maxR; dz <= maxR; dz++)
        for (var dx = -maxR; dx <= maxR; dx++)
        {
            var p = new Point(target.X + dx, target.Z + dz);
            var r = p.Chebyshev(target);
            if (r < minR || !_w.Nav.IsWalkable(p)) continue;
            var d = p.Manhattan(from);
            if (d < bestD) { best = p; bestD = d; }
        }
        return best;
    }

    /// <summary>One step per tick along an A* path. Returns true when standing on the goal.</summary>
    private bool WalkTo(NpcRecord n, Point goal)
    {
        if (n.Pos == goal) { n.Path = null; n.Goal = goal; return true; }
        if (n.Goal != goal) { n.Goal = goal; n.Path = null; n.RetryTick = 0; }
        if (n.Path == null)
        {
            if (n.RetryTick > _w.Tick || _nodes >= NodeBudgetPerStep) return false;
            SearchCount++;
            var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            n.Path = _w.Paths.Find(n.Pos, goal);
            _nodes += _w.Paths.LastExpanded;
            var ms = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
            if (ms > MaxSearchMs) { MaxSearchMs = ms; MaxSearchNodes = _w.Paths.LastExpanded; }
            n.PathIndex = 1;
            if (n.Path == null) n.RetryTick = _w.Tick + 20; // unreachable now: try again later
            return false; // planning costs the tick
        }
        var next = n.Path[n.PathIndex];
        if (!_w.Nav.CanStep(n.Pos, next)) { n.Path = null; return false; }
        (n.X, n.Z) = (next.X, next.Z);
        if (++n.PathIndex >= n.Path.Count) n.Path = null;
        return n.Pos == goal;
    }
}
