namespace EternitiesMap.Packs.Loading;

/// <summary>A pack folder is a direct subfolder of <c>root</c> containing pack.json.</summary>
public sealed class FolderPackSource(string root, string name) : IPackSource
{
    private readonly object _failureLock = new();
    private IReadOnlyList<PackLoadFailure> _enumerationFailures = [];

    public string Name => name;

    public IEnumerable<string> PackFolders()
    {
        SetEnumerationFailures([]);
        if (!Directory.Exists(root))
        {
            if (File.Exists(root))
                SetEnumerationFailures([new PackLoadFailure(Name, root, "packs folder is not a directory")]);
            else if (Name != "user")
                SetEnumerationFailures([new PackLoadFailure(Name, root, "packs folder not found")]);
            return [];
        }
        try
        {
            return Directory.EnumerateDirectories(root)
                .Where(d => !IsReparsePoint(d) && File.Exists(Path.Combine(d, "pack.json")))
                .Order(StringComparer.Ordinal)
                .Select(Path.GetFileName)
                .OfType<string>()
                .ToList();
        }
        catch (IOException ex)
        {
            SetEnumerationFailures([new PackLoadFailure(Name, root, $"packs folder couldn't be read: {ex.Message}")]);
            return [];
        }
        catch (UnauthorizedAccessException ex)
        {
            SetEnumerationFailures([new PackLoadFailure(Name, root, $"packs folder couldn't be read: {ex.Message}")]);
            return [];
        }
    }

    public IReadOnlyList<PackLoadFailure> TakeEnumerationFailures()
    {
        lock (_failureLock)
        {
            var failures = _enumerationFailures;
            _enumerationFailures = [];
            return failures;
        }
    }

    private void SetEnumerationFailures(IReadOnlyList<PackLoadFailure> failures)
    {
        lock (_failureLock) _enumerationFailures = failures;
    }

    /// <summary>Null when missing; throws <see cref="IOException"/> when the file exists but cannot be read.</summary>
    public string? ReadText(string folder, string relativePath)
    {
        var path = FullPath(folder, relativePath);
        if (path is null || !File.Exists(path) || IsReparsePoint(path)) return null;
        try { return File.ReadAllText(path); }
        catch (UnauthorizedAccessException ex) { throw new IOException(ex.Message, ex); }
    }

    public bool FileExists(string folder, string relativePath)
    {
        try
        {
            if (FullPath(folder, relativePath) is null) return false;
            var packDir = Path.Combine(root, folder);
            return ExactPathWalker.FileExists(relativePath, rel =>
            {
                var dir = rel.Length == 0 ? packDir : Path.Combine(packDir, rel.Replace('/', Path.DirectorySeparatorChar));
                return Entries(dir);
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    public IEnumerable<string> ListFiles(string folder)
    {
        var dir = Path.Combine(root, folder);
        if (!Directory.Exists(dir)) return [];
        try
        {
            var files = new List<string>();
            void Walk(string physical, string relative)
            {
                foreach (var entry in new DirectoryInfo(physical).EnumerateFileSystemInfos())
                {
                    if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    var rel = relative.Length == 0 ? entry.Name : relative + "/" + entry.Name;
                    if (entry is DirectoryInfo sub) Walk(sub.FullName, rel);
                    else files.Add(rel);
                }
            }
            Walk(dir, "");
            return files;
        }
        catch (IOException) { return []; }
        catch (UnauthorizedAccessException) { return []; }
    }

    /// <summary>Entries of a directory without following or listing symlinks/junctions.</summary>
    private static IEnumerable<(string Name, bool IsDirectory)> Entries(string dir)
    {
        if (!Directory.Exists(dir)) return [];
        try
        {
            var entries = new List<(string Name, bool IsDirectory)>();
            foreach (var path in Directory.EnumerateFileSystemEntries(dir))
            {
                try
                {
                    var attributes = File.GetAttributes(path);
                    if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                    entries.Add((Path.GetFileName(path), (attributes & FileAttributes.Directory) != 0));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            return entries;
        }
        catch (IOException) { return []; }
        catch (UnauthorizedAccessException) { return []; }
    }

    private static bool IsReparsePoint(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Null when the resolved path is not inside the pack folder or is not a valid path.</summary>
    public string? FullPath(string folder, string relativePath)
    {
        try
        {
            var packDir = Path.GetFullPath(Path.Combine(root, folder));
            var full = Path.GetFullPath(Path.Combine(packDir, relativePath.Replace('/', Path.DirectorySeparatorChar)));
            var prefix = packDir.EndsWith(Path.DirectorySeparatorChar) ? packDir : packDir + Path.DirectorySeparatorChar;
            return full.StartsWith(prefix, StringComparison.Ordinal) ? full : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }
}
