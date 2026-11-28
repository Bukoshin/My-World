namespace VoxelCore;

/// <summary>
/// Deterministic terrain from a seed: heightmap with grass/dirt/stone layers and 3D-noise caves.
/// Version must be stored per world, so later changes never alter existing worlds.
/// </summary>
public sealed class TerrainGenerator
{
    public const int Version = 1;

    private readonly FastNoiseLite _height;
    private readonly FastNoiseLite _caves;

    public TerrainGenerator(int seed)
    {
        _height = new FastNoiseLite(seed);
        _height.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
        _height.SetFractalType(FastNoiseLite.FractalType.FBm);
        _height.SetFractalOctaves(4);
        _height.SetFrequency(0.008f);

        _caves = new FastNoiseLite(seed + 1);
        _caves.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
        _caves.SetFrequency(0.04f);
    }

    public int SurfaceHeight(int wx, int wz) => 48 + (int)(_height.GetNoise(wx, wz) * 24f);

    public Chunk Generate(ChunkPos pos)
    {
        var chunk = new Chunk(pos);
        int ox = pos.X * Chunk.Size, oy = pos.Y * Chunk.Size, oz = pos.Z * Chunk.Size;

        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var surface = SurfaceHeight(ox + x, oz + z);
            for (var y = 0; y < Chunk.Size; y++)
            {
                var wy = oy + y;
                if (wy > surface) continue;
                var depth = surface - wy;
                // Caves only below the top layers, so the surface stays closed.
                if (depth > 4 && wy > 1 && _caves.GetNoise(ox + x, wy, oz + z) > 0.55f) continue;
                chunk.SetRaw(x, y, z, depth == 0 ? Block.Grass : depth <= 3 ? Block.Dirt : Block.Stone);
            }
        }

        return chunk;
    }
}
