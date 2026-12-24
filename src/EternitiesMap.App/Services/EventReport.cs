using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;

namespace EternitiesMap.App.Services;

/// <summary>
/// One game event as a crash report line. Never translated: card ids, and player names in quotes so that the
/// redactor finds them whatever language the players use.
/// </summary>
internal static class EventReport
{
    public static string Line(GameEvent e) => $"{e.GetType().Name} {Detail(e)}".TrimEnd();

    private static string Detail(GameEvent e) => e switch
    {
        PlaneRevealed r => $"{r.Card.Id} at ({r.At.X},{r.At.Y})",
        Planeswalked w => $"{Ids(w.To)}{(w.Hellride ? " hellride" : "")}",
        PhenomenonEncountered p => p.Card.Id,
        CountersChanged c => $"{c.Card.Id} {c.From}->{c.To}",
        CountersReset c => c.Card.Id,
        CardsReturned c => $"{Ids(c.Cards)}{(c.Distant ? " distant" : "")}",
        ForcedPlaneswalk f => f.Source.Id,
        Reminder r => $"{r.Source.Id}{(r.MustAcknowledge ? " must-acknowledge" : "")}",
        ChaosRolled c => $"{c.Card.Id}{(c.Automated ? " automated" : "")}",
        TurnAdvanced t => $"\"{t.Player}\"{(t.Extra ? " extra" : "")}",
        PlayerRemoved p => $"\"{p.Player}\"",
        ExtraTurnGranted x => $"\"{x.Player}\"",
        ActivePlayerSet a => $"\"{a.Player}\"",
        CardMovedInDeck m => $"{m.Card.Id} {(m.ToTop ? "top" : "bottom")}",
        _ => "",
    };

    private static string Ids(IEnumerable<CardDef> cards) => string.Join(" + ", cards.Select(c => c.Id));
}
