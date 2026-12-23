using EternitiesMap.Core.Cards;
using EternitiesMap.Packs;
using EternitiesMap.Packs.Images;

namespace EternitiesMap.App.Services;

/// <summary>
/// Resolves each card's image once (by card id) and keeps the result, including the placeholder,
/// so a broken file is not retried every frame. <paramref name="loadBitmap"/> returning null or throwing
/// yields the placeholder. One cache serves every game played with the same catalog and Scryfall setting; its owner disposes it.
/// </summary>
/// <param name="scryfall">The Scryfall image cache; null means local pack images only.</param>
/// <param name="useScryfall">Prefer a cached Scryfall image over the pack's own (spec §9).</param>
public sealed class ImageCache(PackCatalog catalog, Func<string, object?> loadBitmap, object placeholder,
    Action<string>? log = null, ScryfallDiskCache? scryfall = null, bool useScryfall = false) : IImageSource, IDisposable
{
    private readonly LocalImageResolver _local = new(catalog);
    private readonly ImageResolver? _resolver = scryfall is null ? null : new ImageResolver(new LocalImageResolver(catalog), scryfall);
    private readonly Dictionary<string, object> _cache = new(StringComparer.Ordinal);

    /// <summary>Card ids loaded so far, by normalised Scryfall id, so a newly saved image finds the cards showing it.</summary>
    private readonly Dictionary<Guid, HashSet<string>> _cardsByScryfallId = [];
    private readonly Dictionary<string, Guid> _scryfallByCardId = new(StringComparer.Ordinal);

    public event Action<string>? ImageChanged;

    /// <summary>Disposes every image this cache loaded (native bitmap memory); the shared placeholder is left alone.</summary>
    public void Dispose()
    {
        foreach (var image in _cache.Values) Release(image);
        _cache.Clear();
        _cardsByScryfallId.Clear();
        _scryfallByCardId.Clear();
    }

    public object Get(CardDef card)
    {
        if (_cache.TryGetValue(card.Id, out var cached)) return cached;
        var image = Load(card);
        _cache[card.Id] = image;
        if (card.ScryfallId is { } id && Guid.TryParse(id, out var guid))
        {
            if (!_cardsByScryfallId.TryGetValue(guid, out var ids)) _cardsByScryfallId[guid] = ids = new(StringComparer.Ordinal);
            ids.Add(card.Id);
            _scryfallByCardId[card.Id] = guid;
        }
        return image;
    }

    public bool IsPlaceholder(object image) => ReferenceEquals(image, placeholder);

    /// <summary>
    /// Disposes and forgets cached images that are no longer displayed, keeping the cache bounded by what the board
    /// currently shows. A later <see cref="Get"/> loads the card again if it returns.
    /// </summary>
    public void ReleaseUnused(IReadOnlySet<string> keepIds)
    {
        foreach (var cardId in _cache.Keys.Where(k => !keepIds.Contains(k)).ToList())
        {
            if (_cache.Remove(cardId, out var old)) Release(old);
            if (_scryfallByCardId.Remove(cardId, out var guid)
                && _cardsByScryfallId.TryGetValue(guid, out var ids))
            {
                ids.Remove(cardId);
                if (ids.Count == 0) _cardsByScryfallId.Remove(guid);
            }
        }
    }

    /// <summary>
    /// Drops the loaded images of cards with this Scryfall id and raises <see cref="ImageChanged"/> for each, so the
    /// next <see cref="Get"/> picks up the newly saved file. Nothing happens while Scryfall images are off.
    /// </summary>
    public void Invalidate(string scryfallId)
    {
        if (!useScryfall || !Guid.TryParse(scryfallId, out var guid) || !_cardsByScryfallId.Remove(guid, out var ids)) return;
        foreach (var cardId in ids)
        {
            _scryfallByCardId.Remove(cardId);
            if (_cache.Remove(cardId, out var old)) Release(old);
            ImageChanged?.Invoke(cardId);
        }
    }

    private void Release(object image)
    {
        if (!ReferenceEquals(image, placeholder) && image is IDisposable disposable) disposable.Dispose();
    }

    private object Load(CardDef card)
    {
        // Resolving touches the disk (pack folder listing, cache file validation) and can throw when a folder
        // becomes unreadable mid-game; like a failed decode, that must end in the placeholder, not in the caller.
        try { return LoadResolved(card); }
        catch (Exception ex)
        {
            log?.Invoke($"{card.Id}: image couldn't be resolved: {ex.Message}");
            return placeholder;
        }
    }

    private object LoadResolved(CardDef card)
    {
        var resolved = _resolver?.Resolve(card, useScryfall);
        if (resolved is { FromScryfall: true, Path: { } scryfallPath })
        {
            var downloaded = TryLoad(card, scryfallPath);
            if (downloaded is not null) return downloaded;
            // Header-valid but undecodable (or corrupt): drop it so the next download fetches a fresh copy.
            if (card.ScryfallId is { } id) scryfall?.Remove(id);
        }

        // Setting off, not downloaded yet, or the downloaded file couldn't be read: the pack's own image.
        var path = resolved is { FromScryfall: false } ? resolved.Path : _local.Resolve(card);
        if (path is null)
        {
            if (card.ImagePath is not null) log?.Invoke($"{card.Id}: image file \"{card.ImagePath}\" not found");
            return placeholder;
        }
        return TryLoad(card, path) ?? placeholder;
    }

    private object? TryLoad(CardDef card, string path)
    {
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
        return null;
    }
}
