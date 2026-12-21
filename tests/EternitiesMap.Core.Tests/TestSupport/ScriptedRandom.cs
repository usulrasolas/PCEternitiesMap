using EternitiesMap.Core.Randomness;

namespace EternitiesMap.Core.Tests.TestSupport;

public sealed class ScriptedRandom(params int[] values) : IRandom
{
    private int _index;

    public int NextInt(int maxExclusive)
    {
        if (_index >= values.Length)
            throw new InvalidOperationException("ScriptedRandom ran out of values.");
        var v = values[_index++];
        if (v < 0 || v >= maxExclusive)
            throw new InvalidOperationException($"Scripted value {v} is not < {maxExclusive}.");
        return v;
    }
}
