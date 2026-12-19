namespace EternitiesMap.Core.Behaviours;

/// <summary>Wraps BehaviourDef.Params; records errors instead of throwing.</summary>
public sealed class BehaviourParams(string type, IReadOnlyDictionary<string, string> values)
{
    private readonly List<string> _errors = [];

    public IReadOnlyList<string> Errors => _errors;

    public string Required(string key)
    {
        if (values.TryGetValue(key, out var v)) return v;
        _errors.Add($"Behaviour \"{type}\" needs parameter \"{key}\"");
        return "";
    }

    public string Optional(string key, string fallback) => values.TryGetValue(key, out var v) ? v : fallback;

    public int RequiredInt(string key)
    {
        if (!values.TryGetValue(key, out var v))
        {
            _errors.Add($"Behaviour \"{type}\" needs parameter \"{key}\"");
            return 0;
        }
        if (!int.TryParse(v, System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out var n))
        {
            _errors.Add($"Behaviour \"{type}\": \"{key}\" must be a whole number");
            return 0;
        }
        return n;
    }
}
