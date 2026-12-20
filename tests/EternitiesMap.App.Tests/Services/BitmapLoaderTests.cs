using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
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

    [AvaloniaFact]
    public void BitmapLoader_LargeImage_DecodedToMaxWidth()
    {
        using var bitmap = BitmapLoader.Load(Png(1490, 1080), 1000);
        Assert.Equal(1000, bitmap.PixelSize.Width);
        Assert.InRange(bitmap.PixelSize.Height, 724, 726);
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
