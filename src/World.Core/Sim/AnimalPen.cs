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
