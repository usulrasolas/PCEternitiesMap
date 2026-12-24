using EternitiesMap.Core.Cards;

namespace EternitiesMap.Core.Behaviours;

/// <summary>
/// A card's behaviour threw. The engine has put the game back as it was before the action and has switched that
/// card's behaviours off for the rest of the game (<see cref="Game.Quarantined"/>), so the same action can be tried
/// again without hitting the same bug. <see cref="Exception.InnerException"/> is what the behaviour threw.
/// </summary>
public sealed class BehaviourFailedException(CardDef card, string hook, Exception inner)
    : Exception($"{card.Name} [{card.Id}] failed in {hook}: {inner.Message}", inner)
{
    /// <summary>The card whose behaviour threw.</summary>
    public CardDef Card { get; } = card;

    /// <summary>The hook that was running, e.g. "OnChaos".</summary>
    public string Hook { get; } = hook;
}
