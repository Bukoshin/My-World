using World.Core.Voxel;

namespace World.Core.Sim;

/// <summary>Local stability rules for deep excavations. A braced cavity remains open; loose material moves instead of spawning.</summary>
internal static class Excavation
{
    internal const int MinimumDepth = 3;
    private static readonly Point[] Sides = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];

    internal static bool IsAnchored(IBlockReader world, BlockPos p)
    {
        for (var y = p.Y - 1; y >= 0; y--)
        {
            var below = world.GetBlock(p.X, y, p.Z);
            if (below != Block.Brace) return Block.IsTerrain(below);
        }
        return false;
    }

    internal static IEnumerable<BlockPos> NearbyOpenings(BlockPos edit)
    {
        yield return edit;
        yield return edit with { Y = edit.Y - 1 };
        for (var dy = -2; dy <= 2; dy++)
        foreach (var side in Sides)
            yield return new BlockPos(edit.X + side.X, edit.Y + dy, edit.Z + side.Z);
    }

    internal static BlockPos? FindLooseMaterial(VoxelWorld world, BlockPos opening)
    {
        if (opening.Y <= 0 || !VoxelWorld.InBounds(opening.X, opening.Y + 2, opening.Z)
            || world.Generator.SurfaceHeight(opening.X, opening.Z) - opening.Y < MinimumDepth
            || world.GetBlock(opening) != Block.Air || world.GetBlock(opening with { Y = opening.Y + 1 }) != Block.Air
            || !Block.IsTerrain(world.GetBlock(opening with { Y = opening.Y - 1 })))
            return null;

        foreach (var side in Sides)
        for (var dy = 0; dy <= 1; dy++)
        {
            var brace = new BlockPos(opening.X + side.X, opening.Y + dy, opening.Z + side.Z);
            if (world.GetBlock(brace) == Block.Brace && IsAnchored(world, brace)) return null;
        }

        var roof = opening with { Y = opening.Y + 2 };
        if (Block.IsTerrain(world.GetBlock(roof))) return roof;
        if (world.GetBlock(roof) != Block.Air) return null;

        foreach (var side in Sides)
        {
            var wallTop = new BlockPos(roof.X + side.X, roof.Y, roof.Z + side.Z);
            if (Block.IsTerrain(world.GetBlock(wallTop)) &&
                Block.IsTerrain(world.GetBlock(wallTop with { Y = wallTop.Y - 1 })) &&
                Block.IsTerrain(world.GetBlock(wallTop with { Y = wallTop.Y - 2 })))
                return wallTop;
        }

        return null;
    }
}
