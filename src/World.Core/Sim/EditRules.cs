using World.Core.Voxel;

namespace World.Core.Sim;

public enum EditError
{
    None, UnknownActor, OutOfWorld, NotMineable, NotPlaceable, OutOfReach, NotEmpty, NoSupport, NoItem, Occupied,
    NoCreature = 10, Wild = 11, NotYours = 12, CreatureAgitated = 13, FeedingCooldown = 14, AlreadyBonded = 15, ProtectedAnimal = 16, HuntCooldown = 17, UnknownRecipe = 18, NoInjury = 19,
    NoTerrainSurface = 20, AlreadyLevel = 21, UnknownCommand = 22, CannotBandage = 23, QuestCompleted = 24,
}

/// <summary>
/// Building rules. Players and NPCs use exactly these, through <see cref="GameWorld.TryMine"/> and
/// <see cref="GameWorld.TryPlace"/>: there is no other way to change a block.
/// </summary>
public static class EditRules
{
    public const int ReachHorizontal = 8;
    public const int ReachVertical = 6;

    public static bool IsPlaceable(ushort b) => b is Block.Stone or Block.Dirt or Block.Grass or Block.Sand or Block.Log or Block.Planks or Block.Gravel or Block.Brace or Block.Thatch or Block.HalfTimber or Block.RailX or Block.RailZ;

    public static bool IsShapeableGround(ushort b) => b is Block.Dirt or Block.Grass or Block.Sand or Block.Gravel;

    public static bool IsMineable(ushort b) => b is not (Block.Air or Block.Water);

    /// <summary>Reach from the actor's feet (x, standY, z) to the block.</summary>
    public static bool InReach(int ax, int standY, int az, BlockPos target)
    {
        long dx = target.X - ax, dz = target.Z - az;
        return dx * dx + dz * dz <= ReachHorizontal * ReachHorizontal && Math.Abs(target.Y - standY) <= ReachVertical;
    }

    /// <summary>A new block must touch a solid block face (no floating blocks).</summary>
    public static (ushort Input, int Used, int Made)? BuildingRecipe(ushort output) => output switch
    {
        Block.Planks => (Block.Log, 1, Village.PlanksPerLog),
        Block.HalfTimber or Block.RailX or Block.RailZ => (Block.Planks, 1, 2),
        Block.Thatch => (Block.Leaves, 2, 1),
        _ => null,
    };

    public static ushort PlacementMaterial(ushort block) => block == Block.Brace ? Block.Log : block;

    public static bool CanSupportPlacement(IBlockReader world, BlockPos p, ushort block) =>
        block == Block.Brace ? Excavation.IsAnchored(world, p) : HasSupport(world, p);

    public static bool HasSupport(IBlockReader world, BlockPos p) =>
        Block.IsSolid(world.GetBlock(p.X + 1, p.Y, p.Z)) || Block.IsSolid(world.GetBlock(p.X - 1, p.Y, p.Z)) ||
        Block.IsSolid(world.GetBlock(p.X, p.Y + 1, p.Z)) || Block.IsSolid(world.GetBlock(p.X, p.Y - 1, p.Z)) ||
        Block.IsSolid(world.GetBlock(p.X, p.Y, p.Z + 1)) || Block.IsSolid(world.GetBlock(p.X, p.Y, p.Z - 1));
}
