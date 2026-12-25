namespace EternitiesMap.Core.Cards;

public sealed record CardDef(
    string Id,
    string Name,
    CardKind Kind,
    string? CounterName,
    IReadOnlyList<BehaviourDef> Behaviours,
    string? ImagePath = null,
    string? ScryfallId = null)
{
    /// <summary>Behaviour types that read or change a card's counters.</summary>
    private static readonly HashSet<string> CounterBehaviourTypes = new(StringComparer.Ordinal)
    {
        "counterOnChaos", "counterOnUpkeep", "counterOnEnter", "thresholdPlaneswalk", "onLeaveReset", "onLeaveReminder",
    };

    /// <summary>True when the card declares a counter or has a behaviour that reads or changes counters.</summary>
    public bool UsesCounters =>
        !string.IsNullOrWhiteSpace(CounterName) || Behaviours.Any(BehaviourUsesCounters);

    private static bool BehaviourUsesCounters(BehaviourDef behaviour) =>
        CounterBehaviourTypes.Contains(behaviour.Type)
        || behaviour.Params.Values.Any(v =>
            v.Contains("{counters}", StringComparison.Ordinal) ||
            v.Contains("{counterName}", StringComparison.Ordinal));

    /// <summary>False when the card's counters have no name of their own (none, "counter" or "counters").</summary>
    public bool HasNamedCounter =>
        !string.IsNullOrWhiteSpace(CounterName) && !CounterName.Equals("counter", StringComparison.OrdinalIgnoreCase)
        && !CounterName.Equals("counters", StringComparison.OrdinalIgnoreCase);

    /// <summary>Text before the first ':' of <see cref="Id"/>.</summary>
    public string PackId
    {
        get
        {
            var i = Id.IndexOf(':');
            return i < 0 ? Id : Id[..i];
        }
    }
}
