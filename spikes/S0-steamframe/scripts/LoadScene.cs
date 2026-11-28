using Godot;

namespace S0SteamFrame;

/// <summary>
/// Simple, adjustable render load: a grid of cubes drawn with one MultiMesh.
/// Not a voxel renderer. It only gives S0 a reproducible, non-empty scene.
/// </summary>
public partial class LoadScene : Node3D
{
    /// <summary>Called by Bootstrap after the arguments are parsed (children are ready before parents).</summary>
    public void Build(int cubeCount)
    {
        var side = (int)Mathf.Ceil(Mathf.Sqrt(cubeCount));
        var multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new BoxMesh { Size = new Vector3(0.9f, 0.9f, 0.9f) },
            InstanceCount = cubeCount,
        };

        for (var i = 0; i < cubeCount; i++)
        {
            var x = i % side - side / 2;
            var z = i / side - side / 2;
            var y = Mathf.Sin(x * 0.3f) + Mathf.Cos(z * 0.3f);
            multimesh.SetInstanceTransform(i, new Transform3D(Basis.Identity, new Vector3(x, y, z)));
        }

        AddChild(new MultiMeshInstance3D { Multimesh = multimesh });
    }
}
