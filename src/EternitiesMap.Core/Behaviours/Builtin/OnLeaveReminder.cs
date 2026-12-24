using EternitiesMap.Core.Cards;

namespace EternitiesMap.Core.Behaviours.Builtin;

internal sealed class OnLeaveReminder(BehaviourParams p) : IBehaviour
{
    private readonly string _message = p.RequiredNonBlank("message");
    private readonly string _onlyIfCounters = p.OptionalBoolOrSetting("onlyIfCounters", "true");
    private readonly string _resetAfter = p.OptionalBoolOrSetting("resetAfter", "true");

    public void OnLeaveActive(IBehaviourContext ctx, CardDef self)
    {
        if (ctx.GetCounters(self) > 0 || !ctx.Setting(self, _onlyIfCounters))
            ctx.Emit(new Events.Reminder(self, ctx.Format(_message, self), true));
        if (ctx.Setting(self, _resetAfter)) ctx.SetCounters(self, 0, CoreStrings.Reset_WalkedAway);
    }
}
