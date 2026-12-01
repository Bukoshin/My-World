namespace World.Core.Voxel;

/// <summary>Block type ids. 0 is always air. Content will move to data files (data/) later.</summary>
public static class Block
{
    public const ushort Air = 0;
    public const ushort Stone = 1;
    public const ushort Dirt = 2;
    public const ushort Grass = 3;
    public const ushort Sand = 4;
    public const ushort Water = 5;
    public const ushort Log = 6;
    public const ushort Leaves = 7;
    public const ushort Planks = 8;
    public const ushort Gravel = 9;
    public const ushort Brace = 10;
    public const ushort FallenLog = 11;
    public const ushort Thatch = 12;
    public const ushort HalfTimber = 13;
    public const ushort RailX = 14;
    public const ushort RailZ = 15;

    // Items: inventory only, never placed, never in a chunk.
    public const ushort Egg = 200;
    public const ushort Wool = 201;
    public const ushort WolfPelt = 202;
    public const ushort DeerHide = 203;
    public const ushort CrawlerShell = 204;
    public const ushort RootShard = 205;
    public const ushort Bandage = 206;
    public const ushort LeatherVest = 207;
    public const ushort BoarHide = 208;
    public const ushort HareFur = 209;

    public static bool IsTerrain(ushort b) => b is Stone or Dirt or Grass or Sand or Gravel;

    /// <summary>Hides the faces of its neighbours (water does not, so the river bed stays visible).</summary>
    public static bool IsOpaque(ushort b) => b is not (Air or Water);

    /// <summary>Something one can stand on or attach a block to.</summary>
    public static System.Numerics.Vector3 ShapeSize(ushort block) => block switch
    {
        HalfTimber => new(0.5f, 0.5f, 0.5f),
        RailX => new(1f, 0.5f, 0.5f),
        RailZ => new(0.5f, 0.5f, 1f),
        _ => System.Numerics.Vector3.One,
    };

    public static bool IsHalfTimber(ushort b) => b is HalfTimber or RailX or RailZ;

    public static bool IsSolid(ushort b) => b is not (Air or Water or Leaves);

    public static string Name(ushort b) => b switch
    {
        Air => "Luft", Stone => "Stein", Dirt => "Erde", Grass => "Gras", Sand => "Sand", Water => "Wasser",
        Log => "Stamm", Leaves => "Laub", Planks => "Bretter", Gravel => "Kies", Brace => "Stütze", FallenLog => "Liegender Stamm",
        HalfTimber => "Halbblock (Holz)", RailX => "Zaunriegel Ost–West", RailZ => "Zaunriegel Nord–Süd",
        Thatch => "Strohdach", Egg => "Ei", Wool => "Wolle", WolfPelt => "Wolfspelz", DeerHide => "Rehfell", CrawlerShell => "Krabblerpanzer", RootShard => "Wurzelherz", Bandage => "Verband", LeatherVest => "Lederwams", BoarHide => "Wildschweinhaut", HareFur => "Hasenfell", _ => $"Block {b}",
    };
}

public readonly record struct Point(int X, int Z)
{
    public int Manhattan(Point o) => Math.Abs(X - o.X) + Math.Abs(Z - o.Z);
    public int Chebyshev(Point o) => Math.Max(Math.Abs(X - o.X), Math.Abs(Z - o.Z));
}

public readonly record struct BlockPos(int X, int Y, int Z)
{
    public Point Column => new(X, Z);
}

/// <summary>Read access to blocks: the server world and the client's chunk cache both provide it. Unknown space reads as air.</summary>
public interface IBlockReader
{
    ushort GetBlock(int x, int y, int z);
}
