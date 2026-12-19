using EternitiesMap.Core.Cards;

namespace EternitiesMap.Core.Behaviours;

public sealed class BehaviourRegistry
{
    private readonly Dictionary<string, Func<BehaviourParams, IBehaviour>> _factories = [];

    /// <summary>Registers nothing yet; Tasks 7–9 add the built-in types.</summary>
    public static BehaviourRegistry CreateDefault() => new();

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
        var created = factory(p);
        if (p.Errors.Count > 0)
        {
            error = p.Errors[0];
            return false;
        }
        behaviour = created;
        error = null;
        return true;
    }
}
