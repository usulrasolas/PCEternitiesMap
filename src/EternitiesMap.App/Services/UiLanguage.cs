using System.Globalization;

namespace EternitiesMap.App.Services;

/// <summary>
/// Which language the interface uses. Only the UI culture changes: numbers and dates in saved files, logs and
/// parsing are unaffected.
/// </summary>
public static class UiLanguage
{
    /// <summary>Two-letter codes with a Strings file; "en" is the neutral one.</summary>
    public static IReadOnlyList<string> Supported { get; } = ["en", "es", "de", "fr", "ja"];

    /// <summary>The system's UI language as the app found it, before any choice of its own.</summary>
    public static CultureInfo OperatingSystem { get; set; } = CultureInfo.InstalledUICulture;

    /// <summary>Each language under its own name.</summary>
    private static readonly Dictionary<string, string> Names = new() { ["en"] = "English", ["es"] = "Español", ["de"] = "Deutsch", ["fr"] = "Français", ["ja"] = "日本語" };

    /// <summary>A language's name, marked while no native speaker has checked its translation.</summary>
    public static string Label(string code) =>
        Strings.ResourceManager.GetString("ReviewStatus", CultureInfo.GetCultureInfo(code)) == "NotCheckedByNativeSpeaker"
            ? $"{Names[code]} (Not Checked by Native Speaker)"
            : Names[code];

    /// <summary>The setting when supported, else the operating system's language when supported, else English.</summary>
    public static CultureInfo Resolve(string setting, CultureInfo os)
    {
        var code = Supported.FirstOrDefault(c => c.Equals(setting, StringComparison.OrdinalIgnoreCase))
            ?? Supported.FirstOrDefault(c => c == os.TwoLetterISOLanguageName)
            ?? "en";
        return CultureInfo.GetCultureInfo(code);
    }

    /// <summary>For this thread and every thread started later (the Scryfall download runs on one).</summary>
    public static void Apply(CultureInfo language)
    {
        CultureInfo.DefaultThreadCurrentUICulture = language;
        CultureInfo.CurrentUICulture = language;
    }
}
