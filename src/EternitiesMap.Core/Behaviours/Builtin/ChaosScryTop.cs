using EternitiesMap.Core.Cards;
using EternitiesMap.Core.State;

namespace EternitiesMap.Core.Behaviours.Builtin;

/// <summary>Looks at the top card; the players choose to keep it on top or put it on the bottom.</summary>
internal sealed class ChaosScryTop : IBehaviour
{
    public ChaosScryTop(BehaviourParams p)
    {
        var count = p.RequiredInt("count");
        if (p.Errors.Count == 0 && count != 1) p.Reject("\"count\" must be 1");
    }

    public int RequiredDeckCards => 1;
    public bool SetsPendingOnChaos => true;

    public void OnChaos(IBehaviourContext ctx, CardDef self)
    {
        if (ctx.State.Deck.Peek() is { } card) ctx.SetPending(new ScryTop(self, card));
    }
}
