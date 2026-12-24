namespace EternitiesMap.Packs.Images;

/// <summary>
/// Disk cache of Scryfall images: <c>&lt;guid-lowercase&gt;.jpg|.png</c>. Ids come from untrusted mods and must parse as
/// GUIDs; files must pass <see cref="ImageBytes"/> validation (format, dimensions/pixel caps and structure) to be used.
/// </summary>
public sealed class ScryfallDiskCache
{
    private readonly string _directory;
    private readonly Action<string, byte[]> _writeTemp;
    private readonly object _gate = new();

    public ScryfallDiskCache(string directory) : this(directory, WriteTempDurable) { }

    /// <summary>Test seam: replaces the temp-file write so IO failures can be simulated.</summary>
    internal ScryfallDiskCache(string directory, Action<string, byte[]> writeTemp)
    {
        _directory = directory;
        _writeTemp = writeTemp;
        SweepTempFiles();
    }

    /// <summary>Writes through and flushes to disk before the atomic rename, so a crash cannot leave a torn final file.</summary>
    private static void WriteTempDurable(string path, byte[] bytes)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 16 * 1024, FileOptions.WriteThrough);
        stream.Write(bytes, 0, bytes.Length);
        stream.Flush(flushToDisk: true);
    }

    /// <summary>The newest cached file (.jpg or .png) when it exists and holds a valid image, or null when absent,
    /// invalid or <paramref name="scryfallId"/> is not a GUID.</summary>
    public string? PathFor(string scryfallId)
    {
        if (!Guid.TryParse(scryfallId, out var guid)) return null;
        var stem = Path.Combine(_directory, guid.ToString("D"));
        string? best = null;
        var bestWritten = DateTime.MinValue;
        foreach (var ext in new[] { ".jpg", ".png" })
        {
            var candidate = stem + ext;
            if (!IsUsableImageFile(candidate, out var written)) continue;
            if (best is null || written > bestWritten)
            {
                best = candidate;
                bestWritten = written;
            }
        }
        return best;
    }

    private static bool IsUsableImageFile(string path, out DateTime lastWriteUtc)
    {
        lastWriteUtc = default;
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length <= 0 || file.Length > ImageBytes.MaxBytes) return false;
            if (!ImageBytes.TryValidateFile(path, out _, ImageBytes.MaxBytes)) return false;
            lastWriteUtc = file.LastWriteTimeUtc;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }

    /// <summary>Validates, writes atomically and returns the final path; null when rejected or the write failed.</summary>
    public string? Store(string scryfallId, byte[] bytes)
    {
        if (!Guid.TryParse(scryfallId, out var guid)) return null;
        if (bytes is null || bytes.Length > ImageBytes.MaxBytes) return null;
        if (!ImageBytes.TryValidate(bytes, out var info)) return null;
        var ext = info.Extension;

        var final = Path.Combine(_directory, guid.ToString("D") + ext);
        var temp = Path.Combine(_directory, guid.ToString("N") + "." + Guid.NewGuid().ToString("N") + ".tmp");
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(_directory);
                _writeTemp(temp, bytes);
                File.Move(temp, final, overwrite: true);
                // Keep one file per id: drop a stale copy with the other extension (best effort; never fails the store).
                TryDelete(Path.Combine(_directory, guid.ToString("D") + (ext == ".jpg" ? ".png" : ".jpg")));
                return final;
            }
            catch (Exception)
            {
                TryDelete(temp);
                return null;
            }
        }
    }

    /// <summary>
    /// Removes any cached file (.jpg/.png) for <paramref name="scryfallId"/>; true when at least one was deleted.
    /// Called when a cached file passes validation but fails to decode, so the next download can fetch it again.
    /// </summary>
    public bool Remove(string scryfallId)
    {
        if (!Guid.TryParse(scryfallId, out var guid)) return false;
        var stem = Path.Combine(_directory, guid.ToString("D"));
        lock (_gate)
        {
            var removed = false;
            foreach (var ext in new[] { ".jpg", ".png" })
                if (TryDelete(stem + ext)) removed = true;
            return removed;
        }
    }

    /// <summary>Size the cache is trimmed back to after a download (oldest images go first).</summary>
    public const long DefaultMaxBytes = 512L * 1024 * 1024;

    private IEnumerable<FileInfo> ImageFiles() =>
        !Directory.Exists(_directory)
            ? []
            : new DirectoryInfo(_directory).EnumerateFiles("*", SearchOption.TopDirectoryOnly)
                .Where(f => f.Extension is ".jpg" or ".png");

    /// <summary>Total size of the cached images in bytes; 0 when the folder is missing or unreadable. Never throws.</summary>
    public long SizeBytes()
    {
        lock (_gate)
        {
            try { return ImageFiles().Sum(f => f.Length); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return 0; }
        }
    }

    /// <summary>Deletes every cached image; returns how many were removed. Never throws.</summary>
    public int Clear() => Trim(0);

    /// <summary>
    /// Deletes the least recently written images until the cache is at most <paramref name="maxBytes"/>; returns
    /// how many were removed. The cache only holds copies that can be downloaded again. Never throws.
    /// </summary>
    public int Trim(long maxBytes = DefaultMaxBytes)
    {
        lock (_gate)
        {
            try
            {
                var files = ImageFiles().OrderByDescending(f => f.LastWriteTimeUtc).ToList();
                long kept = 0;
                var removed = 0;
                foreach (var file in files)
                {
                    if (kept + file.Length <= maxBytes) { kept += file.Length; continue; }
                    if (TryDelete(file.FullName)) removed++;
                }
                return removed;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return 0; }
        }
    }

    /// <summary>A temp file older than this was left by a crash, not by a store still in progress.</summary>
    internal static readonly TimeSpan StaleTempAge = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Deletes temp files left by crashed stores, once when the cache is opened (best effort, never throws).
    /// A failed store removes its own temp file.
    /// </summary>
    private void SweepTempFiles()
    {
        try
        {
            if (!Directory.Exists(_directory)) return;
            // Only stale ones: a fresh temp file may be another running instance's download in flight.
            var cutoff = DateTime.UtcNow - StaleTempAge;
            foreach (var temp in Directory.EnumerateFiles(_directory, "*.tmp", SearchOption.TopDirectoryOnly))
                if (File.GetLastWriteTimeUtc(temp) < cutoff) TryDelete(temp);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static bool TryDelete(string path)
    {
        try
        {
            if (!File.Exists(path)) return false;
            File.Delete(path);
            return true;
        }
        catch (Exception) { return false; }
    }
}
