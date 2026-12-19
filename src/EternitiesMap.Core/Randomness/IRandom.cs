namespace EternitiesMap.Core.Randomness;

public interface IRandom
{
    /// <summary>Uniform integer in [0, maxExclusive).</summary>
    int NextInt(int maxExclusive);
}
