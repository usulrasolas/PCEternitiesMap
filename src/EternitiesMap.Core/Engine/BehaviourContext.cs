using System.Globalization;
using System.Text.RegularExpressions;
using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Settings;
using EternitiesMap.Core.State;

namespace EternitiesMap.Core.Engine;

/// <summary>Behaviour context for one action in progress; <paramref name="events"/> is that action's event list.</summary>
internal sealed partial class BehaviourContext(
    GameState state,
    List<GameEvent> events,
    IPackSettings packSettings,
    IReadOnlyDictionary<string, IReadOnlyList<IBehaviour>> behaviours,
    string? activePlayer) : IBehaviourContext
{
    private const int MaxHookDepth = 8;
    private int _hookDepth;

    public GameState State => state;
    public string? ActivePlayer => activePlayer;

    public int GetCounters(CardDef card) => state.GetCounters(card);

    public void SetCounters(CardDef card, int value, string? resetReason = null)
    {
        var from = state.GetCounters(card);
        if (from == value) return;
        state.SetCounters(card, value);
        events.Add(resetReason is not null && value == 0
            ? new CountersReset(card, resetReason)
            : new CountersChanged(card, from, value));

        if (_hookDepth >= MaxHookDepth || !behaviours.TryGetValue(card.Id, out var list)) return;
        _hookDepth++;
        try
        {
            foreach (var b in list) b.OnCounterChanged(this, card, from, value);
        }
        finally { _hookDepth--; }
    }

    public void Emit(GameEvent e) => events.Add(e);

    public void SetPending(Pending pending) => state.Pending = pending;

    public string Format(string template, CardDef card) =>
        Placeholder().Replace(template, m => m.Value switch
        {
            "{card}" => card.Name,
            "{counters}" => state.GetCounters(card).ToString(CultureInfo.InvariantCulture),
            "{counterName}" => !string.IsNullOrWhiteSpace(card.CounterName) ? card.CounterName! : CoreStrings.Text_Counters,
            _ => activePlayer ?? CoreStrings.Text_ActivePlayer,
        });

    [GeneratedRegex(@"\{(card|counters|counterName|player)\}")]
    private static partial Regex Placeholder();

    public bool Setting(CardDef card, string valueOrRef) => Resolve(card, valueOrRef) switch
    {
        { } v when v.Equals("true", StringComparison.OrdinalIgnoreCase) => true,
        _ => false,
    };

    public int SettingInt(CardDef card, string valueOrRef) =>
        int.TryParse(Resolve(card, valueOrRef), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : 0;

    public void RequestPlaneswalk()
    {
        if (state.Pending is not null) return;
        var (targets, hellride) = WalkEngine.ComputeTargets(state);
        if (targets.Count == 0 && hellride.Count == 0) return;
        state.Pending = new ChoosingWalkTarget(targets, hellride);
    }

    private string? Resolve(CardDef card, string valueOrRef)
    {
        const string prefix = "setting:";
        return valueOrRef.StartsWith(prefix, StringComparison.Ordinal)
            ? packSettings.Get(card.PackId, valueOrRef[prefix.Length..])
            : valueOrRef;
    }
}
