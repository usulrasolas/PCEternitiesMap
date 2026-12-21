namespace EternitiesMap.Packs.Loading;

/// <summary>Case-sensitive file lookup on any OS: every path segment must match a real entry name exactly.</summary>
public static class ExactPathWalker
{
    /// <param name="relativePath">'/'-separated path below the pack folder.</param>
    /// <param name="listDirectory">Entries of a directory given as '/'-separated relative path ("" = pack folder); empty if it doesn't exist.</param>
    public static bool FileExists(string relativePath, Func<string, IEnumerable<(string Name, bool IsDirectory)>> listDirectory)
    {
        var segments = relativePath.Split('/');
        var dir = "";
        for (var i = 0; i < segments.Length; i++)
        {
            var last = i == segments.Length - 1;
            var seg = segments[i];
            if (seg.Length == 0) return false;
            var match = listDirectory(dir).Any(e => e.IsDirectory == !last && string.Equals(e.Name, seg, StringComparison.Ordinal));
            if (!match) return false;
            dir = dir.Length == 0 ? seg : dir + "/" + seg;
        }
        return true;
    }
}
