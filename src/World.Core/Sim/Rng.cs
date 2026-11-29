namespace World.Core.Sim;

/// <summary>SplitMix64 with explicit state, so the random sequence is persisted and continues identically after a restart.</summary>
public static class Rng
{
    public static int Next(ref ulong state, int maxExclusive)
    {
        unchecked
        {
            state += 0x9E3779B97F4A7C15ul;
            var z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9ul;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBul;
            z ^= z >> 31;
            return (int)(z % (ulong)maxExclusive);
        }
    }
}
