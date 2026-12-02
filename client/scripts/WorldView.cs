using System.Collections.Generic;
using System.Linq;
using Godot;
using World.Core.Voxel;
using World.Net;

namespace UnwrittenRealms.Client;

/// <summary>
/// Turns the chunks the server streamed into meshes. Remeshing is queued and limited per frame,
/// nearest chunks first, so a burst of chunks or deltas never blows the frame budget (11.1 ms on the Steam Frame).
/// </summary>
public partial class WorldView : Node3D
{
    public const int MeshesPerFrame = 4;

    private readonly Dictionary<ChunkPos, (MeshInstance3D Opaque, MeshInstance3D Water)> _nodes = new();
    private readonly HashSet<ChunkPos> _dirty = new();
    private ShaderMaterial _material = null!;
    private ShaderMaterial _waterMaterial = null!;
    private ClientSession? _session;
    private int _cutY = GreedyMesher.NoCut;

    public int ChunkCount => _nodes.Count;
    public int Pending => _dirty.Count;
    public Vector3 Focus { get; set; }

    public int CutY
    {
        get => _cutY;
        set { _cutY = value; foreach (var p in _nodes.Keys) _dirty.Add(p); }
    }

    public override void _Ready()
    {
        _material = new ShaderMaterial { Shader = GD.Load<Shader>("res://art/valley_surfaces.gdshader") };
        _material.SetShaderParameter("plank_texture", GD.Load<Texture2D>("res://art/materials/weathered_planks.jpg"));
        _material.SetShaderParameter("paper_texture", GD.Load<Texture2D>("res://art/materials/paper_fiber.png"));
        _waterMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://art/river_surface.gdshader") };
    }

    public void Attach(ClientSession session)
    {
        _session = session;
        session.ChunkChanged += MarkSurfaceNeighbors;
        session.ChunkRemoved += p =>
        {
            Remove(p);
            MarkSurfaceNeighbors(p);
        };
        session.TreeFell += AnimateFall;
    }

    private void AnimateFall(TreeFallView fall)
    {
        if (fall.Landing.Count == 0) return;
        var p = fall.Trunk;
        var pivot = new Node3D { Position = new Vector3(p.X + 0.5f, p.Y, p.Z + 0.5f) };
        AddChild(pivot);
        var trunkMaterial = new StandardMaterial3D { AlbedoColor = ColorOf(Block.Log) };
        var pieces = new MeshInstance3D[fall.Landing.Count];
        var destinations = new Vector3[pieces.Length];
        for (var i = 0; i < pieces.Length; i++)
        {
            var cell = fall.Landing[i];
            destinations[i] = new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f) - pivot.Position;
            pieces[i] = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.78f, 1f, 0.78f) },
                Position = Vector3.Up * (i + 0.5f),
                MaterialOverride = trunkMaterial,
            };
            pivot.AddChild(pieces[i]);
        }
        var crown = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(2.1f, 1.35f, 2.1f) },
            Position = Vector3.Up * (pieces.Length + 0.45f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = ColorOf(Block.Leaves) },
        };
        pivot.AddChild(crown);
        var axis = new Vector3(fall.Direction.Z, 0, -fall.Direction.X);
        var tween = CreateTween();
        tween.TweenMethod(Callable.From<float>(progress =>
        {
            var rotation = new Quaternion(axis, Mathf.Lerp(0.07f, Mathf.Pi / 2f, progress * progress));
            var settle = Mathf.SmoothStep(0.65f, 1f, progress);
            for (var i = 0; i < pieces.Length; i++)
            {
                pieces[i].Quaternion = rotation;
                pieces[i].Position = (rotation * (Vector3.Up * (i + 0.5f))).Lerp(destinations[i], settle);
            }
            crown.Quaternion = rotation;
            crown.Position = pieces[^1].Position + rotation * Vector3.Up * 0.96f;
            crown.Scale = Vector3.One * (1f - settle);
        }), 0f, 1f, 0.75f);
        tween.TweenCallback(Callable.From(pivot.QueueFree));
    }

    private void MarkSurfaceNeighbors(ChunkPos center)
    {
        if (_session == null) return;
        for (var z = -1; z <= 1; z++)
        for (var x = -1; x <= 1; x++)
        for (var y = 0; y < VoxelWorld.SizeY / Chunk.Size; y++)
        {
            var neighbor = new ChunkPos(center.X + x, y, center.Z + z);
            if (_session.Chunks.ContainsKey(neighbor)) _dirty.Add(neighbor);
        }
    }

    public override void _Process(double delta)
    {
        if (_session == null || _dirty.Count == 0) return;
        var focus = ChunkPos.FromWorld((int)Focus.X, (int)Focus.Y, (int)Focus.Z);
        var next = _dirty.OrderBy(p => Mathf.Abs(p.X - focus.X) + Mathf.Abs(p.Z - focus.Z)).Take(MeshesPerFrame).ToList();
        foreach (var pos in next)
        {
            _dirty.Remove(pos);
            if (!_session.Chunks.ContainsKey(pos)) continue;
            var (opaque, water) = GreedyMesher.Build(_session, pos, _cutY, smoothGround: true);
            Apply(pos, opaque, water);
        }
    }

    private void Remove(ChunkPos pos)
    {
        _dirty.Remove(pos);
        if (!_nodes.Remove(pos, out var n)) return;
        n.Opaque.QueueFree();
        n.Water.QueueFree();
    }

    private void Apply(ChunkPos pos, MeshData opaque, MeshData water)
    {
        if (!_nodes.TryGetValue(pos, out var n))
        {
            var origin = new Vector3(pos.X, pos.Y, pos.Z) * Chunk.Size;
            n = (new MeshInstance3D { Position = origin }, new MeshInstance3D { Position = origin, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            AddChild(n.Opaque);
            AddChild(n.Water);
            _nodes[pos] = n;
        }
        n.Opaque.Mesh = ToMesh(opaque, _material);
        n.Water.Mesh = ToMesh(water, _waterMaterial);
    }

    private ArrayMesh? ToMesh(MeshData data, Material material)
    {
        if (data.Indices.Count == 0) return null;
        var count = data.Positions.Count / 3;
        var vertices = new Vector3[count];
        var normals = new Vector3[count];
        var colors = new Color[count];
        var styles = material == _material ? new Vector2[count] : null;
        for (var i = 0; i < count; i++)
        {
            vertices[i] = new Vector3(data.Positions[i * 3], data.Positions[i * 3 + 1], data.Positions[i * 3 + 2]);
            normals[i] = new Vector3(data.Normals[i * 3], data.Normals[i * 3 + 1], data.Normals[i * 3 + 2]);
            var block = data.BlockIds[i];
            colors[i] = ColorOf(block);
            if (styles != null) styles[i] = new Vector2(SurfaceStyle(block, normals[i]), block == Block.Leaves && _cutY == GreedyMesher.NoCut ? 1 : 0);
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        if (styles != null) arrays[(int)Mesh.ArrayType.TexUV2] = styles;
        arrays[(int)Mesh.ArrayType.Index] = data.Indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }

    // Values match the surface styles in valley_surfaces.gdshader.
    private static int SurfaceStyle(ushort block, Vector3 normal) => block switch
    {
        Block.Grass when normal.Y > 0.5f => 1,
        Block.Dirt or Block.Stone or Block.Sand or Block.Gravel => 2,
        Block.Planks or Block.Brace or Block.HalfTimber or Block.RailX or Block.RailZ => 3,
        Block.Thatch => 4,
        Block.Log or Block.FallenLog => 5,
        Block.Leaves => 6,
        _ => 0,
    };

    public static Color ColorOf(ushort block) => block switch
    {
        Block.Grass => new Color(0.29f, 0.43f, 0.20f),
        Block.Dirt => new Color(0.48f, 0.34f, 0.22f),
        Block.Stone => new Color(0.5f, 0.5f, 0.52f),
        Block.Sand => new Color(0.75f, 0.66f, 0.49f),
        Block.Water => new Color(0.15f, 0.43f, 0.58f, 0.62f),
        Block.Log or Block.FallenLog => new Color(0.42f, 0.3f, 0.18f),
        Block.Leaves => new Color(0.19f, 0.35f, 0.16f),
        Block.Thatch => new Color(0.82f, 0.68f, 0.34f),
        Block.Planks or Block.HalfTimber or Block.RailX or Block.RailZ => new Color(0.75f, 0.58f, 0.34f),
        Block.Gravel => new Color(0.6f, 0.58f, 0.55f),
        Block.Brace => new Color(0.76f, 0.47f, 0.24f),
        _ => new Color(1, 0, 1),
    };
}
