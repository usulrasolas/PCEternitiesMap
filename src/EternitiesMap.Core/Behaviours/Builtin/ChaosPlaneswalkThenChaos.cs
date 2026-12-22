using EternitiesMap.Core.Cards;

namespace EternitiesMap.Core.Behaviours.Builtin;

/// <summary>Reminds the players, then asks for a planeswalk (the "then chaos again" part is played by the table).</summary>
internal sealed class ChaosPlaneswalkThenChaos(BehaviourParams p) : IBehaviour
{
    private readonly string _message = p.RequiredNonBlank("message");

    public bool SetsPendingOnChaos => true;

    public void OnChaos(IBehaviourContext ctx, CardDef self)
    {
        ctx.Emit(new Events.Reminder(self, ctx.Format(_message, self), false));
        ctx.RequestPlaneswalk();
    }
}
