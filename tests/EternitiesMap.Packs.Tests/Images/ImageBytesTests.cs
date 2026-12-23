using EternitiesMap.Packs.Images;

namespace EternitiesMap.Packs.Tests.Images;

public sealed class ImageBytesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "emap-bytes-" + Guid.NewGuid().ToString("N"));

    public ImageBytesTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public void Validate_Jpeg_ReadsDimensions()
    {
        var bytes = TestImages.Jpeg(84, 60);
        Assert.True(ImageBytes.TryValidate(bytes, out var info));
        Assert.Equal(new ImageInfo(".jpg", 84, 60), info);
        Assert.False(info.IsPortrait);
        Assert.True(ImageBytes.TryReadHeader(bytes, out var header));
        Assert.Equal(info, header);
        Assert.Equal(".jpg", ImageBytes.ExtensionFor(bytes));
    }

    [Fact]
    public void Validate_Png_ReadsDimensions()
    {
        var bytes = TestImages.Png(60, 84);
        Assert.True(ImageBytes.TryValidate(bytes, out var info));
        Assert.Equal(new ImageInfo(".png", 60, 84), info);
        Assert.True(info.IsPortrait);
        Assert.True(ImageBytes.TryReadHeader(bytes, out var header));
        Assert.Equal(info, header);
        Assert.Equal(".png", ImageBytes.ExtensionFor(bytes));
    }

    [Theory]
    [InlineData("jpeg")]
    [InlineData("png")]
    public void HeaderOnly_HasDimensionsButFailsFullValidation(string kind)
    {
        var bytes = kind == "jpeg" ? TestImages.JpegHeaderOnly(100, 100) : TestImages.PngHeaderOnly(100, 100);
        Assert.True(ImageBytes.TryReadHeader(bytes, out var info));
        Assert.Equal(100, info.Width);
        Assert.Equal(100, info.Height);
        Assert.False(ImageBytes.TryValidate(bytes, out _));
    }

    [Theory]
    [InlineData("jpeg-missing-eoi")]
    [InlineData("jpeg-missing-sos")]
    [InlineData("png-missing-iend")]
    [InlineData("png-truncated")]
    [InlineData("html")]
    [InlineData("empty")]
    [InlineData("short-signature")]
    [InlineData("no-dimensions-jpeg")]
    [InlineData("no-dimensions-png")]
    public void InvalidOrTruncated_Rejected(string kind)
    {
        var bytes = kind switch
        {
            "jpeg-missing-eoi" => TestImages.Jpeg()[..^2],
            "jpeg-missing-sos" => TestImages.JpegMissingSos(),
            "png-missing-iend" => TestImages.PngMissingIend(),
            "png-truncated" => TestImages.Png()[..^6],
            "html" => "<html>oops</html>"u8.ToArray(),
            "empty" => [],
            "short-signature" => new byte[] { 0xFF, 0xD8 },
            "no-dimensions-jpeg" => new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 1, 2, 3, 4, 0xFF, 0xD9 },
            "no-dimensions-png" => PngWithZeroDimensions(),
            _ => throw new InvalidOperationException(kind),
        };
        Assert.False(ImageBytes.TryValidate(bytes, out _));
    }

    private static byte[] PngWithZeroDimensions()
    {
        // Take a valid PNG and zero the IHDR width/height (and CRC, which is not checked here).
        var bytes = TestImages.Png();
        bytes[16] = bytes[17] = bytes[18] = bytes[19] = 0;
        return bytes;
    }

    [Theory]
    [InlineData("jpeg-width")]
    [InlineData("jpeg-height")]
    [InlineData("png-width")]
    [InlineData("png-height")]
    public void OversizeDimension_Rejected(string kind)
    {
        var max = ImageBytes.MaxDimension;
        var bytes = kind switch
        {
            "jpeg-width" => TestImages.Jpeg(max + 1, 100),
            "jpeg-height" => TestImages.Jpeg(100, max + 1),
            "png-width" => TestImages.Png(max + 1, 100),
            _ => TestImages.Png(100, max + 1),
        };
        Assert.False(ImageBytes.TryReadHeader(bytes, out _));
        Assert.False(ImageBytes.TryValidate(bytes, out _));
    }

    [Fact]
    public void OversizePixels_RejectedEvenWhenEachDimensionIsAllowed()
    {
        const int side = 10000; // 100 megapixels > MaxPixels, but side < MaxDimension
        Assert.True(side <= ImageBytes.MaxDimension);
        Assert.True((long)side * side > ImageBytes.MaxPixels);
        Assert.False(ImageBytes.TryReadHeader(TestImages.Jpeg(side, side), out _));
        Assert.False(ImageBytes.TryValidate(TestImages.Png(side, side), out _));
    }

    [Fact]
    public void Caps_AreInclusiveAtTheLimit()
    {
        var jpeg = TestImages.Jpeg(ImageBytes.MaxDimension, 100);
        Assert.True(ImageBytes.TryValidate(jpeg, out var info));
        Assert.Equal(ImageBytes.MaxDimension, info.Width);

        // Exactly 50 megapixels: 10000 x 5000.
        var pixels = TestImages.Png(10000, 5000);
        Assert.True(ImageBytes.TryValidate(pixels, out var pixelInfo));
        Assert.Equal(ImageBytes.MaxPixels, pixelInfo.Pixels);
    }

    [Fact]
    public void MaxBytes_CapEnforced()
    {
        Assert.Equal(5 * 1024 * 1024, ImageBytes.MaxBytes);
        Assert.True(ImageBytes.MaxLocalBytes >= ImageBytes.MaxBytes);
        var jpeg = TestImages.Jpeg();
        Assert.False(ImageBytes.TryValidate(jpeg, jpeg.Length - 1, out _));
        Assert.True(ImageBytes.TryValidate(jpeg, jpeg.Length, out _));

        var huge = new byte[ImageBytes.MaxBytes + 1];
        jpeg.CopyTo(huge, 0);
        Assert.False(ImageBytes.TryValidate(huge, out _));
        Assert.True(ImageBytes.TryValidate(huge, ImageBytes.MaxBytes + 1, out _));
    }

    [Fact]
    public void FileHelpers_ValidateAndEnforceFileSizeCap()
    {
        var path = Path.Combine(_dir, "img.jpg");
        File.WriteAllBytes(path, TestImages.Jpeg(320, 200));
        Assert.True(ImageBytes.TryValidateFile(path, out var info));
        Assert.Equal(new ImageInfo(".jpg", 320, 200), info);
        Assert.True(ImageBytes.TryReadFileHeader(path, out var header));
        Assert.Equal(info, header);

        // Extension does not matter, content does.
        var pngPath = Path.Combine(_dir, "actually-png.jpg");
        File.WriteAllBytes(pngPath, TestImages.Png(50, 70));
        Assert.True(ImageBytes.TryValidateFile(pngPath, out var pngInfo));
        Assert.Equal(new ImageInfo(".png", 50, 70), pngInfo);

        Assert.False(ImageBytes.TryValidateFile(path, out _, maxBytes: 10));
        Assert.False(ImageBytes.TryReadFileHeader(path, out _, maxBytes: 10));
        Assert.False(ImageBytes.TryValidateFile(Path.Combine(_dir, "missing.jpg"), out _));
        Assert.False(ImageBytes.TryReadFileHeader(Path.Combine(_dir, "missing.jpg"), out _));
    }

    [Theory]
    [InlineData("header-only-jpeg")]
    [InlineData("header-only-png")]
    [InlineData("truncated-png")]
    [InlineData("html")]
    public void FileHeaderHelper_RejectsTruncatedOrHeaderOnlyWithoutDecoding(string kind)
    {
        var bytes = kind switch
        {
            "header-only-jpeg" => TestImages.JpegHeaderOnly(100, 100),
            "header-only-png" => TestImages.PngHeaderOnly(100, 100),
            "truncated-png" => TestImages.PngMissingIend(),
            _ => "<html>oops</html>"u8.ToArray(),
        };
        var path = Path.Combine(_dir, kind + ".bin");
        File.WriteAllBytes(path, bytes);
        Assert.False(ImageBytes.TryReadFileHeader(path, out _));
        Assert.False(ImageBytes.TryValidateFile(path, out _));
    }

    [Fact]
    public void FileHeaderHelper_RejectsOversizeFileBeforeReadingIt()
    {
        var path = Path.Combine(_dir, "huge.jpg");
        using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write))
        {
            stream.Write(TestImages.Jpeg());
            stream.SetLength(ImageBytes.MaxLocalBytes + 1);
        }
        Assert.False(ImageBytes.TryReadFileHeader(path, out _));
        Assert.False(ImageBytes.TryValidateFile(path, out _));
    }

    // The cheap probe reads 256 KB and looks for EOI in the last 4 KB; files outside that shape must fall back to
    // the full validator rather than be rejected (a mod's JPEG with a large ICC profile, or trailing camera data).
    [Theory]
    [InlineData("large-profile")]
    [InlineData("trailing-data")]
    public void FileHeaderHelper_AcceptsWhateverTheFullValidatorAccepts(string kind)
    {
        var jpeg = TestImages.Jpeg(320, 200);
        byte[] bytes;
        if (kind == "large-profile")
        {
            // Five maximum-size APP2 segments (FF E2, length FFFF) between SOI and the rest of the file.
            var segment = new byte[2 + 0xFFFF];
            segment[0] = 0xFF; segment[1] = 0xE2; segment[2] = 0xFF; segment[3] = 0xFF;
            bytes = [.. jpeg.AsSpan(0, 2), .. Enumerable.Repeat(segment, 5).SelectMany(x => x), .. jpeg.AsSpan(2)];
            Assert.True(bytes.Length > ImageBytes.HeaderProbeBytes);
        }
        else bytes = [.. jpeg, .. new byte[8000]];

        var path = Path.Combine(_dir, kind + ".jpg");
        File.WriteAllBytes(path, bytes);
        Assert.True(ImageBytes.TryValidateFile(path, out var full));
        Assert.True(ImageBytes.TryReadFileHeader(path, out var probed));
        Assert.Equal(full, probed);
        Assert.Equal(new ImageInfo(".jpg", 320, 200), probed);
    }
}
