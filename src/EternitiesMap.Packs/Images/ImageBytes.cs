namespace EternitiesMap.Packs.Images;

/// <summary>Validated image format and pixel dimensions.</summary>
public readonly record struct ImageInfo(string Extension, int Width, int Height)
{
    public bool IsPortrait => Height > Width;
    public long Pixels => (long)Width * Height;
}

/// <summary>
/// Managed (no imaging library) format, dimension and structure checks for card images, shared by the
/// download client, the disk cache and the app's bitmap loader so decompression bombs are rejected before decoding.
/// </summary>
public static class ImageBytes
{
    /// <summary>Maximum bytes accepted for downloads and files in the Scryfall disk cache (5 MiB).</summary>
    public const int MaxBytes = 5 * 1024 * 1024;

    /// <summary>Maximum bytes accepted for a pack-local image file (12 MiB).</summary>
    public const int MaxLocalBytes = 12 * 1024 * 1024;

    /// <summary>Maximum decoded pixel count accepted before decoding (50 megapixels).</summary>
    public const long MaxPixels = 50_000_000;

    /// <summary>Maximum width or height in pixels accepted before decoding.</summary>
    public const int MaxDimension = 12000;

    /// <summary>Prefix read from a file when only the header is needed (PNG IHDR and ordinary JPEG SOF fit easily).</summary>
    internal const int HeaderProbeBytes = 256 * 1024;

    /// <summary>".jpg" or ".png" from the signature, or null when the bytes are neither.</summary>
    public static string? ExtensionFor(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF) return ".jpg";
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
            && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A) return ".png";
        return null;
    }

    /// <summary>
    /// Reads format and pixel dimensions from a header prefix (PNG IHDR or the first JPEG SOF marker) and enforces
    /// <see cref="MaxDimension"/> and <see cref="MaxPixels"/>. Does not require the end of the file.
    /// </summary>
    public static bool TryReadHeader(ReadOnlySpan<byte> bytes, out ImageInfo info)
    {
        info = default;
        var ext = ExtensionFor(bytes);
        if (ext == ".png")
        {
            if (!TryReadPngHeader(bytes, out var width, out var height) || !WithinCaps(width, height)) return false;
            info = new ImageInfo(ext, width, height);
            return true;
        }
        if (ext == ".jpg")
        {
            if (!TryReadJpegHeader(bytes, out var width, out var height) || !WithinCaps(width, height)) return false;
            info = new ImageInfo(ext, width, height);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Validates complete image bytes (at most <see cref="MaxBytes"/>): signature, header dimensions/caps and basic
    /// structure including the end marker (PNG chunks through a complete IEND with IDAT; JPEG SOF, SOS and EOI).
    /// </summary>
    public static bool TryValidate(ReadOnlySpan<byte> bytes, out ImageInfo info) =>
        TryValidate(bytes, MaxBytes, out info);

    /// <summary>Validates complete image bytes with an explicit byte cap.</summary>
    public static bool TryValidate(ReadOnlySpan<byte> bytes, int maxBytes, out ImageInfo info)
    {
        info = default;
        if (bytes.Length <= 0 || bytes.Length > maxBytes) return false;
        if (!TryReadHeader(bytes, out info)) return false;
        return info.Extension == ".png" ? ValidatePngStructure(bytes) : ValidateJpegStructure(bytes);
    }

    /// <summary>Validates a complete image file (size cap, format, dimensions/caps and structure).</summary>
    public static bool TryValidateFile(string path, out ImageInfo info, int maxBytes = MaxLocalBytes)
    {
        info = default;
        try
        {
            var length = new FileInfo(path).Length;
            if (length <= 0 || length > maxBytes) return false;
            var bytes = File.ReadAllBytes(path);
            return bytes.Length <= maxBytes && TryValidate(bytes, maxBytes, out info);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }

    /// <summary>
    /// Validates a file cheaply before decoding: enforces the file-length cap, reads and validates the header
    /// (format, dimensions, pixel caps) and checks that the file ends with PNG IEND or a JPEG EOI marker.
    /// Does not read or validate the whole body; a corrupt body is still caught when the caller decodes.
    /// A file the cheap probe cannot place (a JPEG whose SOF lies beyond the probe because of a large embedded
    /// profile, or with more than a little data after EOI) gets the full <see cref="TryValidateFile"/> check
    /// instead, so the probe never rejects an image the full validator accepts.
    /// </summary>
    public static bool TryReadFileHeader(string path, out ImageInfo info, int maxBytes = MaxLocalBytes)
    {
        info = default;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var length = stream.Length;
            if (length <= 0 || length > maxBytes) return false;
            var want = (int)Math.Min(length, HeaderProbeBytes);
            var header = new byte[want];
            var read = stream.ReadAtLeast(header, want, throwOnEndOfStream: false);
            if (TryReadHeader(header.AsSpan(0, read), out info) && HasEndMarker(stream, length, info.Extension))
                return true;
            if (ExtensionFor(header.AsSpan(0, read)) is null) return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
        return TryValidateFile(path, out info, maxBytes);
    }

    private static bool HasEndMarker(FileStream stream, long length, string extension)
    {
        if (extension == ".png")
        {
            if (length < 8 + 12) return false;
            Span<byte> tail = stackalloc byte[12];
            stream.Seek(-12, SeekOrigin.End);
            if (stream.ReadAtLeast(tail, tail.Length, throwOnEndOfStream: false) != tail.Length) return false;
            // Final IEND chunk: zero length, type "IEND" (CRC follows in the last 4 bytes).
            return tail[0] == 0 && tail[1] == 0 && tail[2] == 0 && tail[3] == 0
                && tail[4] == (byte)'I' && tail[5] == (byte)'E' && tail[6] == (byte)'N' && tail[7] == (byte)'D';
        }

        // JPEG must end with EOI, allowing a small amount of trailing padding/metadata.
        var tailLength = (int)Math.Min(length, 4096);
        var tailBytes = new byte[tailLength];
        stream.Seek(length - tailLength, SeekOrigin.Begin);
        if (stream.ReadAtLeast(tailBytes, tailLength, throwOnEndOfStream: false) != tailLength) return false;
        for (var i = tailLength - 2; i >= 0; i--)
            if (tailBytes[i] == 0xFF && tailBytes[i + 1] == 0xD9) return true;
        return false;
    }

    private static bool WithinCaps(int width, int height) =>
        width > 0 && height > 0
        && width <= MaxDimension && height <= MaxDimension
        && (long)width * height <= MaxPixels;

    private static bool TryReadPngHeader(ReadOnlySpan<byte> bytes, out int width, out int height)
    {
        width = 0;
        height = 0;
        // 8-byte signature + 4-byte length + 4-byte type + 13-byte IHDR data.
        if (bytes.Length < 8 + 8 + 13) return false;
        if (ReadUInt32BigEndian(bytes.Slice(8, 4)) != 13) return false;
        if (bytes[12] != (byte)'I' || bytes[13] != (byte)'H' || bytes[14] != (byte)'D' || bytes[15] != (byte)'R') return false;
        var w = ReadUInt32BigEndian(bytes.Slice(16, 4));
        var h = ReadUInt32BigEndian(bytes.Slice(20, 4));
        if (w == 0 || h == 0 || w > int.MaxValue || h > int.MaxValue) return false;
        var data = bytes.Slice(16, 13);
        var bitDepth = data[8];
        var colorType = data[9];
        var validDepth = colorType switch
        {
            0 => bitDepth is 1 or 2 or 4 or 8 or 16,
            2 => bitDepth is 8 or 16,
            3 => bitDepth is 1 or 2 or 4 or 8,
            4 => bitDepth is 8 or 16,
            6 => bitDepth is 8 or 16,
            _ => false,
        };
        if (!validDepth || data[10] != 0 || data[11] != 0 || data[12] > 1) return false;
        width = (int)w;
        height = (int)h;
        return true;
    }

    private static bool ValidatePngStructure(ReadOnlySpan<byte> bytes)
    {
        if (!TryReadPngHeader(bytes, out _, out _)) return false;
        long offset = 8;
        var sawIdat = false;
        while (offset + 12 <= bytes.Length)
        {
            var chunkLength = ReadUInt32BigEndian(bytes.Slice((int)offset, 4));
            if (chunkLength > int.MaxValue) return false;
            var typeOffset = offset + 4;
            var dataEnd = typeOffset + 4 + chunkLength;
            if (dataEnd + 4 > bytes.Length) return false;
            var t = bytes.Slice((int)typeOffset, 4);
            if (t[0] == (byte)'I' && t[1] == (byte)'E' && t[2] == (byte)'N' && t[3] == (byte)'D')
                return chunkLength == 0 && sawIdat && dataEnd + 4 == bytes.Length;
            if (!sawIdat && t[0] == (byte)'I' && t[1] == (byte)'D' && t[2] == (byte)'A' && t[3] == (byte)'T')
                sawIdat = true;
            offset = dataEnd + 4;
        }
        return false;
    }

    private static bool TryReadJpegHeader(ReadOnlySpan<byte> bytes, out int width, out int height)
    {
        width = 0;
        height = 0;
        var offset = 2;
        while (offset < bytes.Length)
        {
            if (!TryReadJpegMarker(bytes, ref offset, out var marker)) return false;
            if (marker == 0xD9 || marker == 0xDA || marker == 0xD8) return false; // EOI/SOS/nested SOI before SOF
            if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7)) continue;
            if (!TryReadSegment(bytes, offset, out var length, out _)) return false;
            if (IsSof(marker))
            {
                // length + precision(1) + height(2) + width(2) at minimum.
                if (length < 7) return false;
                int h = (bytes[offset + 3] << 8) | bytes[offset + 4];
                int w = (bytes[offset + 5] << 8) | bytes[offset + 6];
                if (w <= 0 || h <= 0) return false;
                width = w;
                height = h;
                return true;
            }
            offset += length;
        }
        return false;
    }

    private static bool ValidateJpegStructure(ReadOnlySpan<byte> bytes)
    {
        var offset = 2;
        var sawSof = false;
        var sawSos = false;
        var sawEoi = false;
        while (offset < bytes.Length)
        {
            if (!TryReadJpegMarker(bytes, ref offset, out var marker)) return false;
            if (marker == 0xD9)
            {
                sawEoi = true;
                break;
            }
            if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7)) continue;
            if (marker == 0xD8) return false;
            if (!TryReadSegment(bytes, offset, out var length, out _)) return false;
            if (IsSof(marker))
            {
                if (length < 7 || sawSof) return false;
                sawSof = true;
                offset += length;
                continue;
            }
            if (marker == 0xDA)
            {
                if (!sawSof) return false;
                sawSos = true;
                offset += length;
                if (!SkipJpegEntropyData(bytes, ref offset)) return false;
                continue;
            }
            offset += length;
        }
        return sawEoi && sawSof && sawSos;
    }

    /// <summary>Skips entropy-coded scan data up to (but not past) the next marker's 0xFF.</summary>
    private static bool SkipJpegEntropyData(ReadOnlySpan<byte> bytes, ref int offset)
    {
        while (true)
        {
            if (offset >= bytes.Length) return false;
            if (bytes[offset++] != 0xFF) continue;
            while (offset < bytes.Length && bytes[offset] == 0xFF) offset++;
            if (offset >= bytes.Length) return false;
            var next = bytes[offset++];
            if (next == 0x00 || (next >= 0xD0 && next <= 0xD7)) continue; // stuffed 0xFF / restart marker
            offset -= 2; // step back to the last 0xFF so the marker parser sees the marker
            return true;
        }
    }

    private static bool TryReadJpegMarker(ReadOnlySpan<byte> bytes, ref int offset, out byte marker)
    {
        marker = 0;
        if (offset >= bytes.Length || bytes[offset] != 0xFF) return false;
        while (offset < bytes.Length && bytes[offset] == 0xFF) offset++;
        if (offset >= bytes.Length) return false;
        marker = bytes[offset++];
        return marker != 0x00;
    }

    private static bool TryReadSegment(ReadOnlySpan<byte> bytes, int offset, out int length, out int dataOffset)
    {
        length = 0;
        dataOffset = 0;
        if (offset < 0 || offset + 2 > bytes.Length) return false;
        length = (bytes[offset] << 8) | bytes[offset + 1];
        if (length < 2 || offset + length > bytes.Length) return false;
        dataOffset = offset + 2;
        return true;
    }

    private static bool IsSof(byte marker) =>
        marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC;

    private static uint ReadUInt32BigEndian(ReadOnlySpan<byte> bytes) =>
        ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
}
