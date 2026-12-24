using EternitiesMap.Core.Behaviours;
using EternitiesMap.Packs.Loading;

namespace EternitiesMap.Packs;

public sealed record CatalogEntry(LoadedPack Pack, bool OverridesBuiltIn);

/// <summary>Built-in and user packs merged by id; a user pack replaces the built-in pack with the same id as a whole.</summary>
public sealed class PackCatalog
{
    private readonly Dictionary<string, LoadedPack> _byId;
    private readonly IReadOnlyDictionary<string, IPackSource> _sourceById;

    private PackCatalog(IReadOnlyList<CatalogEntry> packs, IReadOnlyList<PackLoadFailure> failures,
        IReadOnlyDictionary<string, IPackSource> sourceById)
    {
        _sourceById = sourceById;
        Packs = packs;
        Failures = failures;
        _byId = packs.ToDictionary(p => p.Pack.Manifest.Id, p => p.Pack, StringComparer.Ordinal);
    }

    /// <summary>Ordered: built-in packs by id, then user-only packs by id.</summary>
    public IReadOnlyList<CatalogEntry> Packs { get; }

    public IReadOnlyList<PackLoadFailure> Failures { get; }

    public static PackCatalog Load(IPackSource builtIn, IPackSource user, BehaviourRegistry registry)
    {
        var failures = new List<PackLoadFailure>();
        var builtInPacks = Dedupe(PackLoader.LoadAll(builtIn, registry), failures);
        var userPacks = Dedupe(PackLoader.LoadAll(user, registry), failures);

        var entries = new List<CatalogEntry>();
        var sources = new Dictionary<string, IPackSource>(StringComparer.Ordinal);
        foreach (var (id, pack) in builtInPacks.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            var replacement = userPacks.GetValueOrDefault(id);
            // A user pack replaces the built-in whole (spec 8.1), even when none of its cards loaded; say so, or
            // the built-in set just seems to have vanished.
            if (replacement is { Cards.Count: 0 } && pack.Cards.Count > 0)
                replacement = replacement with
                {
                    Warnings = [.. replacement.Warnings,
                        $"This user pack replaces the built-in \"{pack.Manifest.Name}\" ({pack.Cards.Count} cards) but none of its own cards loaded; remove or fix the folder \"{replacement.Folder}\" to get the built-in cards back"],
                };
            entries.Add(replacement is null ? new CatalogEntry(pack, false) : new CatalogEntry(replacement, true));
            sources[id] = replacement is null ? builtIn : user;
        }
        foreach (var (id, pack) in userPacks.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            if (!builtInPacks.ContainsKey(id))
            {
                entries.Add(new CatalogEntry(pack, false));
                sources[id] = user;
            }
        return new PackCatalog(entries, failures, sources);
    }

    public LoadedPack? Find(string packId) => _byId.GetValueOrDefault(packId);

    /// <summary>The source the (winning) pack with this id was loaded from, for resolving its files.</summary>
    public IPackSource? SourceFor(string packId) => _sourceById.GetValueOrDefault(packId);

    /// <summary>First pack per id (by folder name, ordinal) wins; the others become failures.</summary>
    private static Dictionary<string, LoadedPack> Dedupe(
        (IReadOnlyList<LoadedPack> Packs, IReadOnlyList<PackLoadFailure> Failures) loaded, List<PackLoadFailure> failures)
    {
        failures.AddRange(loaded.Failures);
        var byId = new Dictionary<string, LoadedPack>(StringComparer.Ordinal);
        foreach (var pack in loaded.Packs.OrderBy(p => p.Folder, StringComparer.Ordinal))
        {
            var id = pack.Manifest.Id;
            if (byId.TryGetValue(id, out var first))
                failures.Add(new PackLoadFailure(pack.SourceName, pack.Folder, $"Duplicate pack id \"{id}\" (also in {first.Folder})"));
            else byId[id] = pack;
        }
        return byId;
    }
}
