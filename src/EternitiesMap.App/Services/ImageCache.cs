using EternitiesMap.Core.Cards;
using EternitiesMap.Packs;
using EternitiesMap.Packs.Images;

namespace EternitiesMap.App.Services;

/// <summary>
/// Resolves each card's image once (by card id) and keeps the result, including the placeholder,
/// so a broken file is not retried every frame. <paramref name="loadBitmap"/> returning null or throwing
/// yields the placeholder. One cache serves every game played with the same catalog; its owner disposes it.
/// </summary>
public sealed class ImageCache(PackCatalog catalog, Func<string, object?> loadBitmap, object placeholder,
    Action<string>? log = null) : IImageSource, IDisposable
{
    /// <summary>Disposes every image this cache loaded (native bitmap memory); the shared placeholder is left alone.</summary>
    public void Dispose()
    {
        foreach (var image in _cache.Values)
            if (!ReferenceEquals(image, placeholder) && image is IDisposable disposable) disposable.Dispose();
        _cache.Clear();
    }

    private readonly LocalImageResolver _resolver = new(catalog);
    private readonly Dictionary<string, object> _cache = new(StringComparer.Ordinal);

    public object Get(CardDef card)
    {
        if (_cache.TryGetValue(card.Id, out var cached)) return cached;
        var image = Load(card);
        _cache[card.Id] = image;
        return image;
    }

    public bool IsPlaceholder(object image) => ReferenceEquals(image, placeholder);

    private object Load(CardDef card)
    {
        var path = _resolver.Resolve(card);
        if (path is null)
        {
            if (card.ImagePath is not null) log?.Invoke($"{card.Id}: image file \"{card.ImagePath}\" not found");
            return placeholder;
        }
        try
        {
            var bitmap = loadBitmap(path);
            if (bitmap is not null) return bitmap;
            log?.Invoke($"{card.Id}: image \"{path}\" couldn't be loaded");
        }
        catch (Exception ex)
        {
            log?.Invoke($"{card.Id}: image \"{path}\" couldn't be loaded: {ex.Message}");
        }
        return placeholder;
    }
}
