namespace EternitiesMap.Core;

public enum PhenomenonMode { Off, Classic, Official, OnMap }

public sealed record GameSettings
{
    public bool CullDistantPlanes { get; init; } = true;
    public bool DistanceReset { get; init; }
    public bool PreTranslateReset { get; init; }
    public bool ResetOnReturn { get; init; } = true;
    public PhenomenonMode PhenomenonMode { get; init; } = PhenomenonMode.Classic;

    /// <summary>Percent 0..100.</summary>
    public int PhenomenonWalkChance { get; init; } = 0;

    /// <summary>Percent 0..100.</summary>
    public int PhenomenonHellrideChance { get; init; } = 25;
}
