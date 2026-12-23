using EternitiesMap.Packs.Manifest;

namespace EternitiesMap.Packs.Loading;

/// <summary>A pack folder is a direct subfolder of <c>root</c> containing exactly-cased pack.json.</summary>
public sealed class FolderPackSource(string root, string name) : IPackSource
{
    private const string ManifestName = "pack.json";
    private readonly object _failureLock = new();
    private IReadOnlyList<PackLoadFailure> _enumerationFailures = [];

    public string Name => name;

    public IEnumerable<string> PackFolders()
    {
        SetEnumerationFailures([]);
        var failures = new List<PackLoadFailure>();
        try
        {
            var rootAttributes = GetExistingAttributes(root);
            if (rootAttributes is null)
            {
                if (Name != "user")
                    failures.Add(new PackLoadFailure(Name, root, "packs folder not found"));
            }
            else if ((rootAttributes.Value & FileAttributes.Directory) == 0)
            {
                failures.Add(new PackLoadFailure(Name, root, "packs folder is not a directory"));
            }
            else
            {
                List<(string Name, bool IsDirectory)> entries;
                try
                {
                    entries = ReadEntries(root);
                }
                catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
                {
                    // The root vanished between the attribute check and enumeration.
                    if (Name != "user") failures.Add(new PackLoadFailure(Name, root, "packs folder not found"));
                    SetEnumerationFailures(failures);
                    return [];
                }

                var rootFull = Path.GetFullPath(root);
                var folders = new List<string>();
                foreach (var (entryName, isDirectory) in entries)
                {
                    if (!isDirectory) continue;
                    if (!IsValidFolderName(entryName))
                    {
                        failures.Add(new PackLoadFailure(Name, entryName, "pack folder name may not contain ':' or '\\'"));
                        continue;
                    }
                    var dir = Path.Combine(rootFull, entryName);
                    try
                    {
                        var children = ReadEntries(dir);
                        if (children.Any(e => !e.IsDirectory && string.Equals(e.Name, ManifestName, StringComparison.Ordinal)))
                            folders.Add(entryName);
                        else if (MissingManifestReason(dir, children) is { } reason)
                            failures.Add(new PackLoadFailure(Name, entryName, reason));
                    }
                    catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
                    {
                        // The pack folder vanished during enumeration.
                    }
                    catch (IOException ex)
                    {
                        failures.Add(new PackLoadFailure(Name, entryName, $"pack folder couldn't be read: {ex.Message}"));
                    }
                }
                folders.Sort(StringComparer.Ordinal);
                SetEnumerationFailures(failures);
                return folders;
            }
        }
        catch (IOException ex)
        {
            failures.Add(new PackLoadFailure(Name, root, $"packs folder couldn't be read: {ex.Message}"));
        }
        catch (UnauthorizedAccessException ex)
        {
            failures.Add(new PackLoadFailure(Name, root, $"packs folder couldn't be read: {ex.Message}"));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            failures.Add(new PackLoadFailure(Name, root, $"packs folder couldn't be read: {ex.Message}"));
        }
        SetEnumerationFailures(failures);
        return [];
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
        var packDir = PackDirectory(folder);
        if (packDir is null || relativePath is null) return null;
        try
        {
            var packAttributes = GetExistingAttributes(packDir);
            if (packAttributes is null) return null;
            if ((packAttributes.Value & FileAttributes.Directory) == 0
                || IsLink(packDir, packAttributes.Value))
                return null;

            var exists = ExactPathWalker.FileExists(relativePath, rel =>
            {
                var dir = rel.Length == 0 ? packDir : Path.Combine(packDir, rel.Replace('/', Path.DirectorySeparatorChar));
                return ReadEntries(dir);
            });
            if (!exists) return null;

            var full = Path.GetFullPath(Path.Combine(packDir, relativePath.Replace('/', Path.DirectorySeparatorChar)));
            if (string.Equals(relativePath, ManifestName, StringComparison.Ordinal) && new FileInfo(full).Length > ManifestReader.MaxManifestBytes)
                throw new IOException($"pack.json is too large (maximum {ManifestReader.MaxManifestBytes / (1024 * 1024)} MB)");
            return File.ReadAllText(full);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new IOException(ex.Message, ex);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    public bool FileExists(string folder, string relativePath)
    {
        var packDir = PackDirectory(folder);
        if (packDir is null || relativePath is null) return false;
        try
        {
            var packAttributes = GetExistingAttributes(packDir);
            if (packAttributes is null) return false;
            if ((packAttributes.Value & FileAttributes.Directory) == 0
                || IsLink(packDir, packAttributes.Value))
                return false;
            return ExactPathWalker.FileExists(relativePath, rel =>
            {
                var dir = rel.Length == 0 ? packDir : Path.Combine(packDir, rel.Replace('/', Path.DirectorySeparatorChar));
                return ReadEntries(dir);
            });
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or ArgumentException or NotSupportedException)
        {
            return false;
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new IOException(ex.Message, ex);
        }
    }

    public IEnumerable<string> ListFiles(string folder)
    {
        var packDir = PackDirectory(folder);
        if (packDir is null) return [];
        try
        {
            var packAttributes = GetExistingAttributes(packDir);
            if (packAttributes is null) return [];
            if ((packAttributes.Value & FileAttributes.Directory) == 0
                || IsLink(packDir, packAttributes.Value))
                return [];
            var files = new List<string>();
            void Walk(string physical, string relative)
            {
                foreach (var (entryName, isDirectory) in ReadEntries(physical))
                {
                    var rel = relative.Length == 0 ? entryName : relative + "/" + entryName;
                    if (isDirectory) Walk(Path.Combine(physical, entryName), rel);
                    else files.Add(rel);
                }
            }
            Walk(packDir, "");
            return files;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return [];
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new IOException(ex.Message, ex);
        }
    }

    /// <summary>
    /// Entries of a directory without following or listing symlinks/junctions. Missing directories throw
    /// <see cref="DirectoryNotFoundException"/>; unreadable folders and attribute errors throw <see cref="IOException"/>.
    /// </summary>
    private static List<(string Name, bool IsDirectory)> ReadEntries(string dir)
    {
        var entries = new List<(string Name, bool IsDirectory)>();
        try
        {
            foreach (var path in Directory.EnumerateFileSystemEntries(dir))
            {
                FileAttributes attributes;
                try
                {
                    attributes = File.GetAttributes(path);
                }
                catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
                {
                    continue;
                }
                catch (UnauthorizedAccessException ex)
                {
                    throw new IOException(ex.Message, ex);
                }
                if (IsLink(path, attributes)) continue;
                entries.Add((Path.GetFileName(path), (attributes & FileAttributes.Directory) != 0));
            }
            return entries;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            throw;
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new IOException(ex.Message, ex);
        }
    }

    /// <summary>Null when the path does not exist; missing directories/files are not errors, unreadable paths are.</summary>
    private static FileAttributes? GetExistingAttributes(string path)
    {
        try
        {
            return File.GetAttributes(path);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new IOException(ex.Message, ex);
        }
    }

    /// <summary>
    /// Why a folder that looks like a mistaken pack was skipped (wrongly cased manifest, or the pack one level too
    /// deep, as an unzipped archive with a wrapper folder leaves it); null for a folder that is simply not a pack.
    /// </summary>
    private static string? MissingManifestReason(string dir, List<(string Name, bool IsDirectory)> children)
    {
        var miscased = children.FirstOrDefault(e => !e.IsDirectory && string.Equals(e.Name, ManifestName, StringComparison.OrdinalIgnoreCase));
        if (miscased.Name is not null) return $"\"{miscased.Name}\" must be named {ManifestName} (lower case)";
        foreach (var (childName, isDirectory) in children)
        {
            if (!isDirectory) continue;
            try
            {
                if (ReadEntries(Path.Combine(dir, childName)).Any(e => !e.IsDirectory && string.Equals(e.Name, ManifestName, StringComparison.OrdinalIgnoreCase)))
                    return $"{ManifestName} is inside \"{childName}\"; move that folder's contents up one level";
            }
            catch (IOException) { }
        }
        return null;
    }

    private static bool IsValidFolderName(string? folder) =>
        !string.IsNullOrEmpty(folder)
        && folder is not "." and not ".."
        && !Path.IsPathRooted(folder)
        && folder.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar, '/', '\\', ':', '\0']) < 0;

    private string? PackDirectory(string folder)
    {
        if (!IsValidFolderName(folder)) return null;
        try
        {
            var rootFull = Path.GetFullPath(root);
            var prefix = rootFull.EndsWith(Path.DirectorySeparatorChar) || rootFull.EndsWith(Path.AltDirectorySeparatorChar)
                ? rootFull : rootFull + Path.DirectorySeparatorChar;
            var packDir = Path.GetFullPath(Path.Combine(rootFull, folder));
            if (!packDir.StartsWith(prefix, StringComparison.Ordinal)) return null;
            var leaf = packDir[prefix.Length..];
            if (leaf.Length == 0 || leaf.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]) >= 0) return null;
            return leaf == folder ? packDir : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Null when the resolved path is not a direct child of the root/pack folder or is not a valid path.</summary>
    public string? FullPath(string folder, string relativePath)
    {
        var packDir = PackDirectory(folder);
        if (packDir is null || relativePath is null || relativePath.Length == 0) return null;
        try
        {
            var full = Path.GetFullPath(Path.Combine(packDir, relativePath.Replace('/', Path.DirectorySeparatorChar)));
            var prefix = packDir.EndsWith(Path.DirectorySeparatorChar) ? packDir : packDir + Path.DirectorySeparatorChar;
            if (!full.StartsWith(prefix, StringComparison.Ordinal)) return null;
            return PathContainsReparsePoint(packDir, full) ? null : full;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// True for a symbolic link or junction, which packs may not use to reach outside their folder. On Windows the
    /// reparse-point attribute alone is not enough: cloud-sync placeholders (OneDrive Files On-Demand and similar)
    /// carry it too without being links, and treating them as links would hide every pack unzipped into a synced
    /// folder. Only an entry that actually names a link target counts; a target that cannot be read fails closed.
    /// </summary>
    internal static bool IsLink(string path, FileAttributes attributes)
    {
        if ((attributes & FileAttributes.ReparsePoint) == 0) return false;
        if (!OperatingSystem.IsWindows()) return true;
        try
        {
            FileSystemInfo info = (attributes & FileAttributes.Directory) != 0 ? new DirectoryInfo(path) : new FileInfo(path);
            return info.LinkTarget is not null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>True when an existing component of the path (or its tail) is a link; attribute errors fail closed.</summary>
    private static bool PathContainsReparsePoint(string packDir, string fullPath)
    {
        if (HasReparsePointIfExisting(packDir)) return true;
        var relative = Path.GetRelativePath(packDir, fullPath);
        if (relative == ".") return false;
        var current = packDir;
        foreach (var segment in relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == ".") continue;
            current = Path.Combine(current, segment);
            if (HasReparsePointIfExisting(current)) return true;
        }
        return false;
    }

    private static bool HasReparsePointIfExisting(string path)
    {
        try
        {
            var attributes = File.GetAttributes(path);
            return IsLink(path, attributes);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return false; // Path-only resolution for a tree that does not exist yet.
        }
    }
}
