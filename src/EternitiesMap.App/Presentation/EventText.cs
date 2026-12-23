using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;

namespace EternitiesMap.App.Presentation;

/// <summary>Maps engine events to what the player is told; null means log-only noise.</summary>
public static class EventText
{
    public static PlayerMessage? For(GameEvent e) => e switch
    {
        PlaneRevealed { Card.Kind: CardKind.Phenomenon } r => Info($"Phenomenon {r.Card.Name} is on the map"),
        PlaneRevealed r => Info($"{r.Card.Name} revealed"),
        Planeswalked { Hellride: true } w => Info($"Hellrode to {string.Join(" and ", w.To.Select(c => c.Name))}"),
        Planeswalked { To.Count: 2 } w => Info($"Planeswalked to {w.To[0].Name} and {w.To[1].Name}"),
        Planeswalked w => Info($"Planeswalked to {string.Join(" and ", w.To.Select(c => c.Name))}"),
        PhenomenonEncountered p => Info($"Phenomenon: {p.Card.Name}"),
        CountersChanged c => Info($"{c.Card.Name}: {c.To} {(string.IsNullOrWhiteSpace(c.Card.CounterName) ? "counters" : c.Card.CounterName)}"),
        CountersReset c => Info($"{c.Card.Name}: counters reset ({c.Reason})"),
        CardsReturned { Distant: false } c => Info($"{c.Cards.Count} {(c.Cards.Count == 1 ? "card" : "cards")} returned to the deck"),
        CardsReturned c => Info($"{c.Cards.Count} distant {(c.Cards.Count == 1 ? "card" : "cards")} returned to the deck"),
        DeckShuffled => null,
        DeckEmptied => new PlayerMessage("The planar deck is empty — no new planes will appear", MessageKind.Warning),
        ForcedPlaneswalk f => new PlayerMessage(f.Message, MessageKind.Warning),
        Reminder r => new PlayerMessage(r.Text, r.MustAcknowledge ? MessageKind.MustAcknowledge : MessageKind.Info),
        ChaosRolled { Automated: true } => null,
        ChaosRolled c => Info($"Chaos on {c.Card.Name} — resolve its chaos ability"),
        TurnAdvanced { Extra: true } t => Info($"{t.Player} takes an extra turn"),
        TurnAdvanced t => Info($"{t.Player}'s turn"),
        PlayerRemoved p => Info($"{p.Player} left the game"),
        ExtraTurnGranted x => Info($"{x.Player} will take an extra turn next"),
        ActivePlayerSet a => Info($"{a.Player} is now the active player"),
        CardMovedInDeck m => Info($"{m.Card.Name} put on {(m.ToTop ? "top" : "bottom")} of the planar deck"),
        WalkCancelled => Info("Planeswalk cancelled"),
        UndoPerformed u => Info($"Undid: {u.Description}"),
        _ => throw new ArgumentOutOfRangeException(nameof(e), e, "Unmapped GameEvent type"),
    };

    private static PlayerMessage Info(string text) => new(text, MessageKind.Info);
}
