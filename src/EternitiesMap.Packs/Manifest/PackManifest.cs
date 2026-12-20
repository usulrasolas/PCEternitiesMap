namespace EternitiesMap.Packs.Manifest;

public sealed record PackManifest(int FormatVersion, string Id, string Name, string? Description,
    bool DefaultEnabled, IReadOnlyList<PackOption> Options, IReadOnlyList<PackSettingDecl> Settings,
    IReadOnlyList<CardEntry> Cards);

public sealed record PackOption(string Id, string Label, bool Default);

public enum PackSettingType { Bool, Int }

public sealed record PackSettingDecl(string Id, string Label, PackSettingType Type, string Default, int? Min, int? Max);

/// <param name="Kind">"plane" or "phenomenon".</param>
public sealed record CardEntry(string Id, string Name, string Kind, string? Image,
    string? ScryfallId, string? CounterName, string? RequiresOption, string? Status,
    IReadOnlyList<BehaviourEntry> Behaviours);

/// <param name="Params">JSON scalars rendered as invariant strings ("true", "3").</param>
public sealed record BehaviourEntry(string Type, IReadOnlyDictionary<string, string> Params);

public sealed record ManifestReadResult(PackManifest? Manifest, string? Error);
