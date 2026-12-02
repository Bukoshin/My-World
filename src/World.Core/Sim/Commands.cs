namespace World.Core.Sim;

public enum CommandKind
{
    Mine = 0,
    Place = 1,
    Interact = 2, // X is the creature ID.
    HerdAnimal = 3, // X is the creature ID.
    HuntAnimal = 4, // X is the creature ID.
    Craft = 5, // Block is the requested recipe output.
    UseBandage = 6,
    ToggleArmor = 7,
    BridgeDayDelivery = 8, // X is the fisher's NPC ID.
    LowerGround = 10,
    RaiseGround = 11,
    LevelGround = 12,
    LowerArea = 13,
    RaiseArea = 14,
    LevelArea = 15,
}

/// <summary>A player edit or interaction. Ids increase per player; the network client keeps unacked commands and resends them.</summary>
public readonly record struct Command(int Player, int Id, CommandKind Kind, int X, int Y, int Z, ushort Block = 0);

public readonly record struct CommandResult(bool Applied, bool Duplicate, bool Expired = false, bool Invalid = false, EditError Error = EditError.None);

public readonly record struct CommandRecord(int Player, int Id, CommandResult Result);

/// <summary>
/// Idempotency journal (from S2). Results are kept per player for the last <see cref="Window"/> ids and
/// committed in the same transaction as their effects. Acks are only released by a successful commit,
/// also for duplicates and invalid commands, so nothing is confirmed that is not durable.
/// </summary>
public sealed class CommandLog
{
    public const int Window = 256;

    private readonly SortedDictionary<int, SortedDictionary<int, CommandResult>> _log = new();
    private readonly List<CommandRecord> _new = new();
    private readonly List<CommandRecord> _pendingAcks = new();

    public int LastId(int player) => _log.TryGetValue(player, out var l) && l.Count > 0 ? l.Keys.Last() : 0;

    /// <summary>Processed since the last commit, to be written by it.</summary>
    public IReadOnlyList<CommandRecord> New => _new;

    internal CommandResult Process(Command c, Func<Command, EditError> apply)
    {
        CommandResult result;
        if (c.Id <= 0 || c.Player <= 0)
            result = new CommandResult(false, false, Invalid: true); // never logged, never changes state
        else if (c.Id <= LastId(c.Player))
            result = _log[c.Player].TryGetValue(c.Id, out var old)
                ? old with { Duplicate = true }
                : new CommandResult(false, true, Expired: true); // outside the window: client must resync
        else
        {
            var error = apply(c);
            result = new CommandResult(error == EditError.None, false, Error: error);
            if (!_log.TryGetValue(c.Player, out var l)) _log[c.Player] = l = new();
            l[c.Id] = result;
            while (l.Count > Window) l.Remove(l.Keys.First());
            _new.Add(new CommandRecord(c.Player, c.Id, result));
        }
        _pendingAcks.Add(new CommandRecord(c.Player, c.Id, result));
        return result;
    }

    public IEnumerable<CommandRecord> All()
    {
        foreach (var (player, l) in _log)
        foreach (var (id, r) in l)
            yield return new CommandRecord(player, id, r);
    }

    /// <summary>Called after a successful commit. Returns the commands that may now be acked.</summary>
    internal IReadOnlyList<CommandRecord> Committed()
    {
        var acks = _pendingAcks.ToList();
        _pendingAcks.Clear();
        _new.Clear();
        return acks;
    }

    internal void Load(CommandRecord r)
    {
        if (!_log.TryGetValue(r.Player, out var l)) _log[r.Player] = l = new();
        l[r.Id] = r.Result;
    }
}
