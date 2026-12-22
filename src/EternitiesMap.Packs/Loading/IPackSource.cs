namespace EternitiesMap.Packs.Loading;

/// <summary>Where pack folders come from. Implementations never throw for missing files.</summary>
public interface IPackSource
{
    /// <summary>"built-in" | "user".</summary>
    string Name { get; }

    /// <summary>One entry per pack folder (opaque key).</summary>
    IEnumerable<string> PackFolders();

    /// <summary>Failures from the last <see cref="PackFolders"/> enumeration; clears them as they are taken.</summary>
    IReadOnlyList<PackLoadFailure> TakeEnumerationFailures() => [];

    /// <summary>File text, or null if missing. Throws <see cref="IOException"/> if the file exists but cannot be read.</summary>
    string? ReadText(string folder, string relativePath);

    /// <summary>Exact, case-sensitive match on every platform.</summary>
    bool FileExists(string folder, string relativePath);

    /// <summary>All file paths in the pack folder, relative, '/'-separated. Used only to explain case mismatches.</summary>
    IEnumerable<string> ListFiles(string folder);

    /// <summary>Absolute path for image display; null for non-file sources.</summary>
    string? FullPath(string folder, string relativePath);
}
