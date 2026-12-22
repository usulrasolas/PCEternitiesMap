using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using EternitiesMap.App.Layout;
using EternitiesMap.App.Services;

namespace EternitiesMap.App.Tests.Services;

public sealed class BitmapLoaderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "emap-bmp-" + Guid.NewGuid().ToString("N"));

    public BitmapLoaderTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    private string Png(int width, int height)
    {
        var path = Path.Combine(_dir, $"{width}x{height}.png");
        using var bitmap = new RenderTargetBitmap(new PixelSize(width, height));
        bitmap.Save(path, PngBitmapEncoderOptions.Default);
        return path;
    }

    private static readonly Color Marker = Color.FromRgb(255, 0, 0);

    /// <summary>A white PNG with a red 10×10 marker in its top-left corner.</summary>
    private string MarkedPng(int width, int height)
    {
        var path = Path.Combine(_dir, $"marked-{width}x{height}.png");
        using var bitmap = new RenderTargetBitmap(new PixelSize(width, height));
        using (var ctx = bitmap.CreateDrawingContext(true))
        {
            ctx.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
            ctx.DrawRectangle(new SolidColorBrush(Marker), null, new Rect(0, 0, 10, 10));
        }
        bitmap.Save(path, PngBitmapEncoderOptions.Default);
        return path;
    }

    private static Color PixelAt(Bitmap bitmap, int x, int y)
    {
        // Copy through a known BGRA8888 target: the source bitmap's native channel order differs across platforms
        // (RGBA on macOS, BGRA on Windows/Linux).
        using var bgra = new WriteableBitmap(bitmap.PixelSize, bitmap.Dpi, PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var locked = bgra.Lock();
        bitmap.CopyPixels(locked);
        var pixel = new byte[4];
        System.Runtime.InteropServices.Marshal.Copy(
            IntPtr.Add(locked.Address, y * locked.RowBytes + x * 4), pixel, 0, 4);
        return Color.FromRgb(pixel[2], pixel[1], pixel[0]);
    }

    [AvaloniaFact]
    public void BitmapLoader_PortraitImage_RotatedClockwiseToLandscape()
    {
        using var bitmap = BitmapLoader.Load(MarkedPng(60, 84), 1000);
        Assert.Equal(new PixelSize(84, 60), bitmap.PixelSize);
        Assert.Equal(Marker, PixelAt(bitmap, 84 - 5, 5));
        Assert.Equal(Colors.White, PixelAt(bitmap, 5, 5));
    }

    [AvaloniaFact]
    public void BitmapLoader_LandscapeImage_Unchanged()
    {
        using var bitmap = BitmapLoader.Load(MarkedPng(84, 60), 1000);
        Assert.Equal(new PixelSize(84, 60), bitmap.PixelSize);
        Assert.Equal(Marker, PixelAt(bitmap, 5, 5));
        Assert.Equal(Colors.White, PixelAt(bitmap, 84 - 5, 5));
    }

    [AvaloniaFact]
    public void BitmapLoader_LargePortraitImage_LongSideLimited()
    {
        using var bitmap = BitmapLoader.Load(Png(1080, 1490), 1000);
        Assert.Equal(1000, bitmap.PixelSize.Width);
        Assert.InRange(bitmap.PixelSize.Height, 724, 726);
    }

    [AvaloniaFact]
    public void BitmapLoader_LargeImage_DecodedToMaxWidth()
    {
        using var bitmap = BitmapLoader.Load(Png(1490, 1080), 1000);
        Assert.Equal(1000, bitmap.PixelSize.Width);
        Assert.InRange(bitmap.PixelSize.Height, 724, 726);
    }

    [AvaloniaFact]
    public void BitmapLoader_LargeImage_DecodedToMaxCardWidth()
    {
        using var bitmap = BitmapLoader.Load(Png(2000, 1430), BitmapLoader.MaxCardWidth);
        Assert.Equal(1680, BitmapLoader.MaxCardWidth);
        Assert.Equal(1680, bitmap.PixelSize.Width);
        Assert.InRange(bitmap.PixelSize.Height, 1200, 1202);
    }

    [Fact]
    public void BitmapLoader_MaxCardWidth_Covers4KOverlay()
    {
        Assert.True(BitmapLoader.MaxCardWidth >= 0.55 * 2160 * BoardLayout.PlaneAspect,
            $"MaxCardWidth {BitmapLoader.MaxCardWidth} must cover the 4K single-card overlay width");
    }

    [AvaloniaFact]
    public void BitmapLoader_SmallImage_KeepsSize()
    {
        using var bitmap = BitmapLoader.Load(Png(500, 348), 1000);
        Assert.Equal(new PixelSize(500, 348), bitmap.PixelSize);
    }

    [AvaloniaFact]
    public void BitmapLoader_CardBack_IsLandscapeBitmap()
    {
        using var back = BitmapLoader.CardBack();
        Assert.True(back.PixelSize.Width > back.PixelSize.Height);
    }

    private string Jpeg(int width, int height)
    {
        var path = Path.Combine(_dir, $"jpeg-{width}x{height}.jpg");
        using var bitmap = new RenderTargetBitmap(new PixelSize(width, height));
        using (var ctx = bitmap.CreateDrawingContext(true))
            ctx.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
        bitmap.Save(path, JpegBitmapEncoderOptions.Default);
        return path;
    }

    private string WriteImage(string name, byte[] bytes)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [AvaloniaFact]
    public void BitmapLoader_ValidJpeg_DecodedAndScaled()
    {
        using var bitmap = BitmapLoader.Load(Jpeg(1490, 1080), 1000);
        Assert.Equal(1000, bitmap.PixelSize.Width);
        Assert.InRange(bitmap.PixelSize.Height, 723, 727);
    }

    [AvaloniaFact]
    public void BitmapLoader_ValidPortraitJpeg_RotatedClockwise()
    {
        using var bitmap = BitmapLoader.Load(Jpeg(60, 84), 1000);
        Assert.Equal(new PixelSize(84, 60), bitmap.PixelSize);
    }

    [Theory]
    [InlineData("html")]
    [InlineData("short")]
    [InlineData("header-only-jpeg")]
    [InlineData("header-only-png")]
    [InlineData("truncated-png")]
    [InlineData("oversize-dimension")]
    [InlineData("oversize-pixels")]
    public void BitmapLoader_InvalidHeaderOrTruncated_RejectedBeforeDecode(string kind)
    {
        var bytes = kind switch
        {
            "html" => "<html>not an image</html>"u8.ToArray(),
            "short" => new byte[] { 0xFF, 0xD8 },
            "header-only-jpeg" => TestImageBytes.JpegHeaderOnly(100, 100),
            "header-only-png" => TestImageBytes.PngHeaderOnly(100, 100),
            "truncated-png" => TestImageBytes.PngMissingIend(100, 100),
            "oversize-dimension" => TestImageBytes.Jpeg(20000, 100),
            _ => TestImageBytes.Jpeg(10000, 10000),
        };
        var path = WriteImage(kind + ".jpg", bytes);
        Assert.Throws<InvalidDataException>(() => BitmapLoader.Load(path, 1000));
    }

    [Fact]
    public void BitmapLoader_OversizeFile_RejectedByLengthCap()
    {
        var path = WriteImage("huge.jpg", TestImageBytes.Jpeg());
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Write))
            stream.SetLength(12 * 1024 * 1024 + 1);
        Assert.Throws<InvalidDataException>(() => BitmapLoader.Load(path, 1000));
    }
}

/// <summary>Structurally valid synthetic image bytes for rejection/fallback tests (not decodable by Skia).</summary>
internal static class TestImageBytes
{
    public static byte[] Jpeg(int width = 100, int height = 100)
    {
        using var ms = new MemoryStream();
        WriteJpegHeader(ms, width, height);
        ms.Write([0xFF, 0xDA, 0x00, 0x0C, 0x03, 0x01, 0x00, 0x02, 0x11, 0x03, 0x11, 0x00, 0x3F, 0x00]);
        ms.Write([0x12, 0x34, 0xFF, 0xD9]);
        return ms.ToArray();
    }

    public static byte[] JpegHeaderOnly(int width = 100, int height = 100)
    {
        using var ms = new MemoryStream();
        WriteJpegHeader(ms, width, height);
        return ms.ToArray();
    }

    private static void WriteJpegHeader(MemoryStream ms, int width, int height)
    {
        ms.Write([0xFF, 0xD8]);
        ms.Write([0xFF, 0xC0, 0x00, 0x11, 0x08, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width]);
        ms.Write([0x03, 0x01, 0x22, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01]);
    }

    public static byte[] PngHeaderOnly(int width = 100, int height = 100)
    {
        using var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        ms.Write([0x00, 0x00, 0x00, 0x0D]);
        ms.Write("IHDR"u8);
        ms.Write([(byte)(width >> 24), (byte)(width >> 16), (byte)(width >> 8), (byte)width]);
        ms.Write([(byte)(height >> 24), (byte)(height >> 16), (byte)(height >> 8), (byte)height]);
        ms.Write([0x08, 0x02, 0x00, 0x00, 0x00]);
        ms.Write([0, 0, 0, 0]); // CRC (not checked by the header parser)
        return ms.ToArray();
    }

    public static byte[] PngMissingIend(int width = 100, int height = 100)
    {
        using var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        ms.Write([0x00, 0x00, 0x00, 0x0D]);
        ms.Write("IHDR"u8);
        ms.Write([(byte)(width >> 24), (byte)(width >> 16), (byte)(width >> 8), (byte)width]);
        ms.Write([(byte)(height >> 24), (byte)(height >> 16), (byte)(height >> 8), (byte)height]);
        ms.Write([0x08, 0x02, 0x00, 0x00, 0x00]);
        ms.Write([0, 0, 0, 0]);
        // IDAT with 4 zero data bytes, no IEND.
        ms.Write([0x00, 0x00, 0x00, 0x04]);
        ms.Write("IDAT"u8);
        ms.Write([0, 0, 0, 0]);
        ms.Write([0, 0, 0, 0]);
        return ms.ToArray();
    }
}
