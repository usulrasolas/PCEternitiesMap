using System.Globalization;
using EternitiesMap.Core.Settings;
using EternitiesMap.Packs.Loading;
using EternitiesMap.Packs.Manifest;

namespace EternitiesMap.Packs.Settings;

/// <summary>Saved choices resolved against what the catalog's packs declare; unknown keys are ignored.</summary>
public sealed class ResolvedPackSettings : IPackSettings
{
    private readonly UserSettings _user;
    private readonly Dictionary<string, PackCache> _packs;

    public ResolvedPackSettings(PackCatalog catalog, UserSettings user)
    {
        _user = user;
        _packs = new Dictionary<string, PackCache>(StringComparer.Ordinal);
        foreach (var entry in catalog.Packs)
        {
            var pack = entry.Pack;
            var cache = new PackCache(pack.Manifest.DefaultEnabled);
            foreach (var option in pack.Manifest.Options) cache.OptionsById[option.Id] = option;
            foreach (var setting in pack.Manifest.Settings) cache.SettingsById[setting.Id] = setting;
            _packs[pack.Manifest.Id] = cache;
        }
    }

    /// <summary>Bool → "true"/"false"; int → invariant text clamped to the declared range. Saved value if valid, else the declared default.</summary>
    public string? Get(string packId, string settingId)
    {
        if (!_packs.TryGetValue(packId, out var cache)) return null;
        if (cache.SettingValues.TryGetValue(settingId, out var cached)) return cached;
        string? result = null;
        if (cache.SettingsById.TryGetValue(settingId, out var decl) && decl.Type != PackSettingType.Unknown)
        {
            var saved = _user.PackSettings.GetValueOrDefault(packId + "/" + settingId);
            result = (saved is null ? null : Normalise(decl, saved)) ?? Normalise(decl, decl.Default);
        }
        cache.SettingValues[settingId] = result;
        return result;
    }

    public bool IsPackEnabled(string packId)
    {
        if (!_packs.TryGetValue(packId, out var cache)) return false;
        return _user.PackEnabled.TryGetValue(packId, out var on) ? on : cache.DefaultEnabled;
    }

    /// <summary>
    /// An option is on only when its pack and its whole parent chain are on; a disabled child never contributes
    /// cards even when its own saved value is true.
    /// </summary>
    public bool IsOptionOn(string packId, string optionId)
    {
        if (!_packs.TryGetValue(packId, out var cache) || !IsPackEnabled(packId)) return false;
        if (cache.OptionOn.TryGetValue(optionId, out var cached)) return cached;
        var result = ResolveOptionOn(packId, cache, optionId);
        cache.OptionOn[optionId] = result;
        return result;
    }

    private bool ResolveOptionOn(string packId, PackCache cache, string optionId)
    {
        if (!cache.OptionsById.TryGetValue(optionId, out var option)) return false;
        var visited = new HashSet<string>(StringComparer.Ordinal);
        while (true)
        {
            if (!visited.Add(option.Id)) return false; // defensive: a cycle can never be on
            var on = _user.Options.TryGetValue(packId + "/" + option.Id, out var saved) ? saved : option.Default;
            if (!on) return false;
            if (option.Parent is null || !cache.OptionsById.TryGetValue(option.Parent, out var parent)) return true;
            option = parent;
        }
    }

    private static string? Normalise(PackSettingDecl decl, string text)
    {
        if (decl.Type == PackSettingType.Bool)
            return bool.TryParse(text.Trim(), out var b) ? (b ? "true" : "false") : null;
        if (!int.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n)) return null;
        if (decl.Min is { } min && n < min) n = min;
        if (decl.Max is { } max && n > max) n = max;
        return n.ToString(CultureInfo.InvariantCulture);
    }

    private sealed class PackCache(bool defaultEnabled)
    {
        public bool DefaultEnabled { get; } = defaultEnabled;
        public Dictionary<string, PackOption> OptionsById { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, PackSettingDecl> SettingsById { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, bool> OptionOn { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string?> SettingValues { get; } = new(StringComparer.Ordinal);
    }
}
