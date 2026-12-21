using EternitiesMap.Core.Cards;

namespace EternitiesMap.Core.Behaviours.Builtin;

/// <summary>Forces a planeswalk when the active card's counters reach <c>count</c>; a count of 0 or less disables it.</summary>
internal sealed class ThresholdPlaneswalk(BehaviourParams p) : IBehaviour
{
    private readonly string _count = p.RequiredIntOrSetting("count");
    private readonly string _resetAfter = p.OptionalBoolOrSetting("resetAfter", "true");

    /// <summary>Fires on any increase that leaves the counters at or above the threshold, if a planeswalk is possible.</summary>
    public void OnCounterChanged(IBehaviourContext ctx, CardDef self, int from, int to)
    {
        if (ctx.State.Pending is not null) return;
        if (!ctx.State.Active.Contains(self)) return;
        var count = ctx.SettingInt(self, _count);
        if (count <= 0 || to <= from || to < count) return;
        var before = ctx.State.Pending;
        ctx.RequestPlaneswalk();
        if (ReferenceEquals(ctx.State.Pending, before)) return;
        ctx.Emit(new Events.ForcedPlaneswalk(self, ctx.Format("{card} has {counters} {counterName} — planeswalk now", self)));
    }

    public void OnLeaveActive(IBehaviourContext ctx, CardDef self)
    {
        var count = ctx.SettingInt(self, _count);
        if (count > 0 && ctx.GetCounters(self) >= count && ctx.Setting(self, _resetAfter))
            ctx.SetCounters(self, 0, "Planeswalked away");
    }
}
