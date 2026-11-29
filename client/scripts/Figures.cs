using Godot;
using World.Core.Sim;

namespace UnwrittenRealms.Client;

/// <summary>
/// Placeholder silhouettes for the five peoples, built from primitive meshes so they need no assets:
/// body height and width per people plus one telling feature (cat ears and tail, pointed ears,
/// beard, tusks). The look picks one of four colour sets. Origin at the feet.
/// </summary>
public static class Figures
{
    private static readonly Color[][] Palettes =
    [
        // skin or fur, clothing
        [new Color(0.93f, 0.78f, 0.65f), new Color(0.85f, 0.35f, 0.2f)],
        [new Color(0.72f, 0.53f, 0.38f), new Color(0.25f, 0.45f, 0.75f)],
        [new Color(0.5f, 0.35f, 0.25f), new Color(0.3f, 0.6f, 0.3f)],
        [new Color(0.97f, 0.88f, 0.8f), new Color(0.55f, 0.3f, 0.6f)],
    ];

    public static Node3D Build(People people, byte look)
    {
        var palette = Palettes[look % Palettes.Length];
        var skin = people switch
        {
            People.Orc => palette[0].Lerp(new Color(0.35f, 0.6f, 0.3f), 0.7f),   // green-tinged
            People.Catfolk => palette[0].Lerp(new Color(0.85f, 0.6f, 0.3f), 0.4f), // fur tone
            _ => palette[0],
        };
        var cloth = palette[1];
        var h = Peoples.Height(people);
        var width = people switch { People.Dwarf => 0.36f, People.Orc => 0.4f, People.Elf => 0.24f, _ => 0.3f };
        var head = h * 0.13f;
        var bodyH = h - head * 2f;

        var root = new Node3D { Name = $"Figur_{people}_{look}" };
        Add(root, new CapsuleMesh { Radius = width, Height = bodyH }, new Vector3(0, bodyH / 2, 0), cloth);
        Add(root, new SphereMesh { Radius = head, Height = head * 2 }, new Vector3(0, bodyH + head, 0), skin);
        var top = bodyH + head;
        switch (people)
        {
            case People.Catfolk:
                foreach (var side in new[] { -1f, 1f })
                    Add(root, new PrismMesh { Size = new Vector3(head * 0.8f, head * 1.0f, head * 0.6f) }, new Vector3(side * head * 0.6f, top + head * 1.1f, 0), skin);
                Add(root, new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.05f, Height = h * 0.5f },
                    new Vector3(0, bodyH * 0.45f, width + 0.15f), skin, new Vector3(Mathf.DegToRad(55), 0, 0));
                break;
            case People.Elf:
                foreach (var side in new[] { -1f, 1f })
                    Add(root, new PrismMesh { Size = new Vector3(head * 0.4f, head * 1.5f, head * 0.25f) }, new Vector3(side * head * 1.05f, top + head * 0.3f, 0), skin,
                        new Vector3(0, 0, -side * Mathf.DegToRad(50)));
                break;
            case People.Dwarf:
                Add(root, new BoxMesh { Size = new Vector3(head * 1.4f, head * 1.3f, head * 0.6f) }, new Vector3(0, top - head * 0.9f, -head * 0.7f), new Color(0.45f, 0.3f, 0.2f).Lerp(palette[0], 0.25f * look));
                break;
            case People.Orc:
                foreach (var side in new[] { -1f, 1f })
                    Add(root, new PrismMesh { Size = new Vector3(head * 0.18f, head * 0.45f, head * 0.18f) }, new Vector3(side * head * 0.35f, top - head * 0.35f, -head * 0.85f), new Color(0.95f, 0.93f, 0.85f));
                break;
        }
        return root;
    }

    private static void Add(Node3D root, Mesh mesh, Vector3 at, Color color, Vector3? rotation = null) =>
        root.AddChild(new MeshInstance3D
        {
            Mesh = mesh, Position = at, Rotation = rotation ?? Vector3.Zero,
            MaterialOverride = new StandardMaterial3D { AlbedoColor = color },
        });
}
