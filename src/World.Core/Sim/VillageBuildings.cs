using World.Core.Voxel;

namespace World.Core.Sim;

/// <summary>One-time village layout. Each house is placed only on untouched chunks in an older world.</summary>
internal static class VillageBuildings
{
    internal static bool Seed(GameWorld game)
    {
        if (game.Sim.VillageBuildingsSeeded) return false;
        game.Sim.VillageBuildingsSeeded = true;

        var center = ValleySetup.VillageCenter(game.World.Generator);
        var modified = game.World.Modified.ToHashSet();
        var occupied = game.Sim.Players.Select(p => new Point(p.X, p.Z))
            .Concat(game.Sim.Npcs.Select(n => n.Pos))
            .Concat(game.Sim.Creatures.Select(c => c.Pos)).ToHashSet();
        var placed = new HashSet<Point>();

        // Keep the eastbound lane through z = center.Z and the nearby stockpile clear.
        PlaceHouse(11, 21, 7, 5);
        PlaceHouse(23, -15, 8, 6);
        PlaceHouse(-12, 15, 6, 5);
        foreach (var column in placed)
            game.Nav.UpdateColumn(column);
        foreach (var npc in game.Sim.Npcs)
            if (npc.Path?.Any(placed.Contains) == true) npc.Path = null;
        return true;

        void PlaceHouse(int dx, int dz, int width, int depth)
        {
            var x0 = center.X + dx;
            var z0 = center.Z + dz;
            var columns = (from x in Enumerable.Range(x0, width)
                           from z in Enumerable.Range(z0, depth)
                           select new Point(x, z)).ToArray();
            if (columns.Any(occupied.Contains)) return;
            var g = game.World.Generator;
            var floor = columns.Max(p => g.SurfaceHeight(p.X, p.Z));
            var blocks = new List<(BlockPos Pos, ushort Material)>();
            foreach (var p in columns)
            {
                int x = p.X - x0, z = p.Z - z0;
                for (var y = g.SurfaceHeight(p.X, p.Z) + 1; y <= floor; y++)
                    blocks.Add((new BlockPos(p.X, y, p.Z), Block.Stone));
                var boundary = x == 0 || x == width - 1 || z == 0 || z == depth - 1;
                var doorway = x == 0 && z == depth / 2;
                if (boundary)
                    for (var y = floor + 1; y <= floor + 3; y++)
                    {
                        if (doorway && y < floor + 3) continue;
                        var corner = (x == 0 || x == width - 1) && (z == 0 || z == depth - 1);
                        if (!corner && y == floor + 2 && z == depth - 1 && x % 3 == 2) continue;
                        blocks.Add((new BlockPos(p.X, y, p.Z), corner ? Block.Log : Block.Planks));
                    }
                var roof = floor + 4 + Math.Min(z, depth - 1 - z);
                if (z == 0 || z == depth - 1 || x == 0 || x == width - 1)
                    for (var y = floor + 4; y < roof; y++)
                        blocks.Add((new BlockPos(p.X, y, p.Z), Block.Planks));
                blocks.Add((new BlockPos(p.X, roof, p.Z), Block.Log));
            }

            if (blocks.Any(b => !VoxelWorld.InBounds(b.Pos.X, b.Pos.Y, b.Pos.Z) ||
                modified.Contains(ChunkPos.FromWorld(b.Pos.X, b.Pos.Y, b.Pos.Z)) ||
                game.World.GetBlock(b.Pos) != Block.Air)) return;

            foreach (var (p, material) in blocks)
                game.World.SetBlock(p.X, p.Y, p.Z, material);
            placed.UnionWith(columns);
        }
    }
}
