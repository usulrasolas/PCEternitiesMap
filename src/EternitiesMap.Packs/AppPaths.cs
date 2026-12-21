namespace EternitiesMap.Packs;

/// <summary>Where the desktop app keeps its files. Linux uses ~/.local/share; Windows/macOS use the roaming app-data folder.</summary>
public static class AppPaths
{
    public static string BuiltInPacks(string appBaseDirectory) => Path.Combine(appBaseDirectory, "packs");

    public static string UserData() => Path.Combine(Environment.GetFolderPath(
        OperatingSystem.IsLinux() ? Environment.SpecialFolder.LocalApplicationData : Environment.SpecialFolder.ApplicationData),
        "EternitiesMap");

    public static string UserPacks() => Path.Combine(UserData(), "packs");

    public static string SettingsFile() => Path.Combine(UserData(), "settings.json");

    public static string ScryfallCache() => Path.Combine(UserData(), "cache", "scryfall");

    public static string Logs() => Path.Combine(UserData(), "logs");
}
