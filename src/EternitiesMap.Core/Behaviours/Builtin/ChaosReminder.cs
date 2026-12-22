using EternitiesMap.Core.Cards;

namespace EternitiesMap.Core.Behaviours.Builtin;

internal sealed class ChaosReminder(BehaviourParams p) : IBehaviour
{
    private readonly string _message = p.RequiredNonBlank("message");

    public void OnChaos(IBehaviourContext ctx, CardDef self) =>
        ctx.Emit(new Events.Reminder(self, ctx.Format(_message, self), false));
}
