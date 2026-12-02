using World.Core.Voxel;

namespace World.Core.Sim;

/// <summary>Starter livestock yard. The entrance stays open for herding; intact fencing deters wolves.</summary>
internal static class AnimalPen
{
    private const int Width = 13;
    private const int Depth = 8;

    private static Point Corner(GameWorld w)
    {
        var village = ValleySetup.VillageCenter(w.World.Generator);
        return new Point(village.X - 18, village.Z + 21);
    }

    internal static Point Home(GameWorld w)
    {
        var corner = Corner(w);
        return new Point(corner.X + Width / 2, corner.Z + Depth / 2);
    }

    internal static bool Contains(GameWorld w, Point p)
    {
        var corner = Corner(w);
        return p.X > corner.X && p.X < corner.X + Width - 1 &&
               p.Z > corner.Z && p.Z < corner.Z + Depth - 1;
    }

    internal static Point ShelterCenter(GameWorld w)
    {
        var corner = Corner(w);
        return new Point(corner.X + 3, corner.Z + 5);
    }

    internal static bool SeekShelter(GameWorld w, CreatureRecord animal)
    {
        var center = ShelterCenter(w);
        var roofY = ShelterRoofHeight(w, center);
        if (w.World.GetBlock(center.X, roofY, center.Z) != Block.Thatch) return false;
        if (animal.Pos == center) return true;
        if (w.Paths.Find(animal.Pos, center, maxNodes: 256) is not { Count: > 1 } path ||
            !path.All(p => Contains(w, p))) return false;
        (animal.X, animal.Z, animal.Fleeing) = (path[1].X, path[1].Z, 0);
        return true;
    }

    private static IEnumerable<Point> ShelterColumns(Point center) =>
        from x in Enumerable.Range(center.X - 2, 5)
        from z in Enumerable.Range(center.Z - 1, 3)
        select new Point(x, z);

    private static int ShelterRoofHeight(GameWorld w, Point center) =>
        ShelterColumns(center).Max(p => w.World.Generator.SurfaceHeight(p.X, p.Z)) + 4;

    internal static bool SeedShelter(GameWorld w)
    {
        if (w.Sim.AnimalShelterChecked) return false;
        w.Sim.AnimalShelterChecked = true;
        if (!IsIntact(w)) return true;

        var center = ShelterCenter(w);
        var roofY = ShelterRoofHeight(w, center);
        var columns = ShelterColumns(center).ToArray();
        var occupied = w.Sim.Players.Select(p => new Point(p.X, p.Z))
            .Concat(w.Sim.Npcs.Select(n => n.Pos)).Concat(w.Sim.Creatures.Select(c => c.Pos)).ToHashSet();
        var template = new VoxelWorld(w.World.Generator);
        var blocks = new List<(BlockPos Pos, ushort Material)>();
        foreach (var column in columns)
        {
            var (x, z) = column;
            var ground = w.World.Generator.SurfaceHeight(x, z);
            var post = Math.Abs(x - center.X) == 2 && Math.Abs(z - center.Z) == 1;
            if ((post && occupied.Contains(column)) || !VoxelWorld.InBounds(x, roofY, z)) return true;
            for (var y = ground; y <= roofY; y++)
                if (w.World.GetBlock(x, y, z) != template.GetBlock(x, y, z) ||
                    (y > ground && w.World.GetBlock(x, y, z) != Block.Air)) return true;
            if (post)
                for (var y = ground + 1; y < roofY; y++)
                    blocks.Add((new BlockPos(x, y, z), Block.Log));
            blocks.Add((new BlockPos(x, roofY, z), Block.Thatch));
        }

        foreach (var (p, material) in blocks) w.World.SetBlock(p.X, p.Y, p.Z, material);
        foreach (var column in columns) w.Nav.UpdateColumn(column);
        foreach (var npc in w.Sim.Npcs) npc.Path = null;
        return true;
    }

    private static IEnumerable<BlockPos> Fence(GameWorld w)
    {
        var corner = Corner(w);
        var generator = w.World.Generator;
        for (var x = 0; x < Width; x++)
        for (var z = 0; z < Depth; z++)
        {
            if (x != 0 && x != Width - 1 && z != 0 && z != Depth - 1) continue;
            if (z == 0 && x == Width / 2) continue;
            var px = corner.X + x;
            var pz = corner.Z + z;
            var top = generator.SurfaceHeight(px, pz);
            yield return new BlockPos(px, top + 1, pz);
            yield return new BlockPos(px, top + 2, pz);
        }
    }

    internal static bool IsIntact(GameWorld w) =>
        w.Sim.AnimalPenBuilt && Fence(w).All(p => w.World.GetBlock(p) == Block.Planks);

    internal static bool Seed(GameWorld w)
    {
        if (w.Sim.AnimalPenChecked) return false;
        w.Sim.AnimalPenChecked = true;
        var fence = Fence(w).ToArray();
        var templates = new VoxelWorld(w.World.Generator);
        var occupied = w.Sim.Players.Select(p => new Point(p.X, p.Z))
            .Concat(w.Sim.Npcs.Select(n => n.Pos)).Concat(w.Sim.Creatures.Select(c => c.Pos)).ToHashSet();
        if (fence.Any(p => !VoxelWorld.InBounds(p.X, p.Y, p.Z) || occupied.Contains(p.Column) ||
                           w.World.GetBlock(p) != Block.Air ||
                           w.World.GetBlock(p with { Y = p.Y - 1 }) != templates.GetBlock(p with { Y = p.Y - 1 })))
            return true;

        foreach (var p in fence) w.World.SetBlock(p.X, p.Y, p.Z, Block.Planks);
        foreach (var column in fence.Select(p => p.Column).Distinct()) w.Nav.UpdateColumn(column);
        foreach (var npc in w.Sim.Npcs) npc.Path = null;
        w.Sim.AnimalPenBuilt = true;
        return true;
    }
}
