namespace Dracokith.Core.Rng;

/// <summary>
/// Pure deterministic random number generator interface injected into all
/// simulation modules in <c>Dracokith.Core</c> so combat, fishing, and drop math
/// are 100% reproducible across unit tests and runtime playtests.
/// </summary>
public interface IDeterministicRng
{
    /// <summary>
    /// Returns a uniformly distributed double in the half-open interval [0.0, 1.0).
    /// </summary>
    double NextDouble();

    /// <summary>
    /// Returns a uniformly distributed integer in the half-open interval
    /// [<paramref name="minInclusive"/>, <paramref name="maxExclusive"/>).
    /// </summary>
    int NextInt(int minInclusive, int maxExclusive);
}
