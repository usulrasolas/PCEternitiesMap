using EternitiesMap.Core.State;

namespace EternitiesMap.App.Presentation;

/// <summary>The (at most two-line) instruction shown to the player for the current engine state.</summary>
public static class StatusText
{
    public static string For(GameState state) => For(state.Pending, state.Turns?.Active);

    public static string For(Pending? pending, string? activePlayer) => pending switch
    {
        null when activePlayer is not null => $"{activePlayer}'s turn — Planeswalk, roll Chaos, or Next turn (tap a card to see it larger)",
        null => "Planeswalk or roll Chaos (tap a card to see it larger)",
        ChoosingWalkTarget { HellrideTargets.Count: 0 } => "Planeswalk: tap a glowing plane",
        ChoosingWalkTarget => "Planeswalk: tap a glowing plane (diagonals = hellride)",
        AcknowledgePhenomenon { Revealed.Count: > 0 } a => $"{a.Phenomenon.Name}: both planes will be active — tap Continue",
        AcknowledgePhenomenon a => $"Phenomenon: {a.Phenomenon.Name} — resolve it, then tap Continue",
        PickOne p => $"{p.Source.Name}: {p.Purpose}",
        RevealResolve { Cards.Count: 1 } r => $"{r.Source.Name}: resolve the revealed plane's chaos ability, then tap Done",
        RevealResolve r => $"{r.Source.Name}: resolve all {r.Cards.Count} chaos abilities in any order, then tap Done",
        ScryTop s => $"{s.Source.Name}: keep {s.Card.Name} on top or put it on the bottom?",
        _ => throw new ArgumentOutOfRangeException(nameof(pending), pending, "Unmapped Pending type"),
    };
}
