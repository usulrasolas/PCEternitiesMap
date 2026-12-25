using System.Globalization;
using EternitiesMap.Core.Behaviours;
using EternitiesMap.Packs;
using EternitiesMap.Packs.Loading;
using EternitiesMap.Packs.Settings;

namespace EternitiesMap.App.Services;

public sealed class AppServices
{
    private readonly string _builtInDir;
    private readonly string _userDir;
    private readonly IUserSettingsStore _store;
    private string? _settingsWarning;
    private string? _settingsLogWarning;

    private AppServices(string builtInDir, string userDir, IUserSettingsStore store, Action<UserSettings>? settingsLoaded)
    {
        _builtInDir = builtInDir;
        _userDir = userDir;
        _store = store;
        (Settings, _settingsWarning) = store.Load();
        settingsLoaded?.Invoke(Settings);
        // Built after the callback, so it is in the language the settings ask for.
        _settingsLogWarning = store.WarningIn(CultureInfo.GetCultureInfo("en")) ?? _settingsWarning;
        _settingsWarning = store.WarningIn(CultureInfo.CurrentUICulture) ?? _settingsWarning;
        (Catalog, StartupWarnings) = Scan();
    }

    public PackCatalog Catalog { get; private set; }
    public UserSettings Settings { get; private set; }

    /// <summary>Settings-store warning, then one line per pack failure and per pack warning.</summary>
    public IReadOnlyList<string> StartupWarnings { get; private set; }

    /// <summary><see cref="StartupWarnings"/> as the app log records them: in English.</summary>
    public IReadOnlyList<string> LogWarnings { get; private set; } = [];

    /// <param name="settingsLoaded">Runs before the packs are scanned, so their messages can use the chosen language.</param>
    public static AppServices Load(string builtInPacksDir, string userPacksDir, IUserSettingsStore store,
        Action<UserSettings>? settingsLoaded = null) =>
        new(builtInPacksDir, userPacksDir, store, settingsLoaded);

    /// <summary>Null on success, otherwise the reason. Settings stay in memory either way.</summary>
    public string? Save(UserSettings settings)
    {
        Settings = settings;
        try
        {
            _store.Save(settings);
            _settingsWarning = null;
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return string.Format(Strings.StartMenu_SettingsNotSaved, ex.Message);
        }
    }

    public ResolvedPackSettings Resolve() => new(Catalog, Settings);

    /// <summary>Re-scans the pack folders (e.g. after the user adds a mod).</summary>
    public void Reload()
    {
        // The language may have changed since the warning was written.
        if (_settingsWarning is not null)
            _settingsWarning = _store.WarningIn(CultureInfo.CurrentUICulture) ?? _settingsWarning;
        (Catalog, StartupWarnings) = Scan();
    }

    /// <summary>The catalog and the warnings to show; sets <see cref="LogWarnings"/> to the same list in English.</summary>
    private (PackCatalog, IReadOnlyList<string>) Scan()
    {
        var catalog = PackCatalog.Load(new FolderPackSource(_builtInDir, "built-in"),
            new FolderPackSource(_userDir, "user"), BehaviourRegistry.CreateDefault());
        var warnings = new List<string>();
        if (_settingsWarning is not null) warnings.Add(_settingsWarning);
        warnings.AddRange(catalog.Failures.Select(f => $"{f.Folder}: {f.Error}"));
        foreach (var entry in catalog.Packs)
        {
            var id = entry.Pack.Manifest.Id;
            warnings.AddRange(entry.Pack.Warnings.Select(w => QualifyWarning(id, w)));
        }
        LogWarnings = _settingsWarning is null ? warnings : [_settingsLogWarning!, .. warnings.Skip(1)];
        return (catalog, warnings);
    }

    /// <summary>Prefixes a pack warning with its pack id unless it already starts with "id/" or "id:".</summary>
    internal static string QualifyWarning(string packId, string warning) =>
        warning.StartsWith(packId + "/", StringComparison.Ordinal) || warning.StartsWith(packId + ":", StringComparison.Ordinal)
            ? warning
            : $"{packId}: {warning}";
}
