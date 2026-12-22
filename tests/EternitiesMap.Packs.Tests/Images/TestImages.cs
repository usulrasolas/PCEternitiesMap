using System.Buffers.Binary;
using System.Text;

namespace EternitiesMap.Packs.Tests.Images;

/// <summary>
/// Structurally valid minimal JPEG/PNG bytes for tests: accepted by <see cref="Packs.Images.ImageBytes"/> validation,
/// but not meant for a real bitmap decoder. Dimensions can be varied to build decompression-bomb fixtures.
/// </summary>
internal static class TestImages
{
    public static byte[] Jpeg(int width = 100, int height = 100)
    {
        using var ms = new MemoryStream();
        WriteJpegHeader(ms, width, height);
        // SOS segment (3 components) followed by a little entropy data and EOI.
        ms.Write([0xFF, 0xDA, 0x00, 0x0C, 0x03, 0x01, 0x00, 0x02, 0x11, 0x03, 0x11, 0x00, 0x3F, 0x00]);
        ms.Write([0x12, 0x34]);
        ms.Write([0xFF, 0xD9]);
        return ms.ToArray();
    }

    /// <summary>JPEG with SOI + SOF only (valid header dimensions, no SOS/EOI).</summary>
    public static byte[] JpegHeaderOnly(int width = 100, int height = 100)
    {
        using var ms = new MemoryStream();
        WriteJpegHeader(ms, width, height);
        return ms.ToArray();
    }

    /// <summary>JPEG with SOI + SOF + EOI but no scan data (missing SOS).</summary>
    public static byte[] JpegMissingSos(int width = 100, int height = 100)
    {
        using var ms = new MemoryStream();
        WriteJpegHeader(ms, width, height);
        ms.Write([0xFF, 0xD9]);
        return ms.ToArray();
    }

    private static void WriteJpegHeader(MemoryStream ms, int width, int height)
    {
        // SOI + APP0 JFIF segment (length 16).
        ms.Write([0xFF, 0xD8]);
        ms.Write([0xFF, 0xE0, 0x00, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0x00, 0x01, 0x01, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00]);
        // SOF0: length 17 = 2 + precision(1) + height(2) + width(2) + components(1) + 3 * 3.
        ms.Write([0xFF, 0xC0, 0x00, 0x11, 0x08]);
        ms.Write([(byte)(height >> 8), (byte)height]);
        ms.Write([(byte)(width >> 8), (byte)width]);
        ms.Write([0x03, 0x01, 0x22, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01]);
    }

    public static byte[] Png(int width = 100, int height = 100)
    {
        using var ms = new MemoryStream();
        WritePngSignature(ms);
        WriteChunk(ms, "IHDR", Ihdr(width, height));
        // Minimal zlib stream (empty deflate block): presence of IDAT is what the structural check needs.
        WriteChunk(ms, "IDAT", [0x78, 0x9C, 0x03, 0x00, 0x00, 0x00, 0x00, 0x01]);
        WriteChunk(ms, "IEND", []);
        return ms.ToArray();
    }

    /// <summary>PNG with signature + IHDR only (valid header dimensions, no IDAT/IEND).</summary>
    public static byte[] PngHeaderOnly(int width = 100, int height = 100)
    {
        using var ms = new MemoryStream();
        WritePngSignature(ms);
        WriteChunk(ms, "IHDR", Ihdr(width, height));
        return ms.ToArray();
    }

    /// <summary>PNG with signature + IHDR + IDAT but no IEND (truncated).</summary>
    public static byte[] PngMissingIend(int width = 100, int height = 100)
    {
        using var ms = new MemoryStream();
        WritePngSignature(ms);
        WriteChunk(ms, "IHDR", Ihdr(width, height));
        WriteChunk(ms, "IDAT", [0x78, 0x9C, 0x03, 0x00, 0x00, 0x00, 0x00, 0x01]);
        return ms.ToArray();
    }

    private static void WritePngSignature(Stream s) =>
        s.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

    private static byte[] Ihdr(int width, int height)
    {
        var data = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(0, 4), (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(4, 4), (uint)height);
        data[8] = 8;  // bit depth
        data[9] = 2;  // color type: truecolor
        data[10] = 0; // compression
        data[11] = 0; // filter
        data[12] = 0; // interlace
        return data;
    }

    private static void WriteChunk(Stream s, string type, byte[] data)
    {
        Span<byte> len = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(len, (uint)data.Length);
        s.Write(len);
        var typeBytes = Encoding.ASCII.GetBytes(type);
        s.Write(typeBytes);
        s.Write(data);
        Span<byte> crc = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32(typeBytes, data));
        s.Write(crc);
    }

    private static readonly uint[] CrcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[n] = c;
        }
        return table;
    }

    private static uint Crc32(byte[] type, byte[] data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in type) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        foreach (var b in data) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }
}
