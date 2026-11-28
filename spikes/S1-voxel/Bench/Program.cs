using System.Diagnostics;
using System.Runtime.InteropServices;
using VoxelCore;

// S1 CPU benchmark: generation, meshing and edit latency without rendering.
// Usage: dotnet run -c Release -- [areaMeters=128] [seed=1]
var area = args.Length > 0 ? int.Parse(args[0]) : 128;
var seed = args.Length > 1 ? int.Parse(args[1]) : 1;
const int heightChunks = 4; // 128 m vertical
var side = area / Chunk.Size;

Console.WriteLine($"Machine: {Environment.ProcessorCount} logical CPUs, {RuntimeInformation.OSArchitecture}, {RuntimeInformation.OSDescription}, {RuntimeInformation.FrameworkDescription}");
Console.WriteLine($"Area: {area} x {area} x {heightChunks * Chunk.Size} m = {side * side * heightChunks} chunks, seed {seed}");

var generator = new TerrainGenerator(seed);
var world = new VoxelWorld();
var positions = new List<ChunkPos>();
for (var x = 0; x < side; x++)
for (var z = 0; z < side; z++)
for (var y = 0; y < heightChunks; y++)
    positions.Add(new ChunkPos(x - side / 2, y, z - side / 2));

// Warm-up so JIT does not distort the first samples.
GreedyMesher.Build(WorldOf(generator.Generate(new ChunkPos(99, 1, 99))), new ChunkPos(99, 1, 99));

var memBefore = GC.GetTotalMemory(true);
var genMs = new List<double>();
foreach (var p in positions)
{
    var sw = Stopwatch.StartNew();
    world.AddChunk(generator.Generate(p));
    genMs.Add(sw.Elapsed.TotalMilliseconds);
}
var memAfter = GC.GetTotalMemory(true);

var meshMs = new List<double>();
long triangles = 0;
foreach (var p in positions)
{
    var sw = Stopwatch.StartNew();
    var mesh = GreedyMesher.Build(world, p);
    meshMs.Add(sw.Elapsed.TotalMilliseconds);
    triangles += mesh.TriangleCount;
}

long trianglesCut = 0;
var cutY = 40;
foreach (var p in positions) trianglesCut += GreedyMesher.Build(world, p, cutY).TriangleCount;

var parallel = Stopwatch.StartNew();
Parallel.ForEach(positions, p => GreedyMesher.Build(world, p));
var parallelMs = parallel.Elapsed.TotalMilliseconds;

// Edit latency: change one block near the surface, rebuild every stale mesh.
var rng = new Random(seed);
var editMs = new List<double>();
var half = side / 2 * Chunk.Size;
for (var i = 0; i < 300; i++)
{
    var wx = rng.Next(-half, half);
    var wz = rng.Next(-half, half);
    var wy = generator.SurfaceHeight(wx, wz);
    var sw = Stopwatch.StartNew();
    var dirty = world.SetBlock(wx, wy, wz, i % 2 == 0 ? Block.Air : Block.Wood);
    foreach (var d in dirty) GreedyMesher.Build(world, d);
    editMs.Add(sw.Elapsed.TotalMilliseconds);
}

Console.WriteLine();
Console.WriteLine("| Messgröße | p50 | p95 | max |");
Console.WriteLine("|---|---|---|---|");
Row("Generierung pro Chunk (ms, 1 Thread)", genMs);
Row("Meshing pro Chunk (ms, 1 Thread)", meshMs);
Row("Blockänderung inkl. Remesh (ms)", editMs);
Console.WriteLine();
Console.WriteLine($"Meshing aller {positions.Count} Chunks parallel: {parallelMs:F0} ms");
Console.WriteLine($"Dreiecke gesamt ohne Schnitt: {triangles:N0}");
Console.WriteLine($"Dreiecke gesamt mit Schnitt bei y={cutY}: {trianglesCut:N0}");
Console.WriteLine($"Speicher Voxeldaten: {(memAfter - memBefore) / 1024.0 / 1024.0:F1} MB");

static void Row(string name, List<double> v)
{
    var s = v.OrderBy(x => x).ToArray();
    double P(double p) => s[Math.Max((int)Math.Ceiling(p / 100 * s.Length), 1) - 1];
    Console.WriteLine($"| {name} | {P(50):F2} | {P(95):F2} | {s[^1]:F2} |");
}

static VoxelWorld WorldOf(Chunk c) { var w = new VoxelWorld(); w.AddChunk(c); return w; }
