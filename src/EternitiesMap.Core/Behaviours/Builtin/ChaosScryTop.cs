using EternitiesMap.Core.Cards;
using EternitiesMap.Core.State;

namespace EternitiesMap.Core.Behaviours.Builtin;

/// <summary>Looks at the top card; the players choose to keep it on top or put it on the bottom.</summary>
internal sealed class ChaosScryTop : IBehaviour
{
    public ChaosScryTop(BehaviourParams p)
    {
        if (p.RequiredInt("count") != 1)
            throw new ArgumentException("\"count\" must be 1");
    }

    public int RequiredDeckCards => 1;

    public void OnChaos(IBehaviourContext ctx, CardDef self) =>
        ctx.SetPending(new ScryTop(self, ctx.State.Deck.Peek()!));
}
