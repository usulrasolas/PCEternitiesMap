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
}
