namespace EternitiesMap.Packs.Loading;

/// <summary>A pack folder is a direct subfolder of <c>root</c> containing pack.json.</summary>
public sealed class FolderPackSource(string root, string name) : IPackSource
{
    public string Name => name;

    public IEnumerable<string> PackFolders()
    {
        if (!Directory.Exists(root)) return [];
        try
        {
            return Directory.EnumerateDirectories(root)
                .Where(d => File.Exists(Path.Combine(d, "pack.json")))
                .Order(StringComparer.Ordinal)
                .Select(Path.GetFileName)
                .OfType<string>()
                .ToList();
        }
        catch (IOException) { return []; }
        catch (UnauthorizedAccessException) { return []; }
    }

    public string? ReadText(string folder, string relativePath)
    {
        var path = FullPath(folder, relativePath);
        try { return path is not null && File.Exists(path) ? File.ReadAllText(path) : null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    public bool FileExists(string folder, string relativePath)
    {
        var path = FullPath(folder, relativePath);
        if (path is null) return false;
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (dir is null || !Directory.Exists(dir)) return false;
            var file = Path.GetFileName(path);
            return Directory.EnumerateFiles(dir).Any(f => string.Equals(Path.GetFileName(f), file, StringComparison.Ordinal));
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public IEnumerable<string> ListFiles(string folder)
    {
        var dir = Path.Combine(root, folder);
        if (!Directory.Exists(dir)) return [];
        try
        {
            return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(dir, f).Replace(Path.DirectorySeparatorChar, '/'))
                .ToList();
        }
        catch (IOException) { return []; }
        catch (UnauthorizedAccessException) { return []; }
    }

    public string? FullPath(string folder, string relativePath) =>
        Path.Combine(root, folder, relativePath.Replace('/', Path.DirectorySeparatorChar));
}
