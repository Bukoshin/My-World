using World.Core.Voxel;

namespace World.Core.Sim;

public enum EventKind { StructureDamaged, StructureFoundDamaged, StructureRepaired }

/// <summary>
/// Something that happened, with a stable id that never changes (persisted, survives restarts).
/// Immutable; memories and dialog facts refer to it by id (integration contract S4/S5).
/// </summary>
public sealed record WorldEvent(long Id, long Tick, EventKind Kind, int Actor, int Structure, int X, int Y, int Z);

public enum MemoryKind { WitnessedDamage, FoundDamage, WitnessedRepair }

/// <summary>What one NPC knows about an event. Culprit is null if the NPC did not see who did it.</summary>
public sealed record Memory(long EventId, long Tick, MemoryKind Kind, int Structure, int? Culprit, int Importance);

/// <summary>A structure the village keeps intact, e.g. the bridge. Expected blocks come from the generator.</summary>
public sealed record Blueprint(int Id, string Name, IReadOnlyList<(BlockPos Pos, ushort Block)> Blocks);
