using EternitiesMap.Core.Behaviours.Builtin;
using EternitiesMap.Core.Cards;

namespace EternitiesMap.Core.Behaviours;

public sealed class BehaviourRegistry
{
    private readonly Dictionary<string, Func<BehaviourParams, IBehaviour>> _factories = [];

    /// <summary>Registry with the built-in behaviour types.</summary>
    public static BehaviourRegistry CreateDefault()
    {
        var r = new BehaviourRegistry();
        r.Register("counterOnChaos", p => new CounterOnChaos(p));
        r.Register("counterOnUpkeep", p => new CounterOnUpkeep(p));
        r.Register("counterOnEnter", p => new CounterOnEnter(p));
        r.Register("thresholdPlaneswalk", p => new ThresholdPlaneswalk(p));
        r.Register("onLeaveReset", p => new OnLeaveReset(p));
        r.Register("onLeaveReminder", p => new OnLeaveReminder(p));
        r.Register("chaosReminder", p => new ChaosReminder(p));
        r.Register("chaosRevealResolve", p => new ChaosRevealResolve(p));
        r.Register("chaosScryTop", p => new ChaosScryTop(p));
        r.Register("chaosPlaneswalkThenChaos", p => new ChaosPlaneswalkThenChaos(p));
        r.Register("persistUntilPlaneswalk", _ => new PersistUntilPlaneswalk());
        r.Register("phenomenonPickToTop", p => new PhenomenonPickToTop(p));
        r.Register("phenomenonMergePlanes", _ => new PhenomenonMergePlanes());
        return r;
    }

    public void Register(string type, Func<BehaviourParams, IBehaviour> factory) => _factories[type] = factory;

    public IReadOnlyCollection<string> KnownTypes => _factories.Keys;

    public bool TryCreate(BehaviourDef def, out IBehaviour? behaviour, out string? error)
    {
        behaviour = null;
        if (!_factories.TryGetValue(def.Type, out var factory))
        {
            error = $"Unknown behaviour \"{def.Type}\"";
            return false;
        }
        var p = new BehaviourParams(def.Type, def.Params);
        IBehaviour? created;
        try { created = factory(p); }
        catch (Exception ex)
        {
            error = $"Behaviour \"{def.Type}\": {ex.Message}";
            return false;
        }
        if (p.Errors.Count > 0)
        {
            error = p.Errors[0];
            return false;
        }
        if (created is null)
        {
            error = $"Behaviour \"{def.Type}\" returned null";
            return false;
        }
        if (p.UnknownKeys.FirstOrDefault() is { } unknown)
        {
            error = $"Behaviour \"{def.Type}\": unknown parameter \"{unknown}\"";
            return false;
        }
        behaviour = created;
        error = null;
        return true;
    }
}
