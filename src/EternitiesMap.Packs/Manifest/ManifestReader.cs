using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace EternitiesMap.Packs.Manifest;

/// <summary>Reads a pack.json into a <see cref="PackManifest"/>. Never throws.</summary>
public static partial class ManifestReader
{
    private const int SupportedFormat = 1;

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*$")]
    private static partial Regex IdPattern();

    public static ManifestReadResult Read(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
            return ReadRoot(doc.RootElement);
        }
        catch (JsonException ex)
        {
            return new ManifestReadResult(null, "pack.json is not valid JSON: " + ex.Message);
        }
    }

    private static ManifestReadResult ReadRoot(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            return Fail("pack.json is not valid JSON: the top level must be an object");

        var id = Str(root, "id");
        var name = Str(root, "name");
        if (id is null) return Fail("pack.json is missing \"id\"");
        if (name is null) return Fail("pack.json is missing \"name\"");
        if (!root.TryGetProperty("formatVersion", out var fv) || fv.ValueKind != JsonValueKind.Number || !fv.TryGetInt32(out var format))
            return Fail("pack.json is missing \"formatVersion\"");
        if (format > SupportedFormat)
            return Fail($"Pack \"{id}\" needs a newer version of Eternities Map (format {format})");
        if (!IdPattern().IsMatch(id))
            return Fail($"Pack id \"{id}\" may only use lowercase letters, digits and dashes");

        var manifest = new PackManifest(
            format, id, name, Str(root, "description"), Bool(root, "defaultEnabled"),
            Items(root, "options", o => new PackOption(Str(o, "id") ?? "", Str(o, "label") ?? "", Bool(o, "default"))),
            Items(root, "settings", ReadSetting),
            Items(root, "cards", ReadCard));
        return new ManifestReadResult(manifest, null);
    }

    private static ManifestReadResult Fail(string error) => new(null, error);

    private static PackSettingDecl ReadSetting(JsonElement e)
    {
        var type = string.Equals(Str(e, "type"), "bool", StringComparison.OrdinalIgnoreCase) ? PackSettingType.Bool : PackSettingType.Int;
        var def = e.TryGetProperty("default", out var d) ? Scalar(d) ?? "" : "";
        return new PackSettingDecl(Str(e, "id") ?? "", Str(e, "label") ?? "", type, def, Int(e, "min"), Int(e, "max"));
    }

    private static CardEntry ReadCard(JsonElement e) => new(
        Str(e, "id") ?? "", Str(e, "name") ?? "", Str(e, "kind") ?? "plane", Str(e, "image"),
        Str(e, "scryfallId"), Str(e, "counterName"), Str(e, "requiresOption"), Str(e, "status"),
        Items(e, "behaviours", ReadBehaviour));

    private static BehaviourEntry ReadBehaviour(JsonElement e)
    {
        var parameters = new Dictionary<string, string>();
        foreach (var p in e.EnumerateObject())
        {
            if (p.Name == "type") continue;
            var v = Scalar(p.Value);
            if (v is not null) parameters[p.Name] = v;
        }
        return new BehaviourEntry(Str(e, "type") ?? "", parameters);
    }

    private static IReadOnlyList<T> Items<T>(JsonElement parent, string name, Func<JsonElement, T> read)
    {
        if (!parent.TryGetProperty(name, out var arr) || arr.ValueKind != JsonValueKind.Array) return [];
        return arr.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object).Select(read).ToList();
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static int? Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;

    private static string? Scalar(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString(),
        JsonValueKind.Number => v.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => null,
    };
}
