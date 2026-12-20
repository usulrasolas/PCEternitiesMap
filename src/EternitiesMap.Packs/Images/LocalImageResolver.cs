using EternitiesMap.Core.Cards;

namespace EternitiesMap.Packs.Images;

public sealed class LocalImageResolver(PackCatalog catalog)
{
    /// <summary>Full path of the card's pack-local image, or null when it has none or the file isn't there (UI shows a placeholder).</summary>
    public string? Resolve(CardDef card)
    {
        if (card.ImagePath is null) return null;
        var packId = card.PackId;
        var pack = catalog.Find(packId);
        var source = catalog.SourceFor(packId);
        if (pack is null || source is null) return null;
        if (!source.FileExists(pack.Folder, card.ImagePath)) return null;
        return source.FullPath(pack.Folder, card.ImagePath);
    }
}
