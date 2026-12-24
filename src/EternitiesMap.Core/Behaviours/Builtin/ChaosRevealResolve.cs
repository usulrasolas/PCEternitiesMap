using EternitiesMap.Core.Cards;
using EternitiesMap.Core.State;

namespace EternitiesMap.Core.Behaviours.Builtin;

/// <summary>Reveals the top <c>count</c> cards (held out of the deck) until the players choose "done".</summary>
internal sealed class ChaosRevealResolve(BehaviourParams p) : IBehaviour
{
    private readonly int _count = p.AtLeast("count", p.RequiredInt("count"), 1);

    public int RequiredDeckCards => _count;
    public bool SetsPendingOnChaos => true;

    public void OnChaos(IBehaviourContext ctx, CardDef self)
    {
        var cards = new List<CardDef>();
        for (var i = 0; i < _count; i++) cards.Add(ctx.State.Deck.Draw());
        ctx.SetPending(new RevealResolve(self, cards.AsReadOnly()));
    }
}
