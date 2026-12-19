using EternitiesMap.Core.Cards;

namespace EternitiesMap.Core.Behaviours.Builtin;

internal sealed class ThresholdPlaneswalk(BehaviourParams p) : IBehaviour
{
    private readonly string _count = p.Required("count");
    private readonly string _resetAfter = p.Optional("resetAfter", "true");

    /// <summary>Fires on any increase that leaves the counters at or above the threshold, if a planeswalk is possible.</summary>
    public void OnCounterChanged(IBehaviourContext ctx, CardDef self, int from, int to)
    {
        if (to <= from || to < ctx.SettingInt(self, _count)) return;
        var before = ctx.State.Pending;
        ctx.RequestPlaneswalk();
        if (ReferenceEquals(ctx.State.Pending, before)) return;
        ctx.Emit(new Events.ForcedPlaneswalk(self, ctx.Format("{card} has {counters} {counterName} — planeswalk now", self)));
    }

    public void OnLeaveActive(IBehaviourContext ctx, CardDef self)
    {
        if (ctx.GetCounters(self) >= ctx.SettingInt(self, _count) && ctx.Setting(self, _resetAfter))
            ctx.SetCounters(self, 0, "Planeswalked away");
    }
}
