namespace Dracokith.Core.Rng;

/// <summary>
/// Fast, stateless-overhead deterministic 64-bit SplitMix64 PRNG with explicit
/// serializable state for save snapshots and exact replay determinism.
/// </summary>
public sealed class SplitMix64Rng : IDeterministicRng
{
    /// <summary>
    /// Default non-zero golden-ratio seed used when no explicit seed is supplied.
    /// </summary>
    public const ulong DefaultSeed = 0x9E3779B97F4A7C15UL;

    private const double DoubleScale = 1.0 / (1UL << 53);

    private ulong _state;

    /// <summary>
    /// Initializes a new <see cref="SplitMix64Rng"/> with the specified 64-bit state/seed.
    /// </summary>
    public SplitMix64Rng(ulong seed = DefaultSeed)
    {
        _state = seed;
    }

    /// <summary>
    /// Gets the current internal 64-bit PRNG state for serialization into <c>GameState.RngState</c>.
    /// </summary>
    public ulong State => _state;

    /// <summary>
    /// Restores the internal 64-bit PRNG state from a saved snapshot.
    /// </summary>
    public void RestoreState(ulong state)
    {
        _state = state;
    }

    /// <summary>
    /// Advances the generator and returns the next uniformly distributed 64-bit unsigned integer.
    /// </summary>
    public ulong NextUInt64()
    {
        ulong z = _state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <inheritdoc />
    public double NextDouble()
    {
        // Top 53 bits map uniformly onto [0.0, 1.0) with full IEEE-754 mantissa precision.
        return (NextUInt64() >> 11) * DoubleScale;
    }

    /// <inheritdoc />
    public int NextInt(int minInclusive, int maxExclusive)
    {
        if (maxExclusive <= minInclusive)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxExclusive),
                maxExclusive,
                $"maxExclusive ({maxExclusive}) must be greater than minInclusive ({minInclusive}).");
        }

        ulong range = (ulong)((long)maxExclusive - minInclusive);
        if (range == 1UL)
        {
            return minInclusive;
        }

        // Unbiased rejection sampling over 64-bit unsigned range.
        ulong limit = ulong.MaxValue - (ulong.MaxValue % range);
        ulong sample;
        do
        {
            sample = NextUInt64();
        }
        while (sample >= limit);

        return (int)(minInclusive + (long)(sample % range));
    }
}
