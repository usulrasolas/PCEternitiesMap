using EternitiesMap.Core.Cards;

namespace EternitiesMap.Packs.Manifest;

/// <summary>
/// Options every pack has, appended by the loader when a pack.json doesn't declare them so mod packs need no
/// boilerplate. The ids are stable: saved settings and deck filtering are keyed on them.
/// </summary>
public static class StandardPackOptions
{
    public const string IncludePlanesId = "includePlanes";
    public const string IncludePhenomenaId = "includePhenomena";

    public static readonly PackOption IncludePlanes = new(IncludePlanesId, "Include planes", true);
    public static readonly PackOption IncludePhenomena = new(IncludePhenomenaId, "Include phenomena", true);

    public static IReadOnlyList<PackOption> All { get; } = [IncludePlanes, IncludePhenomena];

    /// <summary>The option controlling whether cards of this kind are included in a pack's deck.</summary>
    public static string OptionIdFor(CardKind kind) => kind switch
    {
        CardKind.Plane => IncludePlanesId,
        CardKind.Phenomenon => IncludePhenomenaId,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };
}
