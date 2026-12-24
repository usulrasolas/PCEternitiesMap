using EternitiesMap.Core.State;

namespace EternitiesMap.App.Presentation;

/// <summary>The (at most two-line) instruction shown to the player for the current engine state.</summary>
public static class StatusText
{
    public static string For(GameState state) => For(state.Pending, state.Turns?.Active);

    public static string For(Pending? pending, string? activePlayer) => pending switch
    {
        null when activePlayer is not null => string.Format(Strings.Status_TurnIdle, activePlayer),
        null => Strings.Status_Idle,
        ChoosingWalkTarget { HellrideTargets.Count: 0 } => Strings.Status_WalkTarget,
        ChoosingWalkTarget => Strings.Status_WalkTargetHellride,
        AcknowledgePhenomenon { Revealed.Count: > 0 } a => string.Format(Strings.Status_Merge, a.Phenomenon.Name),
        AcknowledgePhenomenon a => string.Format(Strings.Status_Phenomenon, a.Phenomenon.Name),
        PickOne p => string.Format(Strings.Status_Pick, p.Source.Name, p.Purpose),
        RevealResolve { Cards.Count: 1 } r => string.Format(Strings.Status_RevealOne, r.Source.Name),
        RevealResolve r => string.Format(Strings.Status_RevealAll, r.Source.Name, r.Cards.Count),
        ScryTop s => string.Format(Strings.Status_Scry, s.Source.Name, s.Card.Name),
        _ => throw new ArgumentOutOfRangeException(nameof(pending), pending, "Unmapped Pending type"),
    };
}
