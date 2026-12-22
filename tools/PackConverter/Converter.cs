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
    private const string NamedIdRule = "id must start with a letter and use only letters, digits, '-' or '_'";

    private static readonly Regex IdPattern = new(@"\A[a-z0-9][a-z0-9-]*\z", RegexOptions.Compiled);
    private static readonly Regex NamedIdPattern = new(@"\A[A-Za-z][A-Za-z0-9_-]*\z", RegexOptions.Compiled);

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
        if (problems.Count > 0) return new ConverterReport(cards.Count, packs.Count, problems);

        Directory.CreateDirectory(outputPacksRoot);
        foreach (var pack in packs)
        {
            var packId = Str(pack, "id") ?? "";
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
            var label = $"Pack {packId}";

            var options = new HashSet<string>();
            var optionIndex = 0;
            foreach (var o in pack.GetProperty("options").EnumerateArray())
            {
                var optionId = Str(o, "id");
                if (string.IsNullOrEmpty(optionId))
                    problems.Add($"{label}: option #{optionIndex}: missing id");
                else
                {
                    if (!NamedIdPattern.IsMatch(optionId))
                        problems.Add($"{label}: option #{optionIndex} \"{optionId}\": {NamedIdRule}");
                    if (!options.Add(optionId))
                        problems.Add($"{label}: option \"{optionId}\": duplicate id");
                }
                optionIndex++;
            }

            var settings = new HashSet<string>();
            var settingIndex = 0;
            foreach (var s in pack.GetProperty("settings").EnumerateArray())
            {
                var settingId = Str(s, "id");
                if (string.IsNullOrEmpty(settingId))
                    problems.Add($"{label}: setting #{settingIndex}: missing id");
                else
                {
                    if (!NamedIdPattern.IsMatch(settingId))
                        problems.Add($"{label}: setting #{settingIndex} \"{settingId}\": {NamedIdRule}");
                    if (!settings.Add(settingId))
                        problems.Add($"{label}: setting \"{settingId}\": duplicate id");
                }
                settingIndex++;
            }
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
            if (string.IsNullOrWhiteSpace(Str(card, "name"))) problems.Add($"{label}: missing name");
            if (Str(card, "kind") is not ("plane" or "phenomenon")) problems.Add($"{label}: kind must be plane or phenomenon");

            var scryfallId = Str(card, "scryfallId");
            if (!string.IsNullOrEmpty(scryfallId) && !Guid.TryParse(scryfallId, out _))
                problems.Add($"{label}: scryfallId \"{scryfallId}\" is not a valid Scryfall id");

            var source = Str(card, "source");
            if (string.IsNullOrWhiteSpace(source))
                problems.Add($"{label}: missing source");
            else
            {
                var sourcePath = ResolveSourcePath(legacyRoot, source);
                if (sourcePath is null) problems.Add($"{label}: unsafe source path \"{source}\"");
                else if (!File.Exists(sourcePath)) problems.Add($"{label}: source image not found: {source}");
            }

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
                var id = Str(card, "id") ?? "";
                var label = $"Card {card.GetProperty("n").GetInt32()} ({Str(pack, "id")}:{id})";
                var source = ResolveSourcePath(legacyRoot, Str(card, "source"));
                if (!IdPattern.IsMatch(id) || source is null)
                {
                    problems.Add($"{label}: unsafe output/source path");
                    continue;
                }
                var fileName = id + Path.GetExtension(source).ToLowerInvariant();
                if (!File.Exists(source))
                {
                    problems.Add($"{label}: source image not found: {source}");
                    continue;
                }
                File.Copy(source, Path.Combine(imagesDir, fileName), overwrite: true);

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

    /// <summary>Resolves a card source relative to <paramref name="legacyRoot"/>; null when missing, invalid or outside the root.</summary>
    private static string? ResolveSourcePath(string legacyRoot, string? source)
    {
        if (string.IsNullOrWhiteSpace(source)) return null;
        try
        {
            var legacyFull = Path.GetFullPath(legacyRoot);
            var prefix = legacyFull.EndsWith(Path.DirectorySeparatorChar) ? legacyFull : legacyFull + Path.DirectorySeparatorChar;
            var full = Path.GetFullPath(Path.Combine(legacyFull, source.Replace('/', Path.DirectorySeparatorChar)));
            return full.StartsWith(prefix, StringComparison.Ordinal) ? full : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return null;
        }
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
