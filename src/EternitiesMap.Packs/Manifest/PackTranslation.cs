using System.Text.Json;

namespace EternitiesMap.Packs.Manifest;

/// <summary>
/// One language's entry in a pack.json's optional <c>strings</c> block. Anything missing stays English.
/// Counter names and messages are keyed by their English text, the rest by id.
/// </summary>
public sealed record PackTranslation(
    string? Name,
    string? Description,
    IReadOnlyDictionary<string, string> Options,
    IReadOnlyDictionary<string, string> Settings,
    IReadOnlyDictionary<string, string> Counters,
    IReadOnlyDictionary<string, string> Messages)
{
    /// <summary>
    /// The entry for <paramref name="language"/> (two letters); null when the pack has none. What can't be used is
    /// named in <paramref name="warnings"/> and left out: a translation must never stop a pack from loading.
    /// </summary>
    internal static PackTranslation? Read(JsonElement root, string language, List<string> warnings)
    {
        if (!root.TryGetProperty("strings", out var all) || all.ValueKind == JsonValueKind.Null) return null;
        if (all.ValueKind != JsonValueKind.Object) return Wrong<PackTranslation>(warnings, "strings", "an object");
        if (!all.TryGetProperty(language, out var entry)) return null;
        var path = "strings." + language;
        if (entry.ValueKind != JsonValueKind.Object) return Wrong<PackTranslation>(warnings, path, "an object");
        return new PackTranslation(
            Text(entry, "name", path, warnings),
            Text(entry, "description", path, warnings),
            Map(entry, "options", path, warnings),
            Map(entry, "settings", path, warnings),
            Map(entry, "counters", path, warnings),
            Map(entry, "messages", path, warnings));
    }

    private static T? Wrong<T>(List<string> warnings, string path, string expected) where T : class
    {
        if (warnings.Count < ManifestReader.MaxWarnings) warnings.Add($"{path}: expected {expected}");
        return null;
    }

    private static string? Text(JsonElement parent, string name, string path, List<string> warnings)
    {
        if (!parent.TryGetProperty(name, out var e)) return null;
        return e.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(e.GetString())
            ? e.GetString()
            : Wrong<string>(warnings, $"{path}.{name}", "text");
    }

    private static IReadOnlyDictionary<string, string> Map(JsonElement parent, string name, string path, List<string> warnings)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!parent.TryGetProperty(name, out var e)) return map;
        if (e.ValueKind != JsonValueKind.Object)
        {
            Wrong<string>(warnings, $"{path}.{name}", "an object");
            return map;
        }
        foreach (var property in e.EnumerateObject())
            if (Text(e, property.Name, $"{path}.{name}", warnings) is { } value) map[property.Name] = value;
        return map;
    }
}
