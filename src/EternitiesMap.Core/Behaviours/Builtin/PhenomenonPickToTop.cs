using EternitiesMap.Core.Cards;
using EternitiesMap.Core.State;

namespace EternitiesMap.Core.Behaviours.Builtin;

/// <summary>
/// Reveals cards from the top of the planar deck until <c>reveal</c> planes are found (held out of the deck);
/// phenomena met on the way go to the bottom, as the card text says. The players pick one plane to go on top,
/// the rest go to the bottom in revealed order. The engine resolves the PickOne and resumes the planeswalk.
/// Only planes are offered, so the plane put on top is the next card drawn and the walk completes.
/// </summary>
internal sealed class PhenomenonPickToTop(BehaviourParams p) : IBehaviour
{
    private readonly int _reveal = p.AtLeast("reveal", p.OptionalInt("reveal", 5), 1);

    public int RequiredDeckCards => _reveal;
    public int RequiredDeckCardsForChaos => 0;

    public bool OnEncounteredAsPhenomenon(IBehaviourContext ctx, CardDef self)
    {
        // With no plane to find, DrawPlanes turns the whole deck over once, which leaves its order unchanged.
        var cards = ctx.State.Deck.DrawPlanes(_reveal);
        if (cards.Count == 0) return false;
        ctx.SetPending(new PickOne(self, "Choose the plane to put on top of the planar deck", cards.AsReadOnly()));
        return true;
    }
}
