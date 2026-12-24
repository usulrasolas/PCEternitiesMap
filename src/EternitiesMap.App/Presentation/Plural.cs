using System.Globalization;

namespace EternitiesMap.App.Presentation;

/// <summary>Picks the singular or plural resource for a count in the UI language.</summary>
public static class Plural
{
    /// <summary>
    /// Formats <paramref name="one"/> or <paramref name="other"/>; {0} is <paramref name="n"/>, further arguments start at {1}.
    /// The singular is n = 1, except in French, where 0 is singular too.
    /// </summary>
    public static string Format(int n, string one, string other, params object[] args)
    {
        var singular = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr" ? n is 0 or 1 : n == 1;
        return string.Format(singular ? one : other, [n, .. args]);
    }
}
