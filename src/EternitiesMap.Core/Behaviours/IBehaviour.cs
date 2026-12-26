using EternitiesMap.Core.Cards;

namespace EternitiesMap.Core.Behaviours;

public interface IBehaviour
{
    /// <summary>Deck cards the behaviour needs; used for chaos refusal and phenomenon eligibility.</summary>
    int RequiredDeckCards => 0;

    /// <summary>Deck cards this behaviour's chaos ability needs; phenomenon-only behaviours need none.</summary>
    int RequiredDeckCardsForChaos => RequiredDeckCards;

    void OnChaos(IBehaviourContext ctx, CardDef self) { }
    void OnUpkeep(IBehaviourContext ctx, CardDef self) { }
    void OnEnterActive(IBehaviourContext ctx, CardDef self) { }
    void OnLeaveActive(IBehaviourContext ctx, CardDef self) { }
    void OnCounterChanged(IBehaviourContext ctx, CardDef self, int from, int to) { }

    /// <summary>Runs after a pending step resolves, for active cards that deferred something while it was open.</summary>
    void OnStepResolved(IBehaviourContext ctx, CardDef self) { }

    /// <summary>Returns true when the behaviour set its own Pending.</summary>
    bool OnEncounteredAsPhenomenon(IBehaviourContext ctx, CardDef self) => false;

    bool PersistsUntilPlaneswalk => false;

    /// <summary>True when <see cref="OnChaos"/> may set a Pending (so it must not run over another pending step).</summary>
    bool SetsPendingOnChaos => false;
}
