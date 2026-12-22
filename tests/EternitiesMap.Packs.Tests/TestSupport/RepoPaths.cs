namespace EternitiesMap.Packs.Tests.TestSupport;

internal static class RepoPaths
{
    public static string Root { get; } = FindRoot();

    public static string BuiltInPacks => Path.Combine(Root, "packs");
    public static string DataFile => Path.Combine(Root, "tools", "PackConverter", "data", "cards-1x.json");
    public static string ImageHashesFile => Path.Combine(Root, "tools", "PackConverter", "data", "images.sha256.json");

    /// <summary>The 1.x app folder; the data table's <c>source</c> paths are relative to it.</summary>
    public static string LegacyRoot => Path.Combine(Root, "EternitiesMap");

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "EternitiesMap2.sln"))) return dir.FullName;
        throw new InvalidOperationException("Repository root (EternitiesMap2.sln) not found above " + AppContext.BaseDirectory);
    }
}
