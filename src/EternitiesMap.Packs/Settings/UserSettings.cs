using EternitiesMap.Core;

namespace EternitiesMap.Packs.Settings;

public sealed record UserSettings
{
    public GameSettings Game { get; init; } = new();

    /// <summary>Two-letter interface language; empty (the default) follows the operating system.</summary>
    public string Language { get; init; } = "";

    /// <summary>Spec §9 phase 1: off by default.</summary>
    public bool UseScryfallImages { get; init; }

    /// <summary>The board's stars drift with pan, zoom and planeswalks. On by default.</summary>
    public bool MovingStars { get; init; } = true;

    /// <summary>Stars twinkle at random (uses more power). Off by default.</summary>
    public bool TwinklingStars { get; init; }

    /// <summary>packId → on/off (absent = manifest default).</summary>
    public IReadOnlyDictionary<string, bool> PackEnabled { get; init; } = new Dictionary<string, bool>();

    /// <summary>"packId/optionId" → on/off.</summary>
    public IReadOnlyDictionary<string, bool> Options { get; init; } = new Dictionary<string, bool>();

    /// <summary>"packId/settingId" → value text.</summary>
    public IReadOnlyDictionary<string, string> PackSettings { get; init; } = new Dictionary<string, string>();
}
