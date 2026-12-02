using World.Core.Voxel;

namespace World.Core.Sim;

/// <summary>The starting village of the slice: 24 NPCs west of the bridge, fields and forest on the east bank.</summary>
public static class ValleySetup
{
    public const int FisherId = GameWorld.FirstNpcId + 17;
    public const int StartPlanks = 2;

    private static readonly string[] Names =
    [
        "Anna", "Bernd", "Clara", "Dieter", "Emma", "Friedrich", "Greta", "Hans", "Ida", "Jakob",
        "Karl", "Lene", "Martin", "Nora", "Otto", "Paula", "Quirin", "Rosa", "Sepp", "Theresa",
        "Ulrich", "Vera", "Walter", "Xaver",
    ];

    private static readonly (Job Job, int Count)[] Population =
        [(Job.Farmer, 10), (Job.Woodcutter, 3), (Job.Sawyer, 2), (Job.Builder, 2), (Job.Villager, 7)];

    public static Point VillageCenter(ValleyGenerator g) => new(g.RiverX(ValleyGenerator.BridgeZ) - 80, ValleyGenerator.BridgeZ);

    public static Point StartingPoint(GameWorld world) => Walkable(world, VillageCenter(world.World.Generator));

    /// <summary>Where the fisher lives: on the west bank right next to the bridge, so someone sees what happens there.</summary>
    public static Point FisherHome(ValleyGenerator g) => new(g.BridgeMinX - 3, ValleyGenerator.BridgeZ + 5);

    /// <summary>Derived from the layout, so it needs no persistence.</summary>
    public static Point StockpileSpot(GameWorld w)
    {
        var c = VillageCenter(w.World.Generator);
        return Walkable(w, new Point(c.X + 16, c.Z));
    }

    internal static void Populate(GameWorld w)
    {
        var g = w.World.Generator;
        var rx = g.RiverX(ValleyGenerator.BridgeZ);
        var center = VillageCenter(g);
        w.Inventories.Add(GameWorld.Stockpile, Block.Planks, StartPlanks);
        w.StructureStateOf(GameWorld.BridgeId);

        var id = GameWorld.FirstNpcId;
        var i = 0;
        foreach (var (job, count) in Population)
            for (var k = 0; k < count; k++, i++, id++)
            {
                var home = Walkable(w, new Point(center.X - 16 + i % 6 * 6, center.Z - 16 + i / 6 * 8));
                if (job == Job.Villager && k == 0) home = Walkable(w, FisherHome(g));
                var work = job == Job.Farmer ? Walkable(w, new Point(rx + 28 + k % 5 * 4, ValleyGenerator.BridgeZ + 30 + k / 5 * 6)) : home;
                w.Sim.Npcs.Add(new NpcRecord
                {
                    Id = id, Name = job == Job.Villager && k == 0 ? "Fischer " + Names[i] : Names[i], Job = job,
                    People = Peoples.All[i % Peoples.All.Length],
                    X = home.X, Z = home.Z, Home = home, Work = work,
                    Phase = Phase.Rest, Timer = 1 + i * 3, // staggered start
                });
            }
    }

    /// <summary>Nearest walkable column (spiral search), so layout points never end up in water or a tree.</summary>
    public static Point Walkable(GameWorld w, Point p)
    {
        for (var r = 0; r < 16; r++)
        for (var dz = -r; dz <= r; dz++)
        for (var dx = -r; dx <= r; dx++)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
            var q = new Point(p.X + dx, p.Z + dz);
            if (w.Nav.IsWalkable(q)) return q;
        }
        throw new InvalidOperationException($"No walkable ground near {p}.");
    }
}
