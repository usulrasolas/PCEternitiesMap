using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;

namespace EternitiesMap.PackConverter;

public sealed record ConverterReport(int Cards, int Packs, IReadOnlyList<string> Problems);

/// <summary>
/// Turns the reviewed 1.x data table into <c>packs/&lt;id&gt;/pack.json</c> + images. Output is deterministic.
/// Table fields <c>n</c>, <c>source</c> and <c>verified</c> are converter metadata and never reach pack.json.
/// </summary>
public static class Converter
{
    /// <summary>1.x card number ranges per built-in pack (spec §10). Card 0 is the card back.</summary>
    private static readonly Dictionary<string, (int From, int To)> Ranges = new()
    {
        ["pca"] = (1, 86), ["amonkhet-me"] = (87, 91), ["fiora-me"] = (92, 96), ["ixalan"] = (97, 110),
        ["geekchase"] = (111, 140), ["pc2019"] = (141, 183), ["pc2017"] = (184, 223), ["ixalan-me"] = (224, 227),
        ["kaladesh-me"] = (228, 232), ["extras-me"] = (233, 239), ["phenomena-me"] = (240, 243),
        ["tarkir-me"] = (244, 248), ["theros-me"] = (249, 253), ["moc"] = (254, 278),
    };

    private const string SettingPrefix = "setting:";

    private static readonly Regex IdPattern = new(@"\A[a-z0-9][a-z0-9-]*\z", RegexOptions.Compiled);

    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,
        IndentSize = 2,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <param name="legacyRoot">The 1.x <c>EternitiesMap</c> folder; each card's <c>source</c> is relative to it.</param>
    public static ConverterReport Run(string dataFile, string legacyRoot, string outputPacksRoot)
    {
        var problems = new List<string>();
        using var doc = JsonDocument.Parse(File.ReadAllText(dataFile));
        var root = doc.RootElement;
        var packs = root.GetProperty("packs").EnumerateArray().ToList();
        var cards = root.GetProperty("cards").EnumerateArray()
            .Select(c => (Number: c.GetProperty("n").GetInt32(), Json: c)).OrderBy(c => c.Number).ToList();

        Validate(packs, cards.Select(c => c.Json).ToList(), legacyRoot, problems);

        Directory.CreateDirectory(outputPacksRoot);
        foreach (var pack in packs)
        {
            var packId = Str(pack, "id")!;
            if (!IdPattern.IsMatch(packId)) continue; // validation reported it; never use it as a path
            var packCards = cards.Where(c => Str(c.Json, "pack") == packId).Select(c => c.Json).ToList();
            WritePack(pack, packCards, legacyRoot, Path.Combine(outputPacksRoot, packId), problems);
        }
        return new ConverterReport(cards.Count, packs.Count, problems);
    }

    private static void Validate(List<JsonElement> packs, List<JsonElement> cards, string legacyRoot, List<string> problems)
    {
        var registry = BehaviourRegistry.CreateDefault();
        var packIds = packs.Select(p => Str(p, "id") ?? "").ToList();
        if (packIds.Count != Ranges.Count || Ranges.Keys.Except(packIds).Any() || packIds.Distinct().Count() != packIds.Count)
            problems.Add($"Data table must declare exactly the {Ranges.Count} built-in packs once each (found: {string.Join(", ", packIds)})");

        var numbers = cards.Select(c => c.GetProperty("n").GetInt32()).ToList();
        if (!numbers.Order().SequenceEqual(Enumerable.Range(1, 278)))
            problems.Add("Card numbers must be exactly 1–278, each once");

        var declared = new Dictionary<string, (HashSet<string> Options, HashSet<string> Settings)>();
        foreach (var pack in packs)
        {
            var packId = Str(pack, "id") ?? "";
            if (!IdPattern.IsMatch(packId))
                problems.Add($"Pack id \"{packId}\" may only use lowercase letters, digits and dashes");
            var options = new HashSet<string>();
            foreach (var o in pack.GetProperty("options").EnumerateArray())
                options.Add(Str(o, "id") ?? "");
            var settings = new HashSet<string>();
            foreach (var s in pack.GetProperty("settings").EnumerateArray())
                settings.Add(Str(s, "id") ?? "");
            declared[packId] = (options, settings);
        }

        var seen = new HashSet<string>();
        foreach (var card in cards)
        {
            var n = card.GetProperty("n").GetInt32();
            var packId = Str(card, "pack") ?? "";
            var id = Str(card, "id") ?? "";
            var label = $"Card {n} ({packId}:{id})";
            if (!Ranges.TryGetValue(packId, out var range)) problems.Add($"{label}: unknown pack");
            else if (n < range.From || n > range.To) problems.Add($"{label}: number outside pack range {range.From}–{range.To}");
            if (!IdPattern.IsMatch(id)) problems.Add($"{label}: card id may only use lowercase letters, digits and dashes");
            if (!seen.Add(packId + ":" + id)) problems.Add($"{label}: duplicate card id in pack");
            if (Str(card, "kind") is not ("plane" or "phenomenon")) problems.Add($"{label}: kind must be plane or phenomenon");

            var requiresOption = Str(card, "requiresOption");
            if (requiresOption is not null && !(declared.TryGetValue(packId, out var d) && d.Options.Contains(requiresOption)))
                problems.Add($"{label}: requiresOption \"{requiresOption}\" is not declared by the pack");

            foreach (var behaviour in card.GetProperty("behaviours").EnumerateArray())
            {
                var type = Str(behaviour, "type") ?? "";
                if (!registry.KnownTypes.Contains(type)) problems.Add($"{label}: unknown behaviour \"{type}\"");
                foreach (var p in behaviour.EnumerateObject())
                    if (p.Value.ValueKind == JsonValueKind.String
                        && p.Value.GetString()!.StartsWith(SettingPrefix, StringComparison.Ordinal))
                    {
                        var setting = p.Value.GetString()![SettingPrefix.Length..];
                        if (!(declared.TryGetValue(packId, out var ds) && ds.Settings.Contains(setting)))
                            problems.Add($"{label}: behaviour \"{type}\" references undeclared setting \"{setting}\"");
                    }
                var def = new BehaviourDef(type, behaviour.EnumerateObject().Where(p => p.Name != "type")
                    .ToDictionary(p => p.Name, p => Scalar(p.Value) ?? ""));
                if (registry.KnownTypes.Contains(type) && !registry.TryCreate(def, out _, out var error))
                    problems.Add($"{label}: behaviour \"{type}\": {error}");
            }
        }
    }

    private static void WritePack(JsonElement pack, List<JsonElement> cards, string legacyRoot, string packDir, List<string> problems)
    {
        var imagesDir = Path.Combine(packDir, "images");
        Directory.CreateDirectory(imagesDir);

        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, WriterOptions))
        {
            w.WriteStartObject();
            w.WriteNumber("formatVersion", 1);
            w.WriteString("id", Str(pack, "id"));
            w.WriteString("name", Str(pack, "name"));
            w.WriteString("description", Str(pack, "description"));
            w.WriteBoolean("defaultEnabled", pack.GetProperty("defaultEnabled").GetBoolean());
            WriteList(w, "options", pack.GetProperty("options"));
            WriteList(w, "settings", pack.GetProperty("settings"));
            w.WriteStartArray("cards");
            foreach (var card in cards)
            {
                var id = Str(card, "id")!;
                var legacyFull = Path.GetFullPath(legacyRoot);
                var source = Path.GetFullPath(Path.Combine(legacyFull, Str(card, "source")!.Replace('/', Path.DirectorySeparatorChar)));
                var inside = source.StartsWith(legacyFull.EndsWith(Path.DirectorySeparatorChar) ? legacyFull : legacyFull + Path.DirectorySeparatorChar,
                    StringComparison.Ordinal);
                var fileName = id + Path.GetExtension(source).ToLowerInvariant();
                if (!IdPattern.IsMatch(id) || !inside)
                    problems.Add($"Card {card.GetProperty("n").GetInt32()} ({Str(pack, "id")}:{id}): unsafe output/source path");
                else if (File.Exists(source)) File.Copy(source, Path.Combine(imagesDir, fileName), overwrite: true);
                else problems.Add($"Card {card.GetProperty("n").GetInt32()} ({Str(pack, "id")}:{id}): source image not found: {source}");

                w.WriteStartObject();
                w.WriteString("id", id);
                w.WriteString("name", Str(card, "name"));
                w.WriteString("kind", Str(card, "kind"));
                w.WriteString("image", "images/" + fileName);
                WriteIfSet(w, "scryfallId", card);
                WriteIfSet(w, "counterName", card);
                WriteIfSet(w, "requiresOption", card);
                WriteIfSet(w, "status", card);
                WriteList(w, "behaviours", card.GetProperty("behaviours"));
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        var bytes = stream.ToArray();
        // trailing newline, written as bytes so output never depends on platform line endings
        File.WriteAllBytes(Path.Combine(packDir, "pack.json"), [.. bytes, (byte)'\n']);
    }

    /// <summary>Writes a list of objects verbatim (JSON types kept); skipped when empty.</summary>
    private static void WriteList(Utf8JsonWriter w, string name, JsonElement list)
    {
        if (list.GetArrayLength() == 0) return;
        w.WritePropertyName(name);
        list.WriteTo(w);
    }

    private static void WriteIfSet(Utf8JsonWriter w, string name, JsonElement card)
    {
        var value = Str(card, name);
        if (!string.IsNullOrEmpty(value)) w.WriteString(name, value);
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? Scalar(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString(),
        JsonValueKind.Number => v.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => null,
    };
}
