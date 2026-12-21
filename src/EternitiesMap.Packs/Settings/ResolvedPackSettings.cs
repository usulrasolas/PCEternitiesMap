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

    public bool IsOptionOn(string packId, string optionId)
    {
        var option = _catalog.Find(packId)?.Manifest.Options.FirstOrDefault(o => o.Id == optionId);
        if (option is null) return false;
        return _user.Options.TryGetValue(packId + "/" + optionId, out var on) ? on : option.Default;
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
