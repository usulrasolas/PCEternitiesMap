namespace EternitiesMap.App.Tests.Localization;

internal static class RepoRoot
{
    public static string Path { get; } = Find();

    private static string Find()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(System.IO.Path.Combine(dir.FullName, "EternitiesMap2.sln"))) return dir.FullName;
        throw new InvalidOperationException("Repository root (EternitiesMap2.sln) not found above " + AppContext.BaseDirectory);
    }
}
