using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.State;

namespace EternitiesMap.Core.Behaviours;

public interface IBehaviourContext
{
    GameState State { get; }
    int GetCounters(CardDef card);

    /// <summary>Emits CountersReset (resetReason given and value 0) or CountersChanged, then notifies the card's behaviours.</summary>
    void SetCounters(CardDef card, int value, string? resetReason = null);

    /// <summary>Adds <paramref name="delta"/> to the card's counters, saturating at the int range instead of wrapping.</summary>
    void AddCounters(CardDef card, int delta) =>
        SetCounters(card, (int)Math.Clamp((long)GetCounters(card) + delta, int.MinValue, int.MaxValue));

    void Emit(GameEvent e);
    void SetPending(Pending pending);

    /// <summary>Null when the tracker is off.</summary>
    string? ActivePlayer { get; }

    /// <summary>Replaces {card} {counters} {counterName} {player}.</summary>
    string Format(string template, CardDef card);

    /// <summary>"true"/"false" or "setting:&lt;id&gt;" via IPackSettings for the card's pack. Missing or unparsable gives false.</summary>
    bool Setting(CardDef card, string valueOrRef);

    /// <summary>Whole number or "setting:&lt;id&gt;". Missing or unparsable gives 0.</summary>
    int SettingInt(CardDef card, string valueOrRef);

    /// <summary>Sets Pending = ChoosingWalkTarget (same as BeginWalk); no-op when a step is already pending.</summary>
    void RequestPlaneswalk();
}
