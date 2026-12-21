using EternitiesMap.Core.Cards;

namespace EternitiesMap.Core.Behaviours.Builtin;

internal sealed class CounterOnEnter(BehaviourParams p) : IBehaviour
{
    private readonly int _amount = p.RequiredInt("amount");
    private readonly string? _message = p.Optional("message", "") is { Length: > 0 } m ? m : null;

    public void OnEnterActive(IBehaviourContext ctx, CardDef self)
    {
        ctx.SetCounters(self, ctx.GetCounters(self) + _amount);
        if (_message is not null) ctx.Emit(new Events.Reminder(self, ctx.Format(_message, self), false));
    }
}
