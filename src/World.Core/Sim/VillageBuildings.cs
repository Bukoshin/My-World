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
        TryPlaceHouse(game, center, 11, 21, 7, 5, modified);
        TryPlaceHouse(game, center, 23, -15, 8, 6, modified);
        TryPlaceHouse(game, center, -12, 15, 6, 5, modified);
        return true;
    }

    internal static bool SeedFordStation(GameWorld game)
    {
        if (game.Sim.FordStationChecked) return false;
        game.Sim.FordStationChecked = true;
        var generator = game.World.Generator;
        var z = ValleyGenerator.FordZ - 15;
        var site = new Point(generator.RiverX(z) - 25, z);
        var modified = game.World.Modified.ToHashSet();
        if (TryPlaceHouse(game, site, 0, 0, 9, 6, modified, roofMaterial: Block.Thatch))
        {
            game.Sim.FordStation = site with { X = site.X - 1, Z = site.Z + 3 };
            SeedFordApproach(game, site, modified);
        }
        return true;
    }

    private static void SeedFordApproach(GameWorld game, Point site, HashSet<ChunkPos> modified)
    {
        var world = game.World;
        var generator = world.Generator;
        for (var dx = -13; dx < 0; dx++)
        for (var lane = 0; lane < 2; lane++)
        {
            var x = site.X + dx;
            var z = site.Z + 3 + lane + (dx < -8 ? 2 : dx < -4 ? 1 : 0);
            var y = generator.SurfaceHeight(x, z);
            if (modified.Contains(ChunkPos.FromWorld(x, y, z)) || world.GetBlock(x, y, z) != Block.Grass) continue;
            world.SetBlock(x, y, z, Block.Gravel);
            game.Nav.UpdateColumn(new Point(x, z));
        }

        foreach (var (dx, dz) in new[] { (-6, -2), (-10, 0), (1, -4), (7, -4), (11, 6), (-5, 9) })
        {
            var root = new Point(site.X + dx, site.Z + dz);
            var blocks = generator.TreeBlocks(root, layered: true).ToArray();
            if (blocks.Any(b => modified.Contains(ChunkPos.FromWorld(b.Pos.X, b.Pos.Y, b.Pos.Z)) ||
                world.GetBlock(b.Pos) != Block.Air)) continue;
            foreach (var (pos, material) in blocks) world.SetBlock(pos.X, pos.Y, pos.Z, material);
            game.Nav.UpdateColumn(root);
            game.Sim.FordGrove.Add(root);
        }
    }

    internal static Point? BuildFamilyHome(GameWorld game)
    {
        var center = ValleySetup.VillageCenter(game.World.Generator);
        for (var row = 0; row < 5; row++)
        for (var col = 0; col < 5; col++)
        {
            var dx = -25 - col * 10;
            var dz = -27 + row * 9;
            var entrance = new Point(center.X + dx - 1, center.Z + dz + 2);
            if (game.Sim.Households.Any(h => h.Home == entrance)) continue;
            if (game.Nav.IsWalkable(entrance) && TryPlaceHouse(game, center, dx, dz, 6, 5)) return entrance;
        }
        return null;
    }

    internal static BlockPos? BuildService(GameWorld game, bool townHall)
    {
        var center = ValleySetup.VillageCenter(game.World.Generator);
        var width = townHall ? 9 : 7;
        var depth = townHall ? 7 : 5;
        var roof = townHall ? Block.Log : Block.Thatch;
        var dx = townHall ? 10 : -6;
        for (var row = 0; row < 3; row++)
        {
            var dz = -38 - row * 10;
            if (!TryPlaceHouse(game, center, dx, dz, width, depth, roofMaterial: roof)) continue;
            var x = center.X + dx;
            var z = center.Z + dz;
            return new BlockPos(x, Foundation(game.World.Generator, x, z, width, depth) + 4, z);
        }
        return null;
    }

    internal static BlockPos? BuildWatchpost(GameWorld game)
    {
        var center = ValleySetup.VillageCenter(game.World.Generator);
        foreach (var (dx, dz) in new[] { (19, -8), (19, 7), (12, -24) })
        {
            const int width = 5;
            const int depth = 5;
            if (!TryPlaceHouse(game, center, dx, dz, width, depth)) continue;
            var x = center.X + dx;
            var z = center.Z + dz;
            return new BlockPos(x, Foundation(game.World.Generator, x, z, width, depth) + 4, z);
        }
        return null;
    }

    private static int Foundation(ValleyGenerator generator, int x0, int z0, int width, int depth) =>
        (from x in Enumerable.Range(x0, width)
         from z in Enumerable.Range(z0, depth)
         select generator.SurfaceHeight(x, z)).Max();

    private static bool TryPlaceHouse(GameWorld game, Point center, int dx, int dz, int width, int depth,
        HashSet<ChunkPos>? modified = null, ushort roofMaterial = Block.Log)
    {
        var occupied = game.Sim.Players.Select(p => new Point(p.X, p.Z))
            .Concat(game.Sim.Npcs.Select(n => n.Pos))
            .Concat(game.Sim.Creatures.Select(c => c.Pos)).ToHashSet();
        var x0 = center.X + dx;
        var z0 = center.Z + dz;
        var columns = (from x in Enumerable.Range(x0, width)
                       from z in Enumerable.Range(z0, depth)
                       select new Point(x, z)).ToArray();
        if (columns.Any(occupied.Contains)) return false;
        var g = game.World.Generator;
        var floor = Foundation(g, x0, z0, width, depth);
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
            blocks.Add((new BlockPos(p.X, roof, p.Z), roofMaterial));
        }

        if (blocks.Any(b => !VoxelWorld.InBounds(b.Pos.X, b.Pos.Y, b.Pos.Z) ||
            (modified?.Contains(ChunkPos.FromWorld(b.Pos.X, b.Pos.Y, b.Pos.Z)) == true) ||
            game.World.GetBlock(b.Pos) != Block.Air)) return false;

        if (modified == null)
        {
            var terrain = new VoxelWorld(g);
            foreach (var p in columns)
            for (var y = g.SurfaceHeight(p.X, p.Z) - 2; y <= floor + depth + 4; y++)
                if (game.World.GetBlock(p.X, y, p.Z) != terrain.GetBlock(p.X, y, p.Z))
                    return false;
        }

        foreach (var (p, material) in blocks)
        {
            game.World.SetBlock(p.X, p.Y, p.Z, material);
            if (modified == null) game.AfterEdit(GameWorld.Stockpile, p, Block.Air, material);
        }
        foreach (var column in columns) game.Nav.UpdateColumn(column);
        foreach (var npc in game.Sim.Npcs)
            if (npc.Path?.Any(columns.Contains) == true) npc.Path = null;
        return true;
    }
}
