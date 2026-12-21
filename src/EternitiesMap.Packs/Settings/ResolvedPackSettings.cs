using System.Globalization;
using EternitiesMap.Core.Settings;
using EternitiesMap.Packs.Manifest;

namespace EternitiesMap.Packs.Settings;

/// <summary>Saved choices resolved against what the catalog's packs declare; unknown keys are ignored.</summary>
public sealed class ResolvedPackSettings : IPackSettings
{
    private readonly PackCatalog _catalog;
    private readonly UserSettings _user;

    public ResolvedPackSettings(PackCatalog catalog, UserSettings user)
    {
        _catalog = catalog;
        _user = user;
    }

    /// <summary>Bool → "true"/"false"; int → invariant text clamped to the declared range. Saved value if valid, else the declared default.</summary>
    public string? Get(string packId, string settingId)
    {
        var decl = _catalog.Find(packId)?.Manifest.Settings
            .FirstOrDefault(s => s.Id == settingId && s.Type != PackSettingType.Unknown);
        if (decl is null) return null;
        var saved = _user.PackSettings.GetValueOrDefault(packId + "/" + settingId);
        return (saved is null ? null : Normalise(decl, saved)) ?? Normalise(decl, decl.Default);
    }

    public bool IsPackEnabled(string packId)
    {
        var pack = _catalog.Find(packId);
        if (pack is null) return false;
        return _user.PackEnabled.TryGetValue(packId, out var on) ? on : pack.Manifest.DefaultEnabled;
    }

    /// <summary>
    /// An option is on only when its pack and its whole parent chain are on; a disabled child never contributes
    /// cards even when its own saved value is true.
    /// </summary>
    public bool IsOptionOn(string packId, string optionId)
    {
        var pack = _catalog.Find(packId);
        if (pack is null || !IsPackEnabled(packId)) return false;
        var options = pack.Manifest.Options;
        var byId = options.ToDictionary(o => o.Id, StringComparer.Ordinal);
        if (!byId.TryGetValue(optionId, out var option)) return false;
        var visited = new HashSet<string>(StringComparer.Ordinal);
        while (true)
        {
            if (!visited.Add(option.Id)) return false; // defensive: a cycle can never be on
            var on = _user.Options.TryGetValue(packId + "/" + option.Id, out var saved) ? saved : option.Default;
            if (!on) return false;
            if (option.Parent is null || !byId.TryGetValue(option.Parent, out var parent)) return true;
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
}
