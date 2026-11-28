namespace NpcSim;

/// <summary>A* on the nav grid, 4-neighbour, with a node budget so one search can never stall a tick
/// (20,000 nodes is about a 140 x 140 m search area; longer routes need hierarchical planning later).</summary>
public static class Pathfinder
{
    private static readonly (int dx, int dz)[] Steps = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    public static List<(int X, int Z)>? Find(NavGrid grid, (int X, int Z) start, (int X, int Z) goal, int maxNodes = 20_000)
    {
        if (grid.StandHeight(start.X, start.Z) == NavGrid.NoGround || grid.StandHeight(goal.X, goal.Z) == NavGrid.NoGround)
            return null;

        var open = new PriorityQueue<(int X, int Z), int>();
        var cost = new Dictionary<(int, int), int> { [start] = 0 };
        var from = new Dictionary<(int, int), (int, int)>();
        open.Enqueue(start, Heuristic(start, goal));
        var expanded = 0;

        while (open.TryDequeue(out var current, out _))
        {
            if (current == goal) return Rebuild(from, current);
            if (++expanded > maxNodes) return null;
            var g = cost[current];
            foreach (var (dx, dz) in Steps)
            {
                var next = (current.X + dx, current.Z + dz);
                if (!grid.CanStep(current.X, current.Z, next.Item1, next.Item2)) continue;
                var ng = g + 1;
                if (cost.TryGetValue(next, out var old) && old <= ng) continue;
                cost[next] = ng;
                from[next] = current;
                open.Enqueue(next, ng + Heuristic(next, goal));
            }
        }

        return null;
    }

    private static int Heuristic((int X, int Z) a, (int X, int Z) b) => Math.Abs(a.X - b.X) + Math.Abs(a.Z - b.Z);

    private static List<(int X, int Z)> Rebuild(Dictionary<(int, int), (int, int)> from, (int X, int Z) node)
    {
        var path = new List<(int X, int Z)> { node };
        while (from.TryGetValue(node, out var prev)) { node = prev; path.Add(node); }
        path.Reverse();
        return path;
    }
}
