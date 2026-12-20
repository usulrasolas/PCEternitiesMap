using EternitiesMap.Packs.Settings;

namespace EternitiesMap.App.ViewModels;

/// <summary>Applies one change to the current user settings and saves them (see <see cref="StartMenuViewModel"/>).</summary>
public delegate void SettingsUpdate(Func<UserSettings, UserSettings> change);

internal static class SettingsMaps
{
    public static IReadOnlyDictionary<string, T> With<T>(IReadOnlyDictionary<string, T> map, string key, T value) =>
        new Dictionary<string, T>(map, StringComparer.Ordinal) { [key] = value };
}
