using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using EternitiesMap.Packs.Images;

namespace EternitiesMap.App.Services;

/// <summary>Loads card images for <see cref="ImageCache"/>, keeping memory reasonable for a full catalog.</summary>
public static class BitmapLoader
{
    /// <summary>
    /// Card images are never shown wider than this; larger files are decoded down to it. 1680 px covers the
    /// ~1660 px maximum card display at 3840×2160 (the single-card overlay and 4× board zoom).
    /// </summary>
    public const int MaxCardWidth = 1680;

    private static readonly Uri CardBackUri = new("avares://EternitiesMap.App/Assets/card-back.jpg");

    /// <summary>
    /// Decodes <paramref name="path"/>, scaled down so its long side is at most <paramref name="maxWidth"/> pixels.
    /// Portrait images (Scryfall stores Planechase cards rotated 90° counter-clockwise) are rotated 90° clockwise so
    /// every caller gets an upright landscape bitmap; landscape images are returned as decoded.
    /// The header is validated before the single decode so bomb dimensions/oversized files never reach the decoder.
    /// </summary>
    public static Bitmap Load(string path, int maxWidth)
    {
        if (maxWidth <= 0) throw new ArgumentOutOfRangeException(nameof(maxWidth));
        if (!ImageBytes.TryReadFileHeader(path, out var info, ImageBytes.MaxLocalBytes))
            throw new InvalidDataException($"Image '{path}' is not a valid JPEG/PNG within the size and pixel limits.");

        var portrait = info.IsPortrait;
        var longSide = Math.Max(info.Width, info.Height);
        if (!portrait && longSide <= maxWidth) return new Bitmap(path);

        Bitmap decoded;
        if (longSide <= maxWidth) decoded = new Bitmap(path);
        else
        {
            using var stream = File.OpenRead(path);
            decoded = portrait
                ? Bitmap.DecodeToHeight(stream, maxWidth, BitmapInterpolationMode.HighQuality)
                : Bitmap.DecodeToWidth(stream, maxWidth, BitmapInterpolationMode.HighQuality);
        }
        if (!portrait) return decoded;
        using (decoded) return RotateClockwise(decoded);
    }

    private static Bitmap RotateClockwise(Bitmap source)
    {
        var (w, h) = (source.PixelSize.Width, source.PixelSize.Height);
        var target = new RenderTargetBitmap(new PixelSize(h, w));
        try
        {
            using (var ctx = target.CreateDrawingContext(true))
            using (ctx.PushTransform(new Matrix(0, 1, -1, 0, h, 0)))
                ctx.DrawImage(source, new Rect(0, 0, w, h));
            return target;
        }
        catch
        {
            target.Dispose();
            throw;
        }
    }

    /// <summary>The card back shown (with the card's name drawn over it) for a card without a usable image.</summary>
    public static Bitmap CardBack()
    {
        using var stream = AssetLoader.Open(CardBackUri);
        return new Bitmap(stream);
    }
}
