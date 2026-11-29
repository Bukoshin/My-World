using World.Core.Voxel;

namespace World.Core.Nav;

/// <summary>
/// A* on the nav grid, 4-neighbour, array based (the window is small enough), with a node budget
/// so one search can never stall a tick. Deterministic: same grid, start and goal give the same path.
/// </summary>
public sealed class Pathfinder
{
    private readonly NavGrid _grid;
    private readonly int[] _cost;
    private readonly int[] _parent;
    private readonly int[] _stamp;
    private readonly PriorityQueue<int, long> _open = new();
    private int _search;

    public Pathfinder(NavGrid grid)
    {
        _grid = grid;
        var n = grid.Size * grid.Size;
        _cost = new int[n];
        _parent = new int[n];
        _stamp = new int[n];
    }

    /// <summary>Nodes expanded by the last search (for budgets and measurements).</summary>
    public int LastExpanded { get; private set; }

    /// <summary>Path from start (inclusive) to goal (inclusive), or null if unreachable within the budget.</summary>
    public List<Point>? Find(Point start, Point goal, int maxNodes = 120_000)
    {
        LastExpanded = 0;
        if (!_grid.IsWalkable(start) || !_grid.IsWalkable(goal)) return null;
        _search++;
        _open.Clear();
        int s = _grid.Index(start), g = _grid.Index(goal);
        Visit(s, 0, -1);
        _open.Enqueue(s, Priority(0, start.Manhattan(goal)));

        var heights = _grid.Heights;
        var size = _grid.Size;
        int gx = goal.X - _grid.MinX, gz = goal.Z - _grid.MinZ;
        Span<int> offsets = [1, -1, size, -size];
        while (_open.TryDequeue(out var current, out var prio))
        {
            var cost = _cost[current];
            int cx = current % size, cz = current / size;
            var h = Math.Abs(cx - gx) + Math.Abs(cz - gz);
            if ((int)(prio >> 32) > cost + h) continue; // stale entry
            if (current == g) return Rebuild(g);
            if (++LastExpanded > maxNodes) return null;
            var height = heights[current];
            for (var k = 0; k < 4; k++)
            {
                // Stay inside the window (no wrap-around between rows).
                if (k == 0 && cx == size - 1 || k == 1 && cx == 0 || k == 2 && cz == size - 1 || k == 3 && cz == 0) continue;
                var ni = current + offsets[k];
                var nh = heights[ni];
                if (nh == Walkability.NoGround || Math.Abs(nh - height) > 1) continue;
                var nc = cost + 1;
                if (_stamp[ni] == _search && _cost[ni] <= nc) continue;
                Visit(ni, nc, current);
                int nx = ni % size, nz = ni / size;
                _open.Enqueue(ni, Priority(nc, nc + Math.Abs(nx - gx) + Math.Abs(nz - gz)));
            }
        }
        return null;
    }

    // f in the high bits; among equal f the deeper node first (fewer expansions on Manhattan plateaus).
    // PriorityQueue is deterministic for the same sequence of operations, so paths are reproducible.
    private static long Priority(int g, int f) => ((long)f << 32) | (uint)(int.MaxValue - g);

    private void Visit(int i, int cost, int parent)
    {
        _stamp[i] = _search;
        _cost[i] = cost;
        _parent[i] = parent;
    }

    private List<Point> Rebuild(int node)
    {
        var path = new List<Point>();
        for (var i = node; i >= 0; i = _parent[i]) path.Add(_grid.FromIndex(i));
        path.Reverse();
        return path;
    }
}
