using EternitiesMap.Core.Cards;

namespace EternitiesMap.Packs.Images;

/// <summary>Path null → placeholder.</summary>
public sealed record ResolvedImage(string? Path, bool FromScryfall, bool WantsDownload);

/// <summary>Spec §9 order. Off: local → placeholder. On: cached Scryfall → local → placeholder, flagging missing downloads.</summary>
public sealed class ImageResolver(LocalImageResolver local, ScryfallDiskCache cache)
{
    public ResolvedImage Resolve(CardDef card, bool useScryfall)
    {
        var localPath = local.Resolve(card);
        if (!useScryfall) return new ResolvedImage(localPath, false, false);

        if (card.ScryfallId is not { } id || !Guid.TryParse(id, out _))
            return new ResolvedImage(localPath, false, false);

        var cached = cache.PathFor(id);
        return cached is not null
            ? new ResolvedImage(cached, true, false)
            : new ResolvedImage(localPath, false, true);
    }
}
