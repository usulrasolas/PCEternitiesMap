using System.Globalization;

namespace EternitiesMap.App.Services;

/// <summary>
/// Which language the interface uses. Only the UI culture changes: numbers and dates in saved files, logs and
/// parsing are unaffected.
/// </summary>
public static class UiLanguage
{
    /// <summary>Two-letter codes with a Strings file; "en" is the neutral one.</summary>
    public static IReadOnlyList<string> Supported { get; } = ["en"];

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
