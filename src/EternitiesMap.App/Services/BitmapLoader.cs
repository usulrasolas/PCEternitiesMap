using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace EternitiesMap.App.Services;

/// <summary>Loads card images for <see cref="ImageCache"/>, keeping memory reasonable for a full catalog.</summary>
public static class BitmapLoader
{
    /// <summary>Card images are never shown wider than this; larger files are decoded down to it.</summary>
    public const int MaxCardWidth = 1000;

    private static readonly Uri CardBackUri = new("avares://EternitiesMap.App/Assets/card-back.jpg");

    /// <summary>Decodes <paramref name="path"/>, scaled down to <paramref name="maxWidth"/> pixels wide when larger.</summary>
    public static Bitmap Load(string path, int maxWidth)
    {
        var bitmap = new Bitmap(path);
        if (bitmap.PixelSize.Width <= maxWidth) return bitmap;
        bitmap.Dispose();
        using var stream = File.OpenRead(path);
        return Bitmap.DecodeToWidth(stream, maxWidth, BitmapInterpolationMode.HighQuality);
    }

    /// <summary>The card back shown (with the card's name drawn over it) for a card without a usable image.</summary>
    public static Bitmap CardBack()
    {
        using var stream = AssetLoader.Open(CardBackUri);
        return new Bitmap(stream);
    }
}
