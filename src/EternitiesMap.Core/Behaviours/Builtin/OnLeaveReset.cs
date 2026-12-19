using EternitiesMap.Core.Cards;

namespace EternitiesMap.Core.Behaviours.Builtin;

internal sealed class OnLeaveReset(BehaviourParams p) : IBehaviour
{
    private readonly string _enabled = p.Optional("enabled", "true");

    public void OnLeaveActive(IBehaviourContext ctx, CardDef self)
    {
        if (ctx.Setting(self, _enabled)) ctx.SetCounters(self, 0, "Planeswalked away");
    }
}
