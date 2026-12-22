using EternitiesMap.Core.Cards;
using EternitiesMap.Core.State;

namespace EternitiesMap.Core.Behaviours.Builtin;

/// <summary>
/// Reveals the top <c>reveal</c> cards of the planar deck (held out of the deck); the players pick one to
/// go on top, the rest go to the bottom in revealed order. The engine resolves the PickOne and resumes the planeswalk.
/// </summary>
internal sealed class PhenomenonPickToTop(BehaviourParams p) : IBehaviour
{
    private readonly int _reveal = p.AtLeast("reveal", p.OptionalInt("reveal", 5), 1);

    public int RequiredDeckCards => _reveal;
    public int RequiredDeckCardsForChaos => 0;

    public bool OnEncounteredAsPhenomenon(IBehaviourContext ctx, CardDef self)
    {
        var cards = new List<CardDef>();
        for (var i = 0; i < _reveal && ctx.State.Deck.Count > 0; i++) cards.Add(ctx.State.Deck.Draw());
        if (cards.Count == 0) return false;
        ctx.SetPending(new PickOne(self, "Choose the plane to put on top of the planar deck", cards));
        return true;
    }
}
