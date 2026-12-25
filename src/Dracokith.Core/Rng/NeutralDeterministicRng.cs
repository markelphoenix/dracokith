namespace Dracokith.Core.Rng;

/// <summary>
/// Fixed-value deterministic RNG stub (default 0.5) for baseline formula verification
/// in unit tests and the F1 Playtest Overlay's neutral-RNG lock.
/// </summary>
public sealed class NeutralDeterministicRng : IDeterministicRng
{
    private readonly double _fixedValue;

    /// <summary>
    /// Initializes a fixed-value deterministic RNG returning <paramref name="fixedValue"/>
    /// in [0.0, 1.0). Defaults to 0.5 so combat variance (0.95 + 0.10 * 0.5) equals 1.00.
    /// </summary>
    public NeutralDeterministicRng(double fixedValue = 0.5)
    {
        if (fixedValue < 0.0 || fixedValue >= 1.0 || double.IsNaN(fixedValue))
        {
            throw new ArgumentOutOfRangeException(
                nameof(fixedValue),
                fixedValue,
                "Fixed RNG value must be in the half-open interval [0.0, 1.0).");
        }

        _fixedValue = fixedValue;
    }

    /// <inheritdoc />
    public double NextDouble() => _fixedValue;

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

        long range = (long)maxExclusive - minInclusive;
        long offset = (long)Math.Floor(_fixedValue * range);
        if (offset >= range)
        {
            offset = range - 1;
        }

        return (int)(minInclusive + offset);
    }
}
