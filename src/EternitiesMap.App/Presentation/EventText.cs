using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;

namespace EternitiesMap.App.Presentation;

/// <summary>Maps engine events to what the player is told; null means log-only noise.</summary>
public static class EventText
{
    public static PlayerMessage? For(GameEvent e) => e switch
    {
        PlaneRevealed { Card.Kind: CardKind.Phenomenon } r => Info(string.Format(Strings.Event_PhenomenonOnMap, r.Card.Name)),
        PlaneRevealed r => Info(string.Format(Strings.Event_Revealed, r.Card.Name)),
        Planeswalked { Hellride: true, To.Count: 2 } w => Info(string.Format(Strings.Event_HellrodeToTwo, w.To[0].Name, w.To[1].Name)),
        Planeswalked { Hellride: true } w => Info(string.Format(Strings.Event_HellrodeTo, Lists.And(w.To.Select(c => c.Name)))),
        Planeswalked { To.Count: 2 } w => Info(string.Format(Strings.Event_PlaneswalkedToTwo, w.To[0].Name, w.To[1].Name)),
        Planeswalked w => Info(string.Format(Strings.Event_PlaneswalkedTo, Lists.And(w.To.Select(c => c.Name)))),
        PhenomenonEncountered p => Info(string.Format(Strings.Event_Phenomenon, p.Card.Name)),
        CountersChanged c when string.IsNullOrWhiteSpace(c.Card.CounterName) =>
            Info(string.Format(Strings.Event_CountersUnnamed, c.Card.Name, c.To)),
        CountersChanged c => Info(string.Format(Strings.Event_Counters, c.Card.Name, c.To, c.Card.CounterName)),
        CountersReset c => Info(string.Format(Strings.Event_CountersReset, c.Card.Name, c.Reason)),
        CardsReturned { Distant: false } c => Info(Plural.Format(c.Cards.Count, Strings.Event_Returned_One, Strings.Event_Returned_Other)),
        CardsReturned c => Info(Plural.Format(c.Cards.Count, Strings.Event_DistantReturned_One, Strings.Event_DistantReturned_Other)),
        DeckShuffled => null,
        DeckEmptied => new PlayerMessage(Strings.Event_DeckEmptied, MessageKind.Warning),
        ForcedPlaneswalk f => new PlayerMessage(f.Message, MessageKind.Warning),
        Reminder r => new PlayerMessage(r.Text, r.MustAcknowledge ? MessageKind.MustAcknowledge : MessageKind.Info),
        ChaosRolled { Automated: true } => null,
        ChaosRolled c => Info(string.Format(Strings.Event_Chaos, c.Card.Name)),
        TurnAdvanced { Extra: true } t => Info(string.Format(Strings.Event_ExtraTurn, t.Player)),
        TurnAdvanced t => Info(string.Format(Strings.Event_Turn, t.Player)),
        PlayerRemoved p => Info(string.Format(Strings.Event_PlayerLeft, p.Player)),
        ExtraTurnGranted x => Info(string.Format(Strings.Event_ExtraTurnGranted, x.Player)),
        ActivePlayerSet a => Info(string.Format(Strings.Event_ActivePlayer, a.Player)),
        CardMovedInDeck { ToTop: true } m => Info(string.Format(Strings.Event_PutOnTop, m.Card.Name)),
        CardMovedInDeck m => Info(string.Format(Strings.Event_PutOnBottom, m.Card.Name)),
        WalkCancelled => Info(Strings.Event_WalkCancelled),
        UndoPerformed u => Info(string.Format(Strings.Event_Undid, u.Description)),
        _ => throw new ArgumentOutOfRangeException(nameof(e), e, "Unmapped GameEvent type"),
    };

    private static PlayerMessage Info(string text) => new(text, MessageKind.Info);
}
