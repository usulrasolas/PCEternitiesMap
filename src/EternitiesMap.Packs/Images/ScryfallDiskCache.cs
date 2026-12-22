namespace EternitiesMap.Packs.Images;

/// <summary>Disk cache of Scryfall images: <c>&lt;guid-lowercase&gt;.jpg|.png</c>. Ids come from untrusted mods and must parse as GUIDs.</summary>
public sealed class ScryfallDiskCache
{
    private readonly string _directory;
    private readonly Action<string, byte[]> _writeTemp;
    private readonly object _gate = new();

    public ScryfallDiskCache(string directory) : this(directory, File.WriteAllBytes) { }

    /// <summary>Test seam: replaces the temp-file write so IO failures can be simulated.</summary>
    internal ScryfallDiskCache(string directory, Action<string, byte[]> writeTemp)
    {
        _directory = directory;
        _writeTemp = writeTemp;
    }

    /// <summary>The cached file (.jpg or .png) when it exists and holds a valid image, or null when absent, corrupt
    /// or <paramref name="scryfallId"/> is not a GUID.</summary>
    public string? PathFor(string scryfallId)
    {
        if (!Guid.TryParse(scryfallId, out var guid)) return null;
        var stem = Path.Combine(_directory, guid.ToString("D"));
        foreach (var ext in new[] { ".jpg", ".png" })
        {
            var candidate = stem + ext;
            if (IsUsableImageFile(candidate)) return candidate;
        }
        return null;
    }

    private static bool IsUsableImageFile(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length <= 0 || file.Length > ImageBytes.MaxBytes) return false;
            var header = new byte[4];
            int read;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            return ImageBytes.ExtensionFor(header[..read]) is not null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Validates, writes atomically and returns the final path; null when rejected or the write failed.</summary>
    public string? Store(string scryfallId, byte[] bytes)
    {
        if (!Guid.TryParse(scryfallId, out var guid)) return null;
        if (bytes.Length > ImageBytes.MaxBytes) return null;
        var ext = ImageBytes.ExtensionFor(bytes);
        if (ext is null) return null;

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

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (Exception) { }
    }
}
