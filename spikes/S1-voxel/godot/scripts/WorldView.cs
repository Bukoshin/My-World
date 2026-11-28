using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using VoxelCore;

namespace S1Viewer;

/// <summary>
/// Generates a test area, turns VoxelCore meshes into Godot meshes and handles block edits.
/// All world access happens on the main thread; bulk meshing uses Parallel.ForEach while the world is read-only.
/// </summary>
public partial class WorldView : Node3D
{
    private const int HeightChunks = 4;

    private readonly VoxelWorld _world = new();
    private readonly Dictionary<ChunkPos, MeshInstance3D> _nodes = new();
    private StandardMaterial3D _material = null!;
    private MeshInstance3D _cursor = null!;
    private CameraRig _rig = null!;
    private TerrainGenerator _generator = null!;

    public int CutY { get; private set; } = GreedyMesher.NoCut;
    public double LastEditMs { get; private set; }
    public double LastRebuildMs { get; private set; }
    public double GenerateMs { get; private set; }
    public int ChunkCount => _nodes.Count;
    public int AreaMeters { get; private set; } = 128;

    public override void _Ready()
    {
        InputSetup.Register();
        var args = OS.GetCmdlineUserArgs();
        AreaMeters = (int)Arg(args, "--area=", 128);
        var seed = (int)Arg(args, "--seed=", 1);

        _rig = GetNode<CameraRig>("../CameraRig");
        _rig.ViewDistance = (float)Arg(args, "--view=", 256);
        _material = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 1f };
        _cursor = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = Vector3.One * 1.04f },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1, 1, 0, 0.35f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            },
            Visible = false,
        };
        AddChild(_cursor);

        _generator = new TerrainGenerator(seed);
        var side = Math.Max(1, AreaMeters / Chunk.Size);
        var positions = new List<ChunkPos>();
        for (var x = 0; x < side; x++)
        for (var z = 0; z < side; z++)
        for (var y = 0; y < HeightChunks; y++)
            positions.Add(new ChunkPos(x - side / 2, y, z - side / 2));

        var sw = Stopwatch.StartNew();
        var chunks = new Chunk[positions.Count];
        Parallel.For(0, positions.Count, i => chunks[i] = _generator.Generate(positions[i]));
        foreach (var c in chunks) _world.AddChunk(c);
        GenerateMs = sw.Elapsed.TotalMilliseconds;

        RebuildAll();
        GD.Print($"S1: {positions.Count} chunks, generate {GenerateMs:F0} ms, mesh {LastRebuildMs:F0} ms");
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("cut_toggle"))
        {
            CutY = CutY == GreedyMesher.NoCut ? (int)_rig.Focus.Y : GreedyMesher.NoCut;
            RebuildAll();
        }
        else if (CutY != GreedyMesher.NoCut && e.IsActionPressed("cut_up", allowEcho: true)) { CutY++; RebuildAll(); }
        else if (CutY != GreedyMesher.NoCut && e.IsActionPressed("cut_down", allowEcho: true)) { CutY--; RebuildAll(); }
        else if (e.IsActionPressed("place_block")) Edit(place: true);
        else if (e.IsActionPressed("remove_block")) Edit(place: false);
    }

    public override void _Process(double delta)
    {
        var hit = Pick();
        _cursor.Visible = hit != null;
        if (hit is { } h) _cursor.GlobalPosition = new Vector3(h.X + 0.5f, h.Y + 0.5f, h.Z + 0.5f);
    }

    private VoxelHit? Pick()
    {
        var (o, d) = _rig.PickRay();
        return VoxelRaycast.Cast(_world, o.X, o.Y, o.Z, d.X, d.Y, d.Z, 600, CutY);
    }

    private void Edit(bool place)
    {
        if (Pick() is not { } hit) return;
        var sw = Stopwatch.StartNew();
        var (x, y, z) = place ? hit.PlaceTarget : (hit.X, hit.Y, hit.Z);
        if (place && y >= CutY) return; // would be invisible
        foreach (var pos in _world.SetBlock(x, y, z, place ? Block.Wood : Block.Air))
            Apply(pos, GreedyMesher.Build(_world, pos, CutY));
        LastEditMs = sw.Elapsed.TotalMilliseconds;
    }

    private void RebuildAll()
    {
        var sw = Stopwatch.StartNew();
        var chunks = _world.Chunks.Select(c => c.Position).ToArray();
        var meshes = new MeshData[chunks.Length];
        Parallel.For(0, chunks.Length, i => meshes[i] = GreedyMesher.Build(_world, chunks[i], CutY));
        for (var i = 0; i < chunks.Length; i++) Apply(chunks[i], meshes[i]);
        LastRebuildMs = sw.Elapsed.TotalMilliseconds;
    }

    private void Apply(ChunkPos pos, MeshData data)
    {
        if (!_nodes.TryGetValue(pos, out var node))
        {
            node = new MeshInstance3D { Position = new Vector3(pos.X, pos.Y, pos.Z) * Chunk.Size };
            AddChild(node);
            _nodes[pos] = node;
        }

        if (data.Indices.Count == 0) { node.Mesh = null; return; }

        var vertexCount = data.Positions.Count / 3;
        var vertices = new Vector3[vertexCount];
        var normals = new Vector3[vertexCount];
        var colors = new Color[vertexCount];
        for (var i = 0; i < vertexCount; i++)
        {
            vertices[i] = new Vector3(data.Positions[i * 3], data.Positions[i * 3 + 1], data.Positions[i * 3 + 2]);
            normals[i] = new Vector3(data.Normals[i * 3], data.Normals[i * 3 + 1], data.Normals[i * 3 + 2]);
            colors[i] = ColorOf(data.BlockIds[i]);
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.Index] = data.Indices.ToArray();

        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, _material);
        node.Mesh = mesh;
    }

    private static Color ColorOf(ushort block) => block switch
    {
        Block.Grass => new Color(0.36f, 0.62f, 0.28f),
        Block.Dirt => new Color(0.48f, 0.34f, 0.22f),
        Block.Stone => new Color(0.5f, 0.5f, 0.52f),
        Block.Wood => new Color(0.72f, 0.55f, 0.3f),
        _ => new Color(1, 0, 1),
    };

    private static double Arg(string[] args, string prefix, double fallback)
    {
        var arg = args.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal));
        return arg != null && double.TryParse(arg[prefix.Length..], System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;
    }
}
