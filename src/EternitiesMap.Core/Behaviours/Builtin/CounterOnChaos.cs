using EternitiesMap.Core.Cards;

namespace EternitiesMap.Core.Behaviours.Builtin;

internal sealed class CounterOnChaos(BehaviourParams p) : IBehaviour
{
    private readonly int _amount = p.RequiredInt("amount");

    public void OnChaos(IBehaviourContext ctx, CardDef self) =>
        ctx.AddCounters(self, _amount);
}
