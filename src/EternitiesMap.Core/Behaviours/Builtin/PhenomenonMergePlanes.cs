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
        var planes = ctx.State.Deck.DrawPlanes(2);
        if (planes.Count < 2)
        {
            // Not enough planes to merge: put them back and resolve as a plain phenomenon.
            foreach (var plane in planes) ctx.State.Deck.PutBottom(plane);
            return false;
        }
        ctx.SetPending(new AcknowledgePhenomenon(self, planes));
        return true;
    }
}
