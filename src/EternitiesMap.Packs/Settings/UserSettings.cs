using EternitiesMap.Core;

namespace EternitiesMap.Packs.Settings;

public sealed record UserSettings
{
    public GameSettings Game { get; init; } = new();

    /// <summary>Spec §9 phase 1: off by default.</summary>
    public bool UseScryfallImages { get; init; }

    /// <summary>packId → on/off (absent = manifest default).</summary>
    public IReadOnlyDictionary<string, bool> PackEnabled { get; init; } = new Dictionary<string, bool>();

    /// <summary>"packId/optionId" → on/off.</summary>
    public IReadOnlyDictionary<string, bool> Options { get; init; } = new Dictionary<string, bool>();

    /// <summary>"packId/settingId" → value text.</summary>
    public IReadOnlyDictionary<string, string> PackSettings { get; init; } = new Dictionary<string, string>();
}
