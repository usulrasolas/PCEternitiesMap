namespace EternitiesMap.Core.Randomness;

public sealed class SystemRandom(int? seed = null) : IRandom
{
    private readonly Random _random = seed is { } s ? new Random(s) : new Random();

    public int NextInt(int maxExclusive) => _random.Next(maxExclusive);
}
