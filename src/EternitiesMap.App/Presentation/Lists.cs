namespace EternitiesMap.App.Presentation;

/// <summary>Joins names the way the UI language does.</summary>
public static class Lists
{
    /// <summary>"A", "A and B", "A and B and C".</summary>
    public static string And(IEnumerable<string> names) =>
        names.Aggregate("", (all, next) => all.Length == 0 ? next : string.Format(Strings.Common_And, all, next));
}
