using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace EternitiesMap.Packs.Manifest;

/// <summary>Reads a pack.json into a <see cref="PackManifest"/>. Never throws.</summary>
public static partial class ManifestReader
{
    private const int SupportedFormat = 1;

    public const int MaxManifestBytes = 4 * 1024 * 1024;
    public const int MaxCards = 5000;
    public const int MaxOptions = 512;
    public const int MaxSettings = 512;
    public const int MaxBehavioursPerCard = 64;
    public const int MaxWarnings = 2000;

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9-]*\z")]
    private static partial Regex IdPattern();

    public static ManifestReadResult Read(string json)
    {
        if (json is null) return Fail("pack.json is not valid JSON: no content");
        if (json.Length > MaxManifestBytes)
            return Fail($"pack.json is too large (maximum {MaxManifestBytes / (1024 * 1024)} MB)");
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
            return ReadRoot(doc.RootElement);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            // InvalidOperationException: GetString()/property names throw on an unpaired surrogate escape
            // (e.g. "\ud800"), which Parse itself accepts.
            return Fail("pack.json is not valid JSON: " + ex.Message);
        }
    }

    private static ManifestReadResult ReadRoot(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            return Fail("pack.json is not valid JSON: the top level must be an object");

        var w = new List<string>();
        var id = root.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String ? idEl.GetString() : null;
        var name = root.TryGetProperty("name", out var nameEl) && nameEl.ValueKind == JsonValueKind.String ? nameEl.GetString() : null;
        if (id is null) return Fail("pack.json is missing \"id\"");
        if (name is null) return Fail("pack.json is missing \"name\"");
        if (string.IsNullOrWhiteSpace(name)) return Fail("pack.json \"name\" must not be empty");
        if (!root.TryGetProperty("formatVersion", out var fv) || fv.ValueKind != JsonValueKind.Number)
            return Fail("pack.json is missing \"formatVersion\"");
        if (!fv.TryGetDouble(out var raw) || raw != Math.Floor(raw) || raw < 1)
            return Fail("pack.json \"formatVersion\" must be a whole number of 1 or more");
        if (raw > SupportedFormat)
        {
            var shown = TryWhole(fv, out var big) ? big.ToString(CultureInfo.InvariantCulture) : fv.GetRawText();
            return Fail($"Pack \"{id}\" needs a newer version of Eternities Map (format {shown})");
        }
        var format = (int)raw;
        if (!IdPattern().IsMatch(id))
            return Fail($"Pack id \"{id}\" may only use lowercase letters, digits and dashes");

        var limitError = CheckCount(root, "options", MaxOptions)
            ?? CheckCount(root, "settings", MaxSettings)
            ?? CheckCount(root, "cards", MaxCards);
        if (limitError is not null) return Fail(limitError);

        var manifest = new PackManifest(
            format, id, name, Str(root, "description", "description", w), Bool(root, "defaultEnabled", "defaultEnabled", w),
            Items(root, "options", w, ReadOption),
            Items(root, "settings", w, ReadSetting),
            Items(root, "cards", w, ReadCard))
        {
            Translation = PackTranslation.Read(root, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, w),
        };
        return new ManifestReadResult(manifest, null, w);
    }

    private static string? CheckCount(JsonElement root, string name, int max)
    {
        if (root.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array
            && array.GetArrayLength() > max)
            return $"pack.json has too many {name} (maximum {max})";
        return null;
    }

    private static ManifestReadResult Fail(string error) => new(null, error, []);

    private static PackOption ReadOption(JsonElement e, string path, List<string> w) => new(
        Str(e, "id", path + ".id", w) ?? "", Str(e, "label", path + ".label", w) ?? "",
        Bool(e, "default", path + ".default", w), Str(e, "parent", path + ".parent", w));

    private static PackSettingDecl ReadSetting(JsonElement e, string path, List<string> w)
    {
        var typeText = Str(e, "type", path + ".type", w);
        var type = typeText switch
        {
            "bool" => PackSettingType.Bool,
            "int" => PackSettingType.Int,
            _ => PackSettingType.Unknown,
        };
        var def = "";
        if (Present(e, "default", out var d))
        {
            var sc = Scalar(d);
            if (sc is null) Warn(w, path + ".default: expected a single value"); else def = sc;
        }
        return new PackSettingDecl(Str(e, "id", path + ".id", w) ?? "", Str(e, "label", path + ".label", w) ?? "", type, def,
            Int(e, "min", path + ".min", w), Int(e, "max", path + ".max", w));
    }

    private static CardEntry ReadCard(JsonElement e, string path, int index, List<string> w)
    {
        // Read fields in their documented order so reader warnings stay deterministically ordered.
        var id = Str(e, "id", path + ".id", w) ?? "";
        var name = Str(e, "name", path + ".name", w) ?? "";
        var kind = Str(e, "kind", path + ".kind", w) ?? "";
        var image = Str(e, "image", path + ".image", w);
        var scryfallId = Str(e, "scryfallId", path + ".scryfallId", w);
        var counterName = Str(e, "counterName", path + ".counterName", w);
        var requiresOption = RawIfWrongType(e, "requiresOption", path + ".requiresOption", w);
        var status = RawIfWrongType(e, "status", path + ".status", w);
        var behaviours = ReadCardBehaviours(e, path, w, out var malformed, out var tooMany);
        return new CardEntry(id, name, kind, image, scryfallId, counterName, requiresOption, status,
            behaviours, malformed, index, RequiresOptionMalformed(e), tooMany);
    }

    private static IReadOnlyList<BehaviourEntry> ReadCardBehaviours(JsonElement card, string path, List<string> w,
        out bool malformed, out bool tooMany)
    {
        malformed = BehavioursMalformed(card);
        tooMany = false;
        if (!Present(card, "behaviours", out var b)) return [];
        if (b.ValueKind != JsonValueKind.Array)
        {
            Warn(w, $"{path}.behaviours: expected a list");
            return [];
        }
        if (b.GetArrayLength() > MaxBehavioursPerCard)
        {
            tooMany = true;
            Warn(w, $"{path}.behaviours: too many behaviours (maximum {MaxBehavioursPerCard})");
            return [];
        }
        var result = new List<BehaviourEntry>();
        var i = 0;
        foreach (var item in b.EnumerateArray())
        {
            var index = i++;
            var itemPath = $"{path}.behaviours[{index}]";
            if (item.ValueKind != JsonValueKind.Object)
            {
                Warn(w, itemPath + ": expected an object");
                continue;
            }
            result.Add(ReadBehaviour(item, itemPath, w));
        }
        return result;
    }

    /// <summary>Present (not null) but not a list whose every entry is an object.</summary>
    private static bool BehavioursMalformed(JsonElement card) =>
        Present(card, "behaviours", out var b)
        && (b.ValueKind != JsonValueKind.Array || b.EnumerateArray().Any(x => x.ValueKind != JsonValueKind.Object));

    /// <summary>Present (not null) but not a string.</summary>
    private static bool RequiresOptionMalformed(JsonElement card) =>
        Present(card, "requiresOption", out var r) && r.ValueKind != JsonValueKind.String;

    private static BehaviourEntry ReadBehaviour(JsonElement e, string path, List<string> w)
    {
        var parameters = new Dictionary<string, string>();
        foreach (var p in e.EnumerateObject())
        {
            if (p.Name == "type") continue;
            var v = Scalar(p.Value);
            if (v is null) Warn(w, $"{path}.{p.Name}: expected a single value");
            else parameters[p.Name] = v;
        }
        return new BehaviourEntry(Str(e, "type", path + ".type", w) ?? "", parameters);
    }

    private static IReadOnlyList<T> Items<T>(JsonElement parent, string name, List<string> w,
        Func<JsonElement, string, int, List<string>, T> read, string prefix = "")
    {
        if (!Present(parent, name, out var arr)) return [];
        if (arr.ValueKind != JsonValueKind.Array)
        {
            Warn(w, $"{prefix}{name}: expected a list");
            return [];
        }
        var result = new List<T>();
        var i = 0;
        foreach (var item in arr.EnumerateArray())
        {
            var index = i++;
            var path = $"{prefix}{name}[{index}]";
            if (item.ValueKind != JsonValueKind.Object) Warn(w, path + ": expected an object");
            else result.Add(read(item, path, index, w));
        }
        return result;
    }

    private static IReadOnlyList<T> Items<T>(JsonElement parent, string name, List<string> w,
        Func<JsonElement, string, List<string>, T> read, string prefix = "") =>
        Items(parent, name, w, (e, p, _, ww) => read(e, p, ww), prefix);

    private static IReadOnlyList<T> Items<T>(JsonElement parent, string name, List<string> w, Func<JsonElement, string, T> read) =>
        Items(parent, name, w, (e, p, _, _) => read(e, p));

    /// <summary>The property exists and is not JSON null (an explicit null means "absent").</summary>
    private static bool Present(JsonElement e, string name, out JsonElement v) =>
        e.TryGetProperty(name, out v) && v.ValueKind != JsonValueKind.Null;

    private static string? Str(JsonElement e, string name, string path, List<string> w)
    {
        if (!Present(e, name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.String) return v.GetString();
        Warn(w, path + ": expected text");
        return null;
    }

    /// <summary>Text as-is; null is absent; any other JSON value comes back as its raw text so the loader rejects it visibly.</summary>
    private static string? RawIfWrongType(JsonElement e, string name, string path, List<string> w)
    {
        if (!Present(e, name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.String) return v.GetString();
        Warn(w, path + ": expected text");
        return v.GetRawText();
    }

    private static bool Bool(JsonElement e, string name, string path, List<string> w)
    {
        if (!Present(e, name, out var v)) return false;
        if (v.ValueKind is JsonValueKind.True or JsonValueKind.False) return v.GetBoolean();
        Warn(w, path + ": expected true or false");
        return false;
    }

    private static int? Int(JsonElement e, string name, string path, List<string> w)
    {
        if (!Present(e, name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && TryWhole(v, out var i)) return i;
        Warn(w, path + ": expected a whole number");
        return null;
    }

    private static bool TryWhole(JsonElement v, out int i)
    {
        if (v.TryGetInt32(out i)) return true;
        if (v.TryGetDouble(out var d) && d == Math.Floor(d) && Math.Abs(d) <= int.MaxValue) { i = (int)d; return true; }
        return false;
    }

    private static string? Scalar(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString(),
        JsonValueKind.Number => NumberText(v),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => null,
    };

    /// <summary>Integral JSON numbers (1.0, 1e0) become invariant whole-number text; fractions stay raw.</summary>
    private static string NumberText(JsonElement v) =>
        TryWhole(v, out var whole) ? whole.ToString(CultureInfo.InvariantCulture) : v.GetRawText();

    private static void Warn(List<string> warnings, string message)
    {
        if (warnings.Count < MaxWarnings) warnings.Add(message);
    }
}
