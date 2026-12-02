namespace World.Core.Voxel;

public readonly record struct VoxelHit(BlockPos Block, int NormalX, int NormalY, int NormalZ, ushort Id)
{
    /// <summary>The empty cell in front of the hit face, where a new block would go.</summary>
    public BlockPos PlaceTarget => new(Block.X + NormalX, Block.Y + NormalY, Block.Z + NormalZ);
}

/// <summary>
/// Grid traversal (Amanatides and Woo, from S1). Engine-free, so block picking needs no physics colliders.
/// Water is passed through (one aims at the river bed); blocks at or above the cut are ignored.
/// </summary>
public static class VoxelRaycast
{
    public static VoxelHit? Cast(IBlockReader world, double ox, double oy, double oz, double dx, double dy, double dz,
        double maxDistance, int cutY = GreedyMesher.NoCut)
    {
        var len = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (len < 1e-9) return null;
        dx /= len; dy /= len; dz /= len;
        int x = (int)Math.Floor(ox), y = (int)Math.Floor(oy), z = (int)Math.Floor(oz);
        int stepX = Math.Sign(dx), stepY = Math.Sign(dy), stepZ = Math.Sign(dz);
        double tMaxX = Boundary(ox, dx), tMaxY = Boundary(oy, dy), tMaxZ = Boundary(oz, dz);
        double tDeltaX = stepX == 0 ? double.PositiveInfinity : 1 / Math.Abs(dx);
        double tDeltaY = stepY == 0 ? double.PositiveInfinity : 1 / Math.Abs(dy);
        double tDeltaZ = stepZ == 0 ? double.PositiveInfinity : 1 / Math.Abs(dz);
        int nx = 0, ny = 0, nz = 0;
        double t = 0;
        while (t <= maxDistance)
        {
            if (y < cutY)
            {
                var block = world.GetBlock(x, y, z);
                var position = new BlockPos(x, y, z);
                if (Block.IsHalfTimber(block))
                {
                    var partial = IntersectPartial(position, block, ox, oy, oz, dx, dy, dz, maxDistance);
                    if (partial != null) return partial;
                }
                else if (block is not (Block.Air or Block.Water)) return new VoxelHit(position, nx, ny, nz, block);
            }
            if (tMaxX < tMaxY && tMaxX < tMaxZ) { x += stepX; t = tMaxX; tMaxX += tDeltaX; (nx, ny, nz) = (-stepX, 0, 0); }
            else if (tMaxY < tMaxZ) { y += stepY; t = tMaxY; tMaxY += tDeltaY; (nx, ny, nz) = (0, -stepY, 0); }
            else { z += stepZ; t = tMaxZ; tMaxZ += tDeltaZ; (nx, ny, nz) = (0, 0, -stepZ); }
        }
        return null;
    }

    private static VoxelHit? IntersectPartial(BlockPos p, ushort block, double ox, double oy, double oz,
        double dx, double dy, double dz, double maxDistance)
    {
        var size = Block.ShapeSize(block);
        ReadOnlySpan<double> origin = [ox, oy, oz];
        ReadOnlySpan<double> direction = [dx, dy, dz];
        ReadOnlySpan<double> min = [p.X + (1 - size.X) / 2, p.Y, p.Z + (1 - size.Z) / 2];
        ReadOnlySpan<double> extent = [size.X, size.Y, size.Z];
        var enter = 0d;
        var exit = maxDistance;
        var axis = -1;
        var sign = 0;
        for (var i = 0; i < 3; i++)
        {
            var end = min[i] + extent[i];
            if (direction[i] == 0)
            {
                if (origin[i] < min[i] || origin[i] > end) return null;
                continue;
            }

            var a = (min[i] - origin[i]) / direction[i];
            var b = (end - origin[i]) / direction[i];
            var near = Math.Min(a, b);
            if (near >= enter)
            {
                enter = near;
                axis = i;
                sign = -Math.Sign(direction[i]);
            }
            exit = Math.Min(exit, Math.Max(a, b));
            if (enter > exit) return null;
        }
        return new VoxelHit(p, axis == 0 ? sign : 0, axis == 1 ? sign : 0, axis == 2 ? sign : 0, block);
    }

    private static double Boundary(double origin, double dir)
    {
        if (dir == 0) return double.PositiveInfinity;
        var cell = Math.Floor(origin);
        return dir > 0 ? (cell + 1 - origin) / dir : (origin - cell) / -dir;
    }
}
