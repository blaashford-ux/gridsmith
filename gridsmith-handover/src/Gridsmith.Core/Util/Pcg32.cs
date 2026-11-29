namespace Gridsmith.Core.Util;

/// <summary>PCG32 (XSH-RR). The only random source in Gridsmith: same seed, same sequence, on any machine.</summary>
public sealed class Pcg32
{
    private ulong _state;
    private readonly ulong _inc;
    private const ulong Mult = 6364136223846793005UL;

    public Pcg32(ulong seed, ulong stream = 54)
    {
        _state = 0;
        _inc = (stream << 1) | 1UL;
        NextUInt();
        _state += seed;
        NextUInt();
    }

    public uint NextUInt()
    {
        ulong old = _state;
        _state = unchecked(old * Mult + _inc);
        uint xorshifted = (uint)(((old >> 18) ^ old) >> 27);
        int rot = (int)(old >> 59);
        return (xorshifted >> rot) | (xorshifted << ((-rot) & 31));
    }

    /// <summary>Unbiased integer in [0, bound).</summary>
    public uint NextBelow(uint bound)
    {
        if (bound == 0) throw new ArgumentOutOfRangeException(nameof(bound), "bound must be at least 1");
        uint threshold = unchecked((uint)(-(int)bound)) % bound;
        while (true)
        {
            uint r = NextUInt();
            if (r >= threshold) return r % bound;
        }
    }

    /// <summary>Integer in [min, maxInclusive].</summary>
    public int NextInt(int min, int maxInclusive)
    {
        if (maxInclusive < min) throw new ArgumentOutOfRangeException(nameof(maxInclusive));
        return min + (int)NextBelow((uint)(maxInclusive - min + 1));
    }

    /// <summary>Double in [0,1) with 32 bits of resolution.</summary>
    public double NextDouble() => NextUInt() / 4294967296.0;

    public bool Chance(double p) => NextDouble() < p;

    /// <summary>Derive a child generator from this one without sharing state.</summary>
    public Pcg32 Fork() => new(((ulong)NextUInt() << 32) | NextUInt(), NextUInt());
}
