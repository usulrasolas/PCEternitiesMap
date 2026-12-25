namespace EternitiesMap.Packs.Manifest;

public sealed record PackManifest(int FormatVersion, string Id, string Name, string? Description,
    bool DefaultEnabled, IReadOnlyList<PackOption> Options, IReadOnlyList<PackSettingDecl> Settings,
    IReadOnlyList<CardEntry> Cards)
{
    /// <summary>The pack's strings for the UI language it was read in; null: English throughout.</summary>
    public PackTranslation? Translation { get; init; }
}

/// <param name="Parent">Optional parent option id within the same pack; null for a top-level option.</param>
public sealed record PackOption(string Id, string Label, bool Default, string? Parent = null);

public enum PackSettingType { Unknown, Bool, Int }

public sealed record PackSettingDecl(string Id, string Label, PackSettingType Type, string Default, int? Min, int? Max);

/// <param name="Kind">"plane" or "phenomenon".</param>
/// <param name="RequiresOption">The option id; a wrong-typed value is kept as its raw JSON so the card can never load ungated.</param>
/// <param name="BehavioursMalformed">True when "behaviours" is present but is not a list of objects.</param>
/// <param name="Index">The entry's position in the JSON "cards" array (non-object entries still count).</param>
/// <param name="RequiresOptionMalformed">True when "requiresOption" is present but is not a JSON string.</param>
/// <param name="BehavioursTooMany">True when "behaviours" has more than the manifest limit of entries.</param>
public sealed record CardEntry(string Id, string Name, string Kind, string? Image,
    string? ScryfallId, string? CounterName, string? RequiresOption, string? Status,
    IReadOnlyList<BehaviourEntry> Behaviours, bool BehavioursMalformed, int Index,
    bool RequiresOptionMalformed = false, bool BehavioursTooMany = false);

/// <param name="Params">JSON scalars rendered as invariant strings ("true", "3").</param>
public sealed record BehaviourEntry(string Type, IReadOnlyDictionary<string, string> Params);

/// <param name="Warnings">One "&lt;json path&gt;: &lt;problem&gt;" entry per skipped or coerced structural problem; empty when clean.</param>
public sealed record ManifestReadResult(PackManifest? Manifest, string? Error, IReadOnlyList<string> Warnings);
