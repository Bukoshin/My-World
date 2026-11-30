using World.Core.Voxel;

namespace World.Core.Nav;

/// <summary>A bounded jump with a checked flight path and a known standing landing.</summary>
public readonly record struct Leap(float X, int Y, float Z, float EndX, int EndY, float EndZ)
{
    public const float Duration = 0.75f;

    public (float X, float Y, float Z) Sample(float t) =>
        (X + (EndX - X) * t, Y + (EndY - Y) * t * t + 4f * 0.9f * t * (1f - t), Z + (EndZ - Z) * t);

    public static Leap? Find(IBlockReader world, float x, int y, float z, float dx, float dz)
    {
        if (!Walkability.CanStandAt(world, (int)x, y, (int)z)) return null;
        var length = MathF.Sqrt(dx * dx + dz * dz);
        if (!float.IsFinite(length) || length < 0.1f) return null;
        foreach (var distance in new[] { 3.4f, 2.8f, 2.2f, 1.6f, 1.0f })
        {
            var endX = x + dx / length * distance;
            var endZ = z + dz / length * distance;
            for (var endY = y + 1; endY >= Math.Max(1, y - 3); endY--)
            {
                if (!Walkability.CanStandAt(world, (int)MathF.Floor(endX), endY, (int)MathF.Floor(endZ))) continue;
                var leap = new Leap(x, y, z, endX, endY, endZ);
                if (leap.IsClear(world)) return leap;
            }
        }
        return null;
    }

    public bool IsClear(IBlockReader world)
    {
        for (var step = 1; step <= 40; step++)
        {
            var (x, y, z) = Sample(step / 40f);
            var colX = (int)MathF.Floor(x);
            var colZ = (int)MathF.Floor(z);
            var bottom = (int)MathF.Floor(y + 0.001f);
            var top = (int)MathF.Floor(y + 1.65f);
            for (var cellY = bottom; cellY <= top; cellY++)
            {
                if (!VoxelWorld.InBounds(colX, cellY, colZ)) return false;
                var block = world.GetBlock(colX, cellY, colZ);
                if (block == Block.Air || (Block.IsHalfTimber(block) && y >= cellY + 0.5f)) continue;
                return false;
            }
        }
        return true;
    }
}
