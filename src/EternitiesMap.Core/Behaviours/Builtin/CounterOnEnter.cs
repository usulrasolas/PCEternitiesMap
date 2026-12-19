using EternitiesMap.Core.Cards;

namespace EternitiesMap.Core.Behaviours.Builtin;

internal sealed class CounterOnEnter(BehaviourParams p) : IBehaviour
{
    private readonly int _amount = p.RequiredInt("amount");

    public void OnEnterActive(IBehaviourContext ctx, CardDef self) =>
        ctx.SetCounters(self, ctx.GetCounters(self) + _amount);
}
