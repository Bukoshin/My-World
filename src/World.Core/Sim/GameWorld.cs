using World.Core.Nav;
using World.Core.Voxel;

namespace World.Core.Sim;

/// <summary>
/// The authoritative game state of the valley and its only mutation entry points.
/// Single threaded: the server calls <see cref="Apply"/> for player commands and <see cref="Step"/>
/// for the simulation; nothing else changes state. Deterministic: the same committed state and the
/// same inputs give the same result on every machine.
/// </summary>
public sealed class GameWorld
{
    /// <summary>Actor id of the village stockpile (an inventory without a body).</summary>
    public const int Stockpile = 0;
    /// <summary>Player ids are 1..999, NPC ids start here.</summary>
    public const int FirstNpcId = 1000;
    public const int PerceptionRadius = 24;
    public const int DiscoveryRadius = 6;
    public const int NavWindow = 384;
    public const int BridgeId = 1;

    private readonly Dictionary<BlockPos, (int Structure, ushort Block)> _blueprintIndex = new();
    private readonly List<WorldEvent> _newEvents = new();
    private readonly HashSet<Point> _treeRoots;

    internal GameWorld(VoxelWorld world, SimState sim, Inventories inventories, CommandLog commands, List<WorldEvent> events)
    {
        World = world;
        _treeRoots = world.Generator.Trees().ToHashSet();
        Sim = sim;
        Inventories = inventories;
        Commands = commands;
        Events = events;
        var rx = world.Generator.RiverX(ValleyGenerator.BridgeZ);
        Nav = new NavGrid(world, rx - 200, 384, NavWindow);
        Paths = new Pathfinder(Nav);
        Blueprints = [new Blueprint(BridgeId, "Brücke", world.Generator.BridgeBlocks().Select(p => (p, Block.Planks)).ToList())];
        foreach (var bp in Blueprints)
        foreach (var (pos, block) in bp.Blocks)
            _blueprintIndex[pos] = (bp.Id, block);
        Village = new Village(this);
        Village.StockpileSpot = ValleySetup.StockpileSpot(this);
        Creatures.EnsureSeeded(this); // new worlds, and saves from before the animals existed
    }

    public VoxelWorld World { get; }
    public SimState Sim { get; }
    public Inventories Inventories { get; }
    public CommandLog Commands { get; }
    public List<WorldEvent> Events { get; }
    public NavGrid Nav { get; }
    public Pathfinder Paths { get; }
    public IReadOnlyList<Blueprint> Blueprints { get; }
    public Village Village { get; }
    public int Seed => World.Generator.Seed;
    public long Tick => Sim.Tick;

    /// <summary>Raised after every applied block change (actor, position, old block, new block). The network layer sends deltas from this.</summary>
    public event Action<int, BlockPos, ushort, ushort>? BlockChanged;
    public event Action<BlockPos, Point, IReadOnlyList<BlockPos>>? TreeFelled;

    /// <summary>Events created since the last commit, to be written by it.</summary>
    public IReadOnlyList<WorldEvent> NewEvents => _newEvents;

    /// <summary>A fresh valley with its village.</summary>
    public static GameWorld CreateNew(int seed)
    {
        var world = new VoxelWorld(new ValleyGenerator(seed));
        var sim = new SimState { RngState = (ulong)seed * 0x9E3779B97F4A7C15ul + 1 };
        var game = new GameWorld(world, sim, new Inventories(), new CommandLog(), new List<WorldEvent>());
        VillageBuildings.Seed(game);
        VillageBuildings.SeedFordStation(game);
        AnimalPen.Seed(game);
        AnimalPen.SeedShelter(game);
        CrawlerCave.Seed(game);
        CrawlerCave.SeedCreature(game);
        RootStag.Seed(game);
        Creatures.SeedFieldWildlife(game);
        ValleySetup.Populate(game);
        return game;
    }

    public NpcRecord? Npc(int id) => Sim.Npcs.FirstOrDefault(n => n.Id == id);
    public PlayerState? Player(int id) => Sim.Players.FirstOrDefault(p => p.Id == id);

    public string ActorName(int id) =>
        id == Stockpile ? "Dorflager" : Player(id)?.Name ?? Npc(id)?.Name ?? $"#{id}";

    /// <summary>
    /// Adds a player, or moves a known one. People and look are only taken for a new player: a
    /// saved choice stays, whatever a later login sends. An invalid choice is never stored.
    /// </summary>
    public PlayerState AddPlayer(int id, string name, Point at, People people = People.Human, byte look = 0)
    {
        if (id <= 0 || id >= FirstNpcId) throw new ArgumentOutOfRangeException(nameof(id));
        var p = Player(id);
        if (p == null && !Peoples.IsValid((byte)people, look)) throw new ArgumentOutOfRangeException(nameof(people));
        if (p == null) Sim.Players.Add(p = new PlayerState { Id = id, Name = name, People = people, Look = look });
        (p.X, p.Z, p.FeetY) = (at.X, at.Z, StandHeight(at));
        Sim.Players.Sort((a, b) => a.Id.CompareTo(b.Id));
        return p;
    }

    /// <summary>Server-validated position (the network layer limits speed, see S3 MoveTo).</summary>
    public void MovePlayer(int id, Point to)
    {
        var p = Player(id) ?? throw new InvalidOperationException($"Unknown player {id}.");
        (p.X, p.Z, p.FeetY) = (to.X, to.Z, StandHeight(to));
    }

    public int PlayerHeight(PlayerState player) => player.FeetY ?? StandHeight(new Point(player.X, player.Z));

    public bool TryStepPlayer(int id, Point to, bool lowProfile = false)
    {
        var player = Player(id) ?? throw new InvalidOperationException($"Unknown player {id}.");
        var fromY = PlayerHeight(player);
        if (player.X == to.X && player.Z == to.Z)
            return lowProfile || Walkability.CanStandAt(World, to.X, fromY, to.Z);
        var toY = fromY == Walkability.NoGround
            ? StandHeight(to)
            : Walkability.StepHeight(World, to.X, to.Z, fromY, lowProfile);
        if (toY == Walkability.NoGround) return false;
        (player.X, player.Z, player.FeetY) = (to.X, to.Z, toY);
        return true;
    }

    /// <summary>Idempotent player command entry (ids per player, see <see cref="CommandLog"/>).</summary>
    public CommandResult Apply(Command c) => Commands.Process(c, ApplyEdit);

    private EditError ApplyEdit(Command command)
    {
        if (Player(command.Player) == null) return EditError.UnknownActor;
        var target = new BlockPos(command.X, command.Y, command.Z);
        return command.Kind switch
        {
            CommandKind.Mine => TryMine(command.Player, target),
            CommandKind.Place => TryPlace(command.Player, target, command.Block),
            CommandKind.Interact => Creatures.Interact(this, command.Player, command.X),
            CommandKind.BridgeDayDelivery => DeliverBridgeDay(Player(command.Player)!, command.X),
            CommandKind.ToggleArmor => ToggleArmor(Player(command.Player)!),
            CommandKind.UseBandage => UseBandage(Player(command.Player)!),
            CommandKind.Craft => Craft(command.Player, command.Block),
            CommandKind.HuntAnimal => Creatures.Hunt(this, command.Player, command.X),
            CommandKind.HerdAnimal => Creatures.Herd(this, command.Player, command.X),
            CommandKind.LowerGround or CommandKind.RaiseGround or CommandKind.LevelGround => ShapeGround(command, target.Column),
            CommandKind.LowerArea => ShapeArea(command with { Kind = CommandKind.LowerGround }, target.Column),
            CommandKind.RaiseArea => ShapeArea(command with { Kind = CommandKind.RaiseGround }, target.Column),
            CommandKind.LevelArea => ShapeArea(command with { Kind = CommandKind.LevelGround }, target.Column),
            _ => EditError.UnknownCommand,
        };
    }

    private EditError Craft(int player, ushort output)
    {
        var recipe = output switch
        {
            Block.Planks => (Input: Block.Log, Used: 1, Made: Village.PlanksPerLog),
            Block.LeatherVest when Inventories.Count(player, Block.DeerHide) >= 2 => (Input: Block.DeerHide, Used: 2, Made: 1),
            Block.LeatherVest when Inventories.Count(player, Block.BoarHide) >= 1 => (Input: Block.BoarHide, Used: 1, Made: 1),
            Block.LeatherVest when Inventories.Count(player, Block.HareFur) >= 3 => (Input: Block.HareFur, Used: 3, Made: 1),
            Block.LeatherVest => (Input: Block.WolfPelt, Used: 1, Made: 1),
            Block.Bandage => (Input: Block.Wool, Used: 1, Made: 1),
            Block.HalfTimber or Block.RailX or Block.RailZ => (Input: Block.Planks, Used: 1, Made: 2),
            Block.Thatch => (Input: Block.Leaves, Used: 2, Made: 1),
            _ => (Input: Block.Air, Used: 0, Made: 0),
        };
        if (recipe.Input == Block.Air) return EditError.UnknownRecipe;
        return Inventories.Craft(player, recipe.Input, recipe.Used, output, recipe.Made)
            ? EditError.None : EditError.NoItem;
    }

    private EditError DeliverBridgeDay(PlayerState player, int npcId)
    {
        if (npcId != ValleySetup.FisherId || Npc(npcId) is not { } fisher ||
            fisher.Pos.Chebyshev(new Point(player.X, player.Z)) > 3 ||
            Math.Abs((long)PlayerHeight(player) - StandHeight(fisher.Pos)) > 2)
            return EditError.OutOfReach;
        if (player.BridgeDayCompleted) return EditError.QuestCompleted;
        if (Inventories.Count(player.Id, Block.Planks) < Village.PlanksPerLog) return EditError.NoItem;

        Inventories.Transfer(player.Id, Stockpile, Block.Planks, Village.PlanksPerLog);
        Inventories.Add(player.Id, Block.Bandage, 1);
        player.BridgeDayCompleted = true;
        return EditError.None;
    }

    private EditError ToggleArmor(PlayerState player)
    {
        if (!player.ArmorEquipped && Inventories.Count(player.Id, Block.LeatherVest) == 0) return EditError.NoItem;
        player.ArmorEquipped = !player.ArmorEquipped;
        return EditError.None;
    }

    private EditError UseBandage(PlayerState player)
    {
        if (player.Health >= 100) return EditError.NoInjury;
        if (player.Health == 0 || Tick < player.NextBandageTick) return EditError.CannotBandage;
        if (Inventories.Count(player.Id, Block.Bandage) == 0) return EditError.NoItem;
        Inventories.Add(player.Id, Block.Bandage, -1);
        player.Health = Math.Min(100, player.Health + 35);
        player.NextBandageTick = Tick + 6;
        return EditError.None;
    }

    private static readonly Point[] BrushNeighbors = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];

    private EditError ShapeArea(Command command, Point center)
    {
        if (!VoxelWorld.InBounds(center.X, command.Y, center.Z)) return EditError.OutOfWorld;
        var reference = SurfaceTop(center);
        var centralEdit = ShapeGround(command, center);
        if (centralEdit is not (EditError.None or EditError.AlreadyLevel)) return centralEdit;

        var result = centralEdit;
        foreach (var offset in BrushNeighbors)
        {
            var neighbor = new Point(center.X + offset.X, center.Z + offset.Z);
            if (!VoxelWorld.InBounds(neighbor.X, command.Y, neighbor.Z)) continue;
            var top = SurfaceTop(neighbor);
            // Lower ridges and fill depressions without deepening lower shoulders or raising higher ones.
            if (command.Kind == CommandKind.LowerGround && top.Y < reference.Y ||
                command.Kind == CommandKind.RaiseGround && top.Y > reference.Y) continue;
            if (ShapeGround(command, neighbor) == EditError.None) result = EditError.None;
        }
        return result;
    }

    private BlockPos SurfaceTop(Point column)
    {
        var top = new BlockPos(column.X, VoxelWorld.SizeY - 1, column.Z);
        while (top.Y >= 0 && World.GetBlock(top) == Block.Air) top = top with { Y = top.Y - 1 };
        return top;
    }

    private EditError ShapeGround(Command command, Point column)
    {
        if (!VoxelWorld.InBounds(column.X, command.Y, column.Z)) return EditError.OutOfWorld;
        if (!TryGetFeet(command.Player, out var feet)) return EditError.UnknownActor;
        if (!EditRules.InReach(feet.X, feet.Y, feet.Z, new BlockPos(column.X, feet.Y, column.Z)))
            return EditError.OutOfReach;

        var top = SurfaceTop(column);
        var surface = World.GetBlock(top);
        if (!EditRules.IsShapeableGround(surface)) return EditError.NoTerrainSurface;

        if (command.Kind == CommandKind.LevelGround)
        {
            if (!EditRules.InReach(feet.X, feet.Y, feet.Z, top with { Y = command.Y })) return EditError.OutOfReach;
            if (top.Y == command.Y) return EditError.AlreadyLevel;
        }
        if (command.Kind == CommandKind.LowerGround || command.Kind == CommandKind.LevelGround && top.Y > command.Y)
            return TryMine(command.Player, top);

        var fill = command.Block == Block.Air ? surface : command.Block;
        if (!EditRules.IsShapeableGround(fill)) return EditError.NotPlaceable;
        return TryPlace(command.Player, top with { Y = top.Y + 1 }, fill);
    }

    public void Step(IReadOnlySet<int>? activePlayers = null)
    {
        Sim.Tick++;
        CrawlerCave.RecoverPlayers(this, activePlayers);
        SettlementDefense.Step(this, activePlayers);
        Village.Tick();
        DiscoverDamage();
        Village.Plan();
        VillagePopulation.Step(this);
        Creatures.Step(this, activePlayers);
        WildlifePopulation.Step(this);
        LivestockPopulation.Step(this);
    }

    // ---- Edits: the only two ways a block changes. ----

    public EditError TryMine(int actor, BlockPos p)
    {
        if (!TryGetFeet(actor, out var feet)) return EditError.UnknownActor;
        if (!VoxelWorld.InBounds(p.X, p.Y, p.Z)) return EditError.OutOfWorld;
        var block = World.GetBlock(p);
        if (!EditRules.IsMineable(block)) return EditError.NotMineable;
        if (!EditRules.InReach(feet.X, feet.Y, feet.Z, p)) return EditError.OutOfReach;
        var exceptPlayer = actor < FirstNpcId ? actor : 0;
        if (AnyActor(a => a.X == p.X && a.Z == p.Z && a.Y - 1 == p.Y, exceptPlayer)) return EditError.Occupied;
        if (block == Block.Log && _treeRoots.Contains(p.Column) &&
            p.Y == World.Generator.SurfaceHeight(p.X, p.Z) + 1 &&
            Sim.FelledTrees.All(t => t.Trunk != p.Column))
            return FellTree(actor, feet, p);

        World.SetBlock(p.X, p.Y, p.Z, Block.Air);
        Inventories.Add(actor, block is Block.Brace or Block.FallenLog ? Block.Log : block, 1);
        AfterEdit(actor, p, block, Block.Air);
        if (block == Block.Brace || (Block.IsTerrain(block) &&
            World.Generator.SurfaceHeight(p.X, p.Z) - p.Y >= Excavation.MinimumDepth - 1))
            CollapseNear(actor, p);
        SettlePlayers(p.Column);
        return EditError.None;
    }

    private EditError FellTree(int actor, BlockPos feet, BlockPos root)
    {
        var standing = World.Generator.TreeBlocks(root.Column).Where(b => World.GetBlock(b.Pos) == b.Block).ToList();
        var count = standing.Count(b => b.Block == Block.Log);
        var dx = root.X - feet.X;
        var dz = root.Z - feet.Z;
        var preferred = Math.Abs(dx) >= Math.Abs(dz)
            ? new Point(dx >= 0 ? 1 : -1, 0)
            : new Point(0, dz >= 0 ? 1 : -1);
        Point[] directions = [preferred, new(-preferred.Z, preferred.X), new(preferred.Z, -preferred.X), new(-preferred.X, -preferred.Z)];
        foreach (var direction in directions)
        {
            var landing = new List<BlockPos>(count);
            var lastHeight = root.Y;
            for (var i = 1; i <= count; i++)
            {
                var column = new Point(root.X + direction.X * i, root.Z + direction.Z * i);
                var height = StandHeight(column);
                if (height == Walkability.NoGround || Math.Abs(height - lastHeight) > 1 ||
                    !VoxelWorld.InBounds(column.X, height, column.Z)) break;
                var p = new BlockPos(column.X, height, column.Z);
                if (World.GetBlock(p) != Block.Air ||
                    AnyActor(a => a.Column == column && (a.Y == height || a.Y + 1 == height))) break;
                landing.Add(p);
                lastHeight = height;
            }
            if (landing.Count != count) continue;

            foreach (var (pos, block) in standing)
            {
                World.SetBlock(pos.X, pos.Y, pos.Z, Block.Air);
                AfterEdit(actor, pos, block, Block.Air);
            }
            foreach (var pos in landing)
            {
                World.SetBlock(pos.X, pos.Y, pos.Z, Block.FallenLog);
                AfterEdit(actor, pos, Block.Air, Block.FallenLog);
            }
            Sim.FelledTrees.Add(new FelledTree { Trunk = root.Column, Segments = landing });
            TreeFelled?.Invoke(root, direction, landing);
            return EditError.None;
        }
        return EditError.NoSupport;
    }

    public EditError TryPlace(int actor, BlockPos p, ushort block)
    {
        if (!TryGetFeet(actor, out var feet)) return EditError.UnknownActor;
        if (!VoxelWorld.InBounds(p.X, p.Y, p.Z)) return EditError.OutOfWorld;
        if (!EditRules.IsPlaceable(block)) return EditError.NotPlaceable;
        var material = block == Block.Brace ? Block.Log : block;
        if (Inventories.Count(actor, material) <= 0) return EditError.NoItem;
        if (World.GetBlock(p) != Block.Air) return EditError.NotEmpty;
        if (!EditRules.InReach(feet.X, feet.Y, feet.Z, p)) return EditError.OutOfReach;
        if (block == Block.Brace ? !Excavation.IsAnchored(World, p) : !EditRules.HasSupport(World, p))
            return EditError.NoSupport;
        if (AnyActor(a => a.X == p.X && a.Z == p.Z && (p.Y == a.Y || p.Y == a.Y + 1))) return EditError.Occupied;
        World.SetBlock(p.X, p.Y, p.Z, block);
        Inventories.Add(actor, material, -1);
        AfterEdit(actor, p, Block.Air, block);
        SettlePlayers(p.Column);
        return EditError.None;
    }

    private void CollapseNear(int actor, BlockPos edit)
    {
        foreach (var opening in Excavation.NearbyOpenings(edit))
        {
            if (Excavation.FindLooseMaterial(World, opening) is not { } source) continue;
            if (AnyActor(a => a.Column == opening.Column && (opening.Y == a.Y || opening.Y == a.Y + 1)
                || a.Column == source.Column && source.Y == a.Y - 1)) continue;

            var material = World.GetBlock(source);
            World.SetBlock(source.X, source.Y, source.Z, Block.Air);
            World.SetBlock(opening.X, opening.Y, opening.Z, material);
            AfterEdit(actor, source, material, Block.Air);
            AfterEdit(actor, opening, Block.Air, material);
            SettlePlayers(source.Column);
            if (opening.Column != edit.Column) SettlePlayers(opening.Column);
        }
    }

    private void SettlePlayers(Point column)
    {
        foreach (var player in Sim.Players)
        {
            if (player.X != column.X || player.Z != column.Z) continue;
            var fromY = PlayerHeight(player);
            if (fromY == Walkability.NoGround) continue;
            var settled = Walkability.SettleHeight(World, column.X, column.Z, fromY);
            if (settled == Walkability.NoGround)
                settled = Walkability.SettleHeight(World, column.X, column.Z, fromY, lowProfile: true);
            if (settled != Walkability.NoGround) player.FeetY = settled;
        }
    }

    internal void AfterEdit(int actor, BlockPos p, ushort before, ushort after)
    {
        if (actor > Stockpile && actor < FirstNpcId && after == Block.Air && Block.IsTerrain(before))
            CrawlerCave.HearExcavation(this, p);
        Nav.UpdateColumn(p.Column);
        foreach (var npc in Sim.Npcs)
        {
            if (npc.Path == null) continue;
            for (var i = npc.PathIndex; i < npc.Path.Count; i++)
                if (npc.Path[i] == p.Column) { npc.Path = null; break; } // replan to the same goal
        }

        if (_blueprintIndex.TryGetValue(p, out var bp))
        {
            var state = StructureStateOf(bp.Structure);
            if (before == bp.Block && after != bp.Block)
            {
                state.Damaged = true;
                var e = AddEvent(EventKind.StructureDamaged, actor, bp.Structure, p);
                foreach (var npc in NpcsNear(p.Column, PerceptionRadius))
                    if (!KnowsOpenDamage(npc, bp.Structure, actor))
                        npc.Memories.Add(new Memory(e.Id, e.Tick, MemoryKind.WitnessedDamage, bp.Structure, actor, 8));
            }
            else if (after == bp.Block && state.Damaged && MissingBlocks(bp.Structure).Count == 0)
            {
                state.Damaged = false;
                state.LastRepairedTick = Sim.Tick;
                var e = AddEvent(EventKind.StructureRepaired, actor, bp.Structure, p);
                foreach (var npc in NpcsNear(p.Column, PerceptionRadius))
                    npc.Memories.Add(new Memory(e.Id, e.Tick, MemoryKind.WitnessedRepair, bp.Structure, actor, 3));
            }
        }

        BlockChanged?.Invoke(actor, p, before, after);
    }

    // ---- Structures and knowledge. ----

    public StructureState StructureStateOf(int id)
    {
        var s = Sim.Structures.FirstOrDefault(x => x.Id == id);
        if (s == null) Sim.Structures.Add(s = new StructureState { Id = id });
        return s;
    }

    public Blueprint BlueprintOf(int id) => Blueprints.First(b => b.Id == id);

    public List<(BlockPos Pos, ushort Block)> MissingBlocks(int structure) =>
        BlueprintOf(structure).Blocks.Where(b => World.GetBlock(b.Pos) != b.Block).ToList();

    /// <summary>Does the NPC know that the structure is damaged now (a memory newer than the last repair)? With culprit: by that actor.</summary>
    public bool KnowsOpenDamage(NpcRecord npc, int structure, int? culprit = null)
    {
        var since = StructureStateOf(structure).LastRepairedTick;
        return npc.Memories.Any(m => m.Structure == structure && m.Tick > since &&
                                     m.Kind is MemoryKind.WitnessedDamage or MemoryKind.FoundDamage &&
                                     (culprit == null || m.Culprit == culprit));
    }

    /// <summary>NPCs passing a damaged structure notice it, without knowing who did it.</summary>
    private void DiscoverDamage()
    {
        foreach (var state in Sim.Structures)
        {
            if (!state.Damaged) continue;
            var missing = MissingBlocks(state.Id);
            foreach (var npc in Sim.Npcs)
            {
                if (KnowsOpenDamage(npc, state.Id)) continue;
                var near = missing.FirstOrDefault(m => m.Pos.Column.Manhattan(npc.Pos) <= DiscoveryRadius);
                if (near == default) continue;
                var e = AddEvent(EventKind.StructureFoundDamaged, npc.Id, state.Id, near.Pos);
                npc.Memories.Add(new Memory(e.Id, e.Tick, MemoryKind.FoundDamage, state.Id, null, 5));
            }
        }
    }

    private WorldEvent AddEvent(EventKind kind, int actor, int structure, BlockPos p)
    {
        var e = new WorldEvent(Sim.NextEventId++, Sim.Tick, kind, actor, structure, p.X, p.Y, p.Z);
        Events.Add(e);
        _newEvents.Add(e);
        return e;
    }

    private IEnumerable<NpcRecord> NpcsNear(Point p, int radius) =>
        Sim.Npcs.Where(n => (long)(n.X - p.X) * (n.X - p.X) + (long)(n.Z - p.Z) * (n.Z - p.Z) <= (long)radius * radius);

    // ---- Actors. ----

    public int StandHeight(Point p) =>
        Nav.Contains(p) ? Nav.StandHeight(p) : Walkability.StandHeight(World, p.X, p.Z);

    private bool TryGetFeet(int actor, out BlockPos feet)
    {
        feet = default;
        Point? at = actor < FirstNpcId ? Player(actor) is { } pl ? new Point(pl.X, pl.Z) : null : Npc(actor)?.Pos;
        if (at is not { } a) return false;
        var y = actor < FirstNpcId ? PlayerHeight(Player(actor)!) : StandHeight(a);
        if (y == Walkability.NoGround) return false;
        feet = new BlockPos(a.X, y, a.Z);
        return true;
    }

    private bool AnyActor(Func<BlockPos, bool> test, int exceptPlayer = 0)
    {
        foreach (var p in Sim.Players)
            if (p.Id != exceptPlayer && TryGetFeet(p.Id, out var f) && test(f)) return true;
        foreach (var n in Sim.Npcs)
            if (StandHeight(n.Pos) is var y && y != Walkability.NoGround && test(new BlockPos(n.X, y, n.Z))) return true;
        return false;
    }

    // ---- Commit bookkeeping (called by the store after a successful transaction). ----

    internal IReadOnlyList<CommandRecord> MarkCommitted()
    {
        World.ClearDirty();
        Inventories.ClearDirty();
        _newEvents.Clear();
        return Commands.Committed();
    }
}
