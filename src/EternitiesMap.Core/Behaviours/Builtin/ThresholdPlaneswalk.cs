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
        ctx.Emit(new Events.ForcedPlaneswalk(self, ForcedMessage(ctx, self)));
    }

    /// <summary>
    /// "A has 3 charge counters — planeswalk now"; an unnamed card says "counters" without duplicating it.
    /// Counter names are inserted literally (placeholders inside them are not expanded).
    /// </summary>
    private static string ForcedMessage(IBehaviourContext ctx, CardDef self)
    {
        var card = ctx.Format("{card}", self);
        var counters = ctx.Format("{counters}", self);
        var counterName = ctx.Format("{counterName}", self);
        var unnamed = string.IsNullOrWhiteSpace(self.CounterName)
            || counterName.Equals("counter", StringComparison.OrdinalIgnoreCase)
            || counterName.Equals("counters", StringComparison.OrdinalIgnoreCase);
        return unnamed
            ? string.Format(CoreStrings.Forced_Unnamed, card, counters)
            : string.Format(CoreStrings.Forced_Named, card, counters, counterName);
    }

    public void OnLeaveActive(IBehaviourContext ctx, CardDef self)
    {
        var count = ctx.SettingInt(self, _count);
        if (count > 0 && ctx.GetCounters(self) >= count && ctx.Setting(self, _resetAfter))
            ctx.SetCounters(self, 0, CoreStrings.Reset_WalkedAway);
    }
}
