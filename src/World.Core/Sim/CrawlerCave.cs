using World.Core.Voxel;

namespace World.Core.Sim;

/// <summary>A starter cave on the southwest hillside, added once without changing terrain generation.</summary>
internal static class CrawlerCave
{
    private const int RampLength = 8;
    private const int ChamberDepth = 7;

    internal static Point Entrance(ValleyGenerator generator)
    {
        var village = ValleySetup.VillageCenter(generator);
        return new Point(village.X - 32, village.Z + 52);
    }

    internal static bool Seed(GameWorld w)
    {
        if (w.Sim.CrawlerCaveChecked) return false;
        w.Sim.CrawlerCaveChecked = true;
        var generator = w.World.Generator;
        var entrance = Entrance(generator);
        var rampTop = generator.SurfaceHeight(entrance.X, entrance.Z - 1);
        var chamberFloor = rampTop - RampLength;
        var changes = new List<BlockPos>();
        for (var dz = 0; dz < RampLength + ChamberDepth; dz++)
        {
            var ramp = dz < RampLength;
            var halfWidth = ramp ? 1 : 3;
            var targetFloor = rampTop - Math.Min(dz + 1, RampLength);
            for (var dx = -halfWidth; dx <= halfWidth; dx++)
            {
                var x = entrance.X + dx;
                var z = entrance.Z + dz;
                var top = generator.SurfaceHeight(x, z);
                if (top < targetFloor || (!ramp && top < chamberFloor + 4)) return true;
                var ceiling = ramp ? Math.Max(top, targetFloor + 3) : targetFloor + 3;
                for (var y = targetFloor + 1; y <= ceiling; y++)
                    changes.Add(new BlockPos(x, y, z));
            }
        }

        var template = new VoxelWorld(generator);
        var columns = changes.Select(p => p.Column).ToHashSet();
        if (w.Sim.Players.Any(p => columns.Contains(new Point(p.X, p.Z))) ||
            w.Sim.Npcs.Any(n => columns.Contains(n.Pos)) ||
            w.Sim.Creatures.Any(c => columns.Contains(c.Pos)) ||
            changes.Any(p => w.World.GetBlock(p) != template.GetBlock(p) ||
                w.World.GetBlock(p with { Y = p.Y - 1 }) != template.GetBlock(p with { Y = p.Y - 1 })))
            return true;

        foreach (var p in changes) w.World.SetBlock(p.X, p.Y, p.Z, Block.Air);
        foreach (var column in columns) w.Nav.UpdateColumn(column);
        foreach (var npc in w.Sim.Npcs)
            if (npc.Path?.Any(columns.Contains) == true) npc.Path = null;
        w.Sim.CrawlerCaveBuilt = true;
        return true;
    }
}
