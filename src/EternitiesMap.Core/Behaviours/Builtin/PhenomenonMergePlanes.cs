using EternitiesMap.Core.Cards;
using EternitiesMap.Core.State;

namespace EternitiesMap.Core.Behaviours.Builtin;

/// <summary>
/// Reveals two planes (held out of the deck); on "continue" the engine places both at the walk target
/// and both become active.
/// </summary>
internal sealed class PhenomenonMergePlanes : IBehaviour
{
    public int RequiredDeckCards => 2;
    public int RequiredDeckCardsForChaos => 0;

    public bool OnEncounteredAsPhenomenon(IBehaviourContext ctx, CardDef self)
    {
        // Not enough planes to merge: resolve as a plain phenomenon WITHOUT touching the deck. The redraw chain's
        // draw budget relies on phenomena already met staying behind every card still to be drawn; DrawPlanes
        // rotates the deck, which would bring them back to the front.
        if (ctx.State.Deck.Cards.Count(c => c.Kind == CardKind.Plane) < 2) return false;
        var planes = ctx.State.Deck.DrawPlanes(2);
        ctx.SetPending(new AcknowledgePhenomenon(self, planes.AsReadOnly()));
        return true;
    }
}
