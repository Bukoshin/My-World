namespace World.Core.Sim;

/// <summary>
/// Item counts per actor (players, NPCs, the village stockpile). Items only move: mining puts a block
/// into an inventory, placing takes it out, transfers move between actors. The only conversion is a
/// recipe (<see cref="Craft"/>). Counts never go negative.
/// </summary>
public sealed class Inventories
{
    private readonly SortedDictionary<int, SortedDictionary<ushort, int>> _items = new();
    private readonly HashSet<int> _dirty = new();

    public int Count(int actor, ushort block) =>
        _items.TryGetValue(actor, out var inv) ? inv.GetValueOrDefault(block) : 0;

    public IReadOnlyDictionary<ushort, int> Of(int actor) =>
        _items.TryGetValue(actor, out var inv) ? inv : new SortedDictionary<ushort, int>();

    public void Add(int actor, ushort block, int n)
    {
        if (n == 0) return;
        if (!_items.TryGetValue(actor, out var inv)) _items[actor] = inv = new();
        var now = inv.GetValueOrDefault(block) + n;
        if (now < 0) throw new InvalidOperationException($"Inventory of {actor} would go negative for block {block}.");
        inv[block] = now;
        _dirty.Add(actor);
    }

    /// <summary>Moves up to n items; returns how many moved.</summary>
    public int Transfer(int from, int to, ushort block, int n)
    {
        var moved = Math.Min(n, Count(from, block));
        if (moved <= 0) return 0;
        Add(from, block, -moved);
        Add(to, block, moved);
        return moved;
    }

    /// <summary>Consumes inputs and produces the output atomically, or does nothing.</summary>
    public bool Craft(int actor, ushort input, int inputCount, ushort output, int outputCount)
    {
        if (Count(actor, input) < inputCount) return false;
        Add(actor, input, -inputCount);
        Add(actor, output, outputCount);
        return true;
    }

    public IEnumerable<(int Actor, ushort Block, int Count)> All()
    {
        foreach (var (actor, inv) in _items)
        foreach (var (block, count) in inv)
            yield return (actor, block, count);
    }

    /// <summary>Actors whose items changed since the last commit.</summary>
    public IEnumerable<int> Dirty => _dirty.Order();

    internal void ClearDirty() => _dirty.Clear();

    internal void Load(int actor, ushort block, int count)
    {
        if (!_items.TryGetValue(actor, out var inv)) _items[actor] = inv = new();
        inv[block] = count;
    }
}
