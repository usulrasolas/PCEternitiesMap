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

    /// <summary>Null when missing; throws <see cref="IOException"/> when the file exists but cannot be read.</summary>
    public string? ReadText(string folder, string relativePath)
    {
        var path = FullPath(folder, relativePath);
        if (path is null || !File.Exists(path)) return null;
        try { return File.ReadAllText(path); }
        catch (UnauthorizedAccessException ex) { throw new IOException(ex.Message, ex); }
    }

    public bool FileExists(string folder, string relativePath)
    {
        if (FullPath(folder, relativePath) is null) return false;
        var packDir = Path.Combine(root, folder);
        try
        {
            return ExactPathWalker.FileExists(relativePath, rel =>
            {
                var dir = rel.Length == 0 ? packDir : Path.Combine(packDir, rel.Replace('/', Path.DirectorySeparatorChar));
                if (!Directory.Exists(dir)) return [];
                return Directory.EnumerateFileSystemEntries(dir)
                    .Select(e => (Path.GetFileName(e), Directory.Exists(e)))
                    .ToList();
            });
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

    /// <summary>Null when the resolved path is not inside the pack folder.</summary>
    public string? FullPath(string folder, string relativePath)
    {
        var packDir = Path.GetFullPath(Path.Combine(root, folder));
        var full = Path.GetFullPath(Path.Combine(packDir, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        var prefix = packDir.EndsWith(Path.DirectorySeparatorChar) ? packDir : packDir + Path.DirectorySeparatorChar;
        return full.StartsWith(prefix, StringComparison.Ordinal) ? full : null;
    }
}
