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
                if (block is not (Block.Air or Block.Water)) return new VoxelHit(new BlockPos(x, y, z), nx, ny, nz, block);
            }
            if (tMaxX < tMaxY && tMaxX < tMaxZ) { x += stepX; t = tMaxX; tMaxX += tDeltaX; (nx, ny, nz) = (-stepX, 0, 0); }
            else if (tMaxY < tMaxZ) { y += stepY; t = tMaxY; tMaxY += tDeltaY; (nx, ny, nz) = (0, -stepY, 0); }
            else { z += stepZ; t = tMaxZ; tMaxZ += tDeltaZ; (nx, ny, nz) = (0, 0, -stepZ); }
        }
        return null;
    }

    private static double Boundary(double origin, double dir)
    {
        if (dir == 0) return double.PositiveInfinity;
        var cell = Math.Floor(origin);
        return dir > 0 ? (cell + 1 - origin) / dir : (origin - cell) / -dir;
    }
}
