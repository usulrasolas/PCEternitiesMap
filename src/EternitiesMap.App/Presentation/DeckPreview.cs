using EternitiesMap.Core;
using EternitiesMap.Core.Cards;

namespace EternitiesMap.App.Presentation;

/// <summary>Deck sizes as the players see them: the start menu's preview and the board's cards-left counter.</summary>
public static class DeckPreview
{
    /// <summary>
    /// What a new game will deal from the enabled cards. Planes are always in the planar deck; phenomena are shuffled in
    /// (Official, OnMap), rolled from a separate pool (Classic) or not used (Off) — the same split as <see cref="Game"/>.
    /// </summary>
    public static string For(IReadOnlyList<CardDef> cards, PhenomenonMode mode)
    {
        if (cards.Count == 0) return Strings.Deck_NoCards;
        var planes = cards.Count(c => c.Kind == CardKind.Plane);
        var phenomena = cards.Count - planes;
        if (planes == 0) return Strings.Deck_NoPlanes;
        var planeCount = Plural.Format(planes, Strings.Count_Planes_One, Strings.Count_Planes_Other);
        var phenomenonCount = Plural.Format(phenomena, Strings.Count_Phenomena_One, Strings.Count_Phenomena_Other);
        return mode switch
        {
            PhenomenonMode.Official or PhenomenonMode.OnMap =>
                string.Format(Strings.Deck_InDeck, Plural.Format(cards.Count, Strings.Count_Cards_One, Strings.Count_Cards_Other), planeCount, phenomenonCount),
            PhenomenonMode.Classic =>
                string.Format(Strings.Deck_Classic, planeCount, phenomenonCount),
            _ => string.Format(Strings.Deck_Off, planeCount),
        };
    }

    /// <summary>The board's counter of cards still in the planar deck.</summary>
    public static string CardsLeft(int count) => count == 0
        ? Strings.Deck_LeftEmpty
        : string.Format(Strings.Deck_Left, Plural.Format(count, Strings.Count_Cards_One, Strings.Count_Cards_Other));
}
