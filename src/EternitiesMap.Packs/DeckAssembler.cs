using EternitiesMap.Core.Cards;
using EternitiesMap.Packs.Settings;

namespace EternitiesMap.Packs;

/// <param name="Reason">Non-null exactly when <paramref name="Cards"/> is empty.</param>
public sealed record AssembledDeck(IReadOnlyList<CardDef> Cards, string? Reason);

public static class DeckAssembler
{
    private const string NothingEnabled = "No cards are enabled — turn on at least one card set";

    /// <summary>Enabled packs in catalog order; cards whose required option is off are dropped.</summary>
    public static AssembledDeck Assemble(PackCatalog catalog, ResolvedPackSettings settings)
    {
        var cards = new List<CardDef>();
        foreach (var entry in catalog.Packs)
        {
            var pack = entry.Pack;
            var packId = pack.Manifest.Id;
            if (!settings.IsPackEnabled(packId)) continue;
            foreach (var card in pack.Cards)
            {
                var localId = card.Id[(packId.Length + 1)..];
                if (pack.RequiredOptionByCardId.TryGetValue(localId, out var option)
                    && !settings.IsOptionOn(packId, option)) continue;
                cards.Add(card);
            }
        }
        return cards.Count == 0 ? new AssembledDeck([], NothingEnabled) : new AssembledDeck(cards, null);
    }
}
