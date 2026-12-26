using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;

namespace EternitiesMap.Core.Engine;

/// <summary>
/// Wraps one behaviour of one card. Whatever the behaviour throws leaves as a <see cref="BehaviourFailedException"/>
/// naming the card, so the game knows which card to switch off. Once the card is switched off
/// (<paramref name="isOff"/>), every hook does nothing and every requirement is the default: the card stays where
/// it is, as a plain card with no abilities.
/// </summary>
internal sealed class GuardedBehaviour(CardDef card, IBehaviour inner, Func<bool> isOff) : IBehaviour
{
    internal IBehaviour Inner => inner;

    public int RequiredDeckCards => Get(() => inner.RequiredDeckCards, 0, nameof(RequiredDeckCards));
    public int RequiredDeckCardsForChaos => Get(() => inner.RequiredDeckCardsForChaos, 0, nameof(RequiredDeckCardsForChaos));
    public bool PersistsUntilPlaneswalk => Get(() => inner.PersistsUntilPlaneswalk, false, nameof(PersistsUntilPlaneswalk));
    public bool SetsPendingOnChaos => Get(() => inner.SetsPendingOnChaos, false, nameof(SetsPendingOnChaos));

    public void OnChaos(IBehaviourContext ctx, CardDef self) => Run(() => inner.OnChaos(ctx, self), nameof(OnChaos));
    public void OnUpkeep(IBehaviourContext ctx, CardDef self) => Run(() => inner.OnUpkeep(ctx, self), nameof(OnUpkeep));
    public void OnEnterActive(IBehaviourContext ctx, CardDef self) => Run(() => inner.OnEnterActive(ctx, self), nameof(OnEnterActive));
    public void OnLeaveActive(IBehaviourContext ctx, CardDef self) => Run(() => inner.OnLeaveActive(ctx, self), nameof(OnLeaveActive));

    public void OnCounterChanged(IBehaviourContext ctx, CardDef self, int from, int to) =>
        Run(() => inner.OnCounterChanged(ctx, self, from, to), nameof(OnCounterChanged));

    public void OnStepResolved(IBehaviourContext ctx, CardDef self) => Run(() => inner.OnStepResolved(ctx, self), nameof(OnStepResolved));

    public bool OnEncounteredAsPhenomenon(IBehaviourContext ctx, CardDef self) =>
        Get(() => inner.OnEncounteredAsPhenomenon(ctx, self), false, nameof(OnEncounteredAsPhenomenon));

    private void Run(Action hook, string name) => Get(() => { hook(); return true; }, true, name);

    private T Get<T>(Func<T> hook, T whenOff, string name)
    {
        if (isOff()) return whenOff;
        try { return hook(); }
        // A hook can reach another card's hook (changing its counters, say): the failure belongs to the innermost card.
        catch (Exception ex) when (ex is not BehaviourFailedException)
        {
            throw new BehaviourFailedException(card, name, ex);
        }
    }
}
