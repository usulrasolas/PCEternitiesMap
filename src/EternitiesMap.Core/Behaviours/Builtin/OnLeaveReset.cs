using EternitiesMap.Core.Cards;

namespace EternitiesMap.Core.Behaviours.Builtin;

internal sealed class OnLeaveReset(BehaviourParams p) : IBehaviour
{
    private readonly string _enabled = p.OptionalBoolOrSetting("enabled", "true");

    public void OnLeaveActive(IBehaviourContext ctx, CardDef self)
    {
        if (ctx.Setting(self, _enabled)) ctx.SetCounters(self, 0, CoreStrings.Reset_WalkedAway);
    }
}
