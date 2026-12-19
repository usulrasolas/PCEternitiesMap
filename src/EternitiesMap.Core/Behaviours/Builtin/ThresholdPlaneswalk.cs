using EternitiesMap.Core.Cards;

namespace EternitiesMap.Core.Behaviours.Builtin;

internal sealed class ThresholdPlaneswalk(BehaviourParams p) : IBehaviour
{
    private readonly string _count = p.Required("count");
    private readonly string _resetAfter = p.Optional("resetAfter", "true");

    /// <summary>Fires when the counters cross up to the threshold, not on every change above it.</summary>
    public void OnCounterChanged(IBehaviourContext ctx, CardDef self, int from, int to)
    {
        var count = ctx.SettingInt(self, _count);
        if (from >= count || to < count) return;
        ctx.Emit(new Events.ForcedPlaneswalk(self, ctx.Format("{card} has {counters} {counterName} — planeswalk now", self)));
        ctx.RequestPlaneswalk();
    }

    public void OnLeaveActive(IBehaviourContext ctx, CardDef self)
    {
        if (ctx.GetCounters(self) >= ctx.SettingInt(self, _count) && ctx.Setting(self, _resetAfter))
            ctx.SetCounters(self, 0, "Planeswalked away");
    }
}
