using EternitiesMap.Core;
using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;

namespace EternitiesMap.App.Presentation;

/// <summary>
/// Which error card stands in for a card the engine switched off because its behaviour threw
/// (<see cref="Game.Quarantined"/>). The first card to fail in a game gets the "invalid" plane or phenomenon card;
/// any later one gets the "critical" card, which tells the players to end the game: one broken card is a bug in
/// that card, two suggest something wider.
/// </summary>
public static class StandIns
{
    /// <summary>The stand-in for <paramref name="card"/>; null when the card is not switched off.</summary>
    public static ErrorCard? For(Game game, CardDef card)
    {
        var quarantined = game.Quarantined;
        for (var i = 0; i < quarantined.Count; i++)
            if (quarantined[i].Id == card.Id) return ErrorCards.Get(CardId(card.Kind, i));
        return null;
    }

    /// <summary>The error card id for the <paramref name="order"/>-th (0-based) card to fail in a game.</summary>
    public static string CardId(CardKind kind, int order) => (kind, order) switch
    {
        (CardKind.Phenomenon, 0) => ErrorCards.InvalidPhenomenon,
        (CardKind.Phenomenon, _) => ErrorCards.CriticalPhenomenon,
        (_, 0) => ErrorCards.InvalidPlane,
        _ => ErrorCards.CriticalPlanar,
    };

    /// <summary>What the error notice says when <paramref name="failure"/>'s card has just been switched off.</summary>
    public static string Details(BehaviourFailedException failure, ErrorCard standIn, bool starting = false)
    {
        var name = failure.Card.Name;
        var what = failure.InnerException?.Message ?? failure.Message;
        var undone = starting
            ? "the game was started again without its abilities"
            : "the action was cancelled and the game was put back as it was before it";
        var next = standIn.Severity >= ErrorSeverity.Fatal
            ? "This is not the first card to fail in this game: please end the game and report it."
            : "You can keep playing and try the action again. Please report it.";
        // The error first: it becomes the title of a bug report.
        return $"{name} failed ({failure.Hook}): {what} — {undone}. {name} is replaced by “{standIn.Name}” for the rest "
            + $"of this game: it stays where it is, but its abilities no longer run. {next}";
    }
}
