namespace EternitiesMap.Packs;

/// <summary>Where the desktop app keeps its files. Linux uses ~/.local/share; Windows/macOS use the roaming app-data folder.</summary>
public static class AppPaths
{
    private const string AppFolderName = "EternitiesMap";

    public static string BuiltInPacks(string appBaseDirectory) => Path.Combine(appBaseDirectory, "packs");

    public static string UserData() => ResolveUserData(
        OperatingSystem.IsLinux(),
        Environment.GetFolderPath(
            OperatingSystem.IsLinux() ? Environment.SpecialFolder.LocalApplicationData : Environment.SpecialFolder.ApplicationData,
            Environment.SpecialFolderOption.DoNotVerify),
        Environment.GetEnvironmentVariable("XDG_DATA_HOME"),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify),
        Path.GetTempPath());

    public static string UserPacks() => Path.Combine(UserData(), "packs");

    public static string SettingsFile() => Path.Combine(UserData(), "settings.json");

    public static string ScryfallCache() => Path.Combine(UserData(), "cache", "scryfall");

    public static string Logs() => Path.Combine(UserData(), "logs");

    /// <summary>
    /// Resolves the user-data folder from the platform folder values. Kept pure and internal so tests can cover
    /// empty/unreadable base folders deterministically without mutating process environment variables.
    /// </summary>
    internal static string ResolveUserData(bool isLinux, string? specialFolder, string? xdgDataHome, string? userHome, string? tempPath)
    {
        var baseDirectory = ChooseBaseDirectory(isLinux, specialFolder, xdgDataHome, userHome, tempPath);
        var userData = Path.Combine(baseDirectory, AppFolderName);
        return Path.IsPathFullyQualified(userData) ? userData : Path.GetFullPath(userData, Path.GetFullPath("."));
    }

    private static string ChooseBaseDirectory(bool isLinux, string? specialFolder, string? xdgDataHome, string? userHome, string? tempPath)
    {
        if (IsRooted(specialFolder)) return specialFolder!;
        if (isLinux)
        {
            if (IsRooted(xdgDataHome)) return xdgDataHome!;
            if (IsRooted(userHome)) return Path.Combine(userHome!, ".local", "share");
        }
        else if (IsRooted(userHome))
        {
            return userHome!;
        }
        if (IsRooted(tempPath)) return tempPath!;
        try { return Path.GetFullPath(Path.GetTempPath()); }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return Path.GetFullPath(".");
        }
    }

    private static bool IsRooted(string? path) => !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path);
}
