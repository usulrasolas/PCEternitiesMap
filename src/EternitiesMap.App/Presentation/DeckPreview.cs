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
        if (cards.Count == 0) return "Planar deck: no cards — turn on at least one card set";
        var planes = cards.Count(c => c.Kind == CardKind.Plane);
        var phenomena = cards.Count - planes;
        if (planes == 0) return "Planar deck: no planes — turn on at least one card set with planes";
        return mode switch
        {
            PhenomenonMode.Official or PhenomenonMode.OnMap =>
                $"Planar deck: {Count(cards.Count, "card", "cards")} ({Count(planes, "plane", "planes")}, {Count(phenomena, "phenomenon", "phenomena")})",
            PhenomenonMode.Classic =>
                $"Planar deck: {Count(planes, "plane", "planes")} · {Count(phenomena, "phenomenon", "phenomena")} rolled separately (Classic)",
            _ => $"Planar deck: {Count(planes, "plane", "planes")} · phenomena off",
        };
    }

    /// <summary>The board's counter of cards still in the planar deck.</summary>
    public static string CardsLeft(int count) => count == 0 ? "Deck: empty" : $"Deck: {Count(count, "card", "cards")}";

    private static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
}
