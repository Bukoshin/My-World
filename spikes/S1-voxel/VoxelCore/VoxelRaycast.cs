using System;

namespace VoxelCore;

public readonly record struct VoxelHit(int X, int Y, int Z, int NormalX, int NormalY, int NormalZ, ushort Block)
{
    /// <summary>The empty cell in front of the hit face, where a new block would go.</summary>
    public (int X, int Y, int Z) PlaceTarget => (X + NormalX, Y + NormalY, Z + NormalZ);
}

/// <summary>
/// Grid traversal (Amanatides and Woo). Engine-free, so block picking needs no physics colliders.
/// Blocks at or above <c>cutY</c> are ignored, matching what the cut view shows.
/// </summary>
public static class VoxelRaycast
{
    public static VoxelHit? Cast(VoxelWorld world, double ox, double oy, double oz, double dx, double dy, double dz,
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
                if (block != Block.Air) return new VoxelHit(x, y, z, nx, ny, nz, block);
            }

            if (tMaxX < tMaxY && tMaxX < tMaxZ)
            {
                x += stepX; t = tMaxX; tMaxX += tDeltaX; nx = -stepX; ny = 0; nz = 0;
            }
            else if (tMaxY < tMaxZ)
            {
                y += stepY; t = tMaxY; tMaxY += tDeltaY; nx = 0; ny = -stepY; nz = 0;
            }
            else
            {
                z += stepZ; t = tMaxZ; tMaxZ += tDeltaZ; nx = 0; ny = 0; nz = -stepZ;
            }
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
