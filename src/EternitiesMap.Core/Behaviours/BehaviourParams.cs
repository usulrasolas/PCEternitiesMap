namespace EternitiesMap.Core.Behaviours;

/// <summary>Wraps BehaviourDef.Params; records errors instead of throwing.</summary>
public sealed class BehaviourParams(string type, IReadOnlyDictionary<string, string> values)
{
    private readonly List<string> _errors = [];
    private readonly HashSet<string> _accessed = new(StringComparer.Ordinal);

    public IReadOnlyList<string> Errors => _errors;

    /// <summary>Keys present in <c>values</c> that no accessor ever requested, in definition order.</summary>
    public IEnumerable<string> UnknownKeys => values.Keys.Where(k => !_accessed.Contains(k));

    public string Required(string key)
    {
        _accessed.Add(key);
        if (values.TryGetValue(key, out var v)) return v;
        _errors.Add($"Behaviour \"{type}\" needs parameter \"{key}\"");
        return "";
    }

    /// <summary>Like <see cref="Required"/>, but also rejects a present value that is empty or whitespace.</summary>
    public string RequiredNonBlank(string key)
    {
        _accessed.Add(key);
        if (!values.TryGetValue(key, out var v))
        {
            _errors.Add($"Behaviour \"{type}\" needs parameter \"{key}\"");
            return "";
        }
        if (string.IsNullOrWhiteSpace(v))
        {
            _errors.Add($"Behaviour \"{type}\": \"{key}\" must not be blank");
            return "";
        }
        return v;
    }

    public string Optional(string key, string fallback)
    {
        _accessed.Add(key);
        return values.TryGetValue(key, out var v) ? v : fallback;
    }

    public int RequiredInt(string key)
    {
        _accessed.Add(key);
        if (!values.TryGetValue(key, out var v))
        {
            _errors.Add($"Behaviour \"{type}\" needs parameter \"{key}\"");
            return 0;
        }
        return ParseInt(key, v);
    }

    public int OptionalInt(string key, int fallback)
    {
        _accessed.Add(key);
        return values.TryGetValue(key, out var v) ? ParseInt(key, v) : fallback;
    }

    /// <summary>Records an error when <paramref name="value"/> is below <paramref name="min"/>; returns the value.</summary>
    public int AtLeast(string key, int value, int min)
    {
        if (value < min) _errors.Add($"Behaviour \"{type}\": \"{key}\" must be at least {min}");
        return value;
    }

    /// <summary>Records a caller-formatted behaviour error.</summary>
    public void Reject(string message) => _errors.Add($"Behaviour \"{type}\": {message}");

    /// <summary>A whole number or a <c>setting:</c> reference; validates the literal at load time.</summary>
    public string RequiredIntOrSetting(string key)
    {
        _accessed.Add(key);
        if (!values.TryGetValue(key, out var v))
        {
            _errors.Add($"Behaviour \"{type}\" needs parameter \"{key}\"");
            return "";
        }
        return CheckIntOrSetting(key, v);
    }

    public string OptionalIntOrSetting(string key, string fallback)
    {
        _accessed.Add(key);
        return values.TryGetValue(key, out var v) ? CheckIntOrSetting(key, v) : fallback;
    }

    /// <summary>true/false or a <c>setting:</c> reference; validates the literal at load time.</summary>
    public string OptionalBoolOrSetting(string key, string fallback)
    {
        _accessed.Add(key);
        if (!values.TryGetValue(key, out var v)) return fallback;
        if (v.StartsWith("setting:", StringComparison.Ordinal)) return v;
        if (v is not ("true" or "false")) _errors.Add($"Behaviour \"{type}\": \"{key}\" must be true or false");
        return v;
    }

    private string CheckIntOrSetting(string key, string v)
    {
        if (v.StartsWith("setting:", StringComparison.Ordinal)) return v;
        if (!int.TryParse(v, System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out _))
            _errors.Add($"Behaviour \"{type}\": \"{key}\" must be a whole number");
        return v;
    }

    private int ParseInt(string key, string v)
    {
        if (int.TryParse(v, System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out var n)) return n;
        _errors.Add($"Behaviour \"{type}\": \"{key}\" must be a whole number");
        return 0;
    }
}
