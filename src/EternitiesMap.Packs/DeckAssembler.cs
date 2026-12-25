using System.Globalization;
using EternitiesMap.Core.Cards;
using EternitiesMap.Packs.Manifest;
using EternitiesMap.Packs.Settings;

namespace EternitiesMap.Packs;

/// <param name="Reason">Non-null exactly when <paramref name="Cards"/> is empty.</param>
public sealed record AssembledDeck(IReadOnlyList<CardDef> Cards, string? Reason)
{
    /// <summary><see cref="Reason"/> for the error card, whose text is English whatever the language.</summary>
    public string? ReasonInEnglish { get; init; }
}

public static class DeckAssembler
{
    private static AssembledDeck Refused(string key) =>
        new([], PackStrings.ResourceManager.GetString(key, CultureInfo.CurrentUICulture))
        {
            ReasonInEnglish = PackStrings.ResourceManager.GetString(key, CultureInfo.GetCultureInfo("en")),
        };

    /// <summary>
    /// Cards of enabled packs in catalog order, without those whose required option or standard kind toggle
    /// (include planes / include phenomena) is off.
    /// </summary>
    public static IReadOnlyList<CardDef> EnabledCards(PackCatalog catalog, ResolvedPackSettings settings)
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
                if (!settings.IsOptionOn(packId, StandardPackOptions.OptionIdFor(card.Kind))) continue;
                cards.Add(card);
            }
        }
        return cards;
    }

    /// <summary>
    /// <see cref="EnabledCards"/> as a deck. A deck without a plane cannot start a game, so it comes back empty with a reason.
    /// </summary>
    public static AssembledDeck Assemble(PackCatalog catalog, ResolvedPackSettings settings)
    {
        var cards = EnabledCards(catalog, settings);
        if (cards.Count == 0) return Refused(nameof(PackStrings.Deck_NothingEnabled));
        if (!cards.Any(c => c.Kind == CardKind.Plane)) return Refused(nameof(PackStrings.Deck_NoPlanes));
        return new AssembledDeck(cards, null);
    }
}
