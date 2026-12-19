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
        return ParseInt(key, v);
    }

    public int OptionalInt(string key, int fallback) =>
        values.TryGetValue(key, out var v) ? ParseInt(key, v) : fallback;

    /// <summary>Records an error when <paramref name="value"/> is below <paramref name="min"/>; returns the value.</summary>
    public int AtLeast(string key, int value, int min)
    {
        if (value < min) _errors.Add($"Behaviour \"{type}\": \"{key}\" must be at least {min}");
        return value;
    }

    private int ParseInt(string key, string v)
    {
        if (int.TryParse(v, System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out var n)) return n;
        _errors.Add($"Behaviour \"{type}\": \"{key}\" must be a whole number");
        return 0;
    }
}
