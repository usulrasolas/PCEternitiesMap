using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;

namespace EternitiesMap.PackConverter;

public sealed record ConverterReport(int Cards, int Packs, IReadOnlyList<string> Problems);

/// <summary>
/// Turns the reviewed 1.x data table into <c>packs/&lt;id&gt;/pack.json</c> + images. Output is deterministic and is
/// built in a fresh staging directory before replacing the output packs root. Table fields <c>n</c>,
/// <c>source</c> and <c>verified</c> are converter metadata and never reach pack.json.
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

    private static readonly HashSet<string> DefaultEnabledPacks = new(StringComparer.Ordinal) { "pca", "moc" };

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

    private static readonly Lazy<IReadOnlyList<UnsupportedCard>> ReviewedUnsupported = new(LoadReviewedUnsupported);

    private sealed record UnsupportedCard(int Number, string Pack, string Id, string Name);

    /// <param name="legacyRoot">The 1.x <c>EternitiesMap</c> folder; each card's <c>source</c> is relative to it.</param>
    public static ConverterReport Run(string dataFile, string legacyRoot, string outputPacksRoot)
    {
        var problems = new List<string>();
        using var doc = JsonDocument.Parse(File.ReadAllText(dataFile));
        var root = doc.RootElement;
        var packs = new List<JsonElement>();
        var cards = new List<(int Number, JsonElement Json)>();
        if (root.ValueKind != JsonValueKind.Object)
        {
            problems.Add("Data table top level must be an object");
        }
        else
        {
            if (root.TryGetProperty("packs", out var packsEl) && packsEl.ValueKind == JsonValueKind.Array)
                packs.AddRange(packsEl.EnumerateArray());
            else
                problems.Add("Data table \"packs\" must be a list");
            if (root.TryGetProperty("cards", out var cardsEl) && cardsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var card in cardsEl.EnumerateArray())
                {
                    if (card.ValueKind == JsonValueKind.Object && card.TryGetProperty("n", out var nEl)
                        && nEl.ValueKind == JsonValueKind.Number && nEl.TryGetInt32(out var n))
                        cards.Add((n, card));
                    else
                        problems.Add("Every card entry must be an object with a whole-number \"n\"");
                }
            }
            else
            {
                problems.Add("Data table \"cards\" must be a list");
            }
        }

        var sortedCards = cards.OrderBy(c => c.Number).Select(c => c.Json).ToList();
        Validate(packs, sortedCards, legacyRoot, problems);
        if (problems.Count > 0) return new ConverterReport(cards.Count, packs.Count, problems);

        var outputFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputPacksRoot));
        var parent = Path.GetDirectoryName(outputFull);
        var leaf = Path.GetFileName(outputFull);
        if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf))
        {
            problems.Add($"Output packs root \"{outputPacksRoot}\" is not a usable directory path");
            return new ConverterReport(cards.Count, packs.Count, problems);
        }

        var staging = Path.Combine(parent, "." + leaf + ".staging-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(staging);
            foreach (var pack in packs)
            {
                var packId = Str(pack, "id") ?? "";
                if (!IdPattern.IsMatch(packId)) continue; // validation reported it; never use it as a path
                var packCards = sortedCards.Where(c => Str(c, "pack") == packId).ToList();
                WritePack(pack, packCards, legacyRoot, Path.Combine(staging, packId), problems);
            }
            if (problems.Count > 0)
            {
                DeleteDirectoryQuietly(staging);
                return new ConverterReport(cards.Count, packs.Count, problems);
            }
            CommitStagedOutput(staging, outputFull);
        }
        catch
        {
            DeleteDirectoryQuietly(staging);
            throw;
        }
        return new ConverterReport(cards.Count, packs.Count, problems);
    }

    private static void CommitStagedOutput(string staging, string output)
    {
        if (File.Exists(output)) throw new IOException($"Output packs root \"{output}\" is a file, not a directory");
        if (!Directory.Exists(output))
        {
            Directory.Move(staging, output);
            return;
        }
        var backup = output + ".old-" + Guid.NewGuid().ToString("N");
        Directory.Move(output, backup);
        try
        {
            Directory.Move(staging, output);
        }
        catch
        {
            try
            {
                if (!Directory.Exists(output) && Directory.Exists(backup)) Directory.Move(backup, output);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
        try { Directory.Delete(backup, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static void DeleteDirectoryQuietly(string directory)
    {
        try { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static void Validate(List<JsonElement> packs, List<JsonElement> cards, string legacyRoot, List<string> problems)
    {
        var registry = BehaviourRegistry.CreateDefault();
        var packIds = packs.Select(p => Str(p, "id") ?? "").ToList();
        if (packIds.Count != Ranges.Count || Ranges.Keys.Except(packIds).Any() || packIds.Distinct().Count() != packIds.Count)
            problems.Add($"Data table must declare exactly the {Ranges.Count} built-in packs once each (found: {string.Join(", ", packIds)})");

        var numbers = new List<int>();
        foreach (var card in cards)
            if (TryGetInt(card, "n", out var n)) numbers.Add(n);
        if (!numbers.Order().SequenceEqual(Enumerable.Range(1, 278)))
            problems.Add("Card numbers must be exactly 1–278, each once");

        var declared = new Dictionary<string, (HashSet<string> Options, Dictionary<string, string> Settings)>(StringComparer.Ordinal);
        foreach (var pack in packs)
        {
            if (pack.ValueKind != JsonValueKind.Object)
            {
                problems.Add("Pack entry must be an object");
                continue;
            }
            var packId = Str(pack, "id") ?? "";
            if (!IdPattern.IsMatch(packId))
                problems.Add($"Pack id \"{packId}\" may only use lowercase letters, digits and dashes");
            var label = $"Pack {packId}";

            if (string.IsNullOrWhiteSpace(Str(pack, "name"))) problems.Add($"{label}: missing name");
            if (string.IsNullOrWhiteSpace(Str(pack, "description"))) problems.Add($"{label}: missing description");
            if (!pack.TryGetProperty("defaultEnabled", out var enabledEl)
                || enabledEl.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                problems.Add($"{label}: defaultEnabled must be true or false");
            }
            else
            {
                var expectedEnabled = DefaultEnabledPacks.Contains(packId);
                if (enabledEl.GetBoolean() != expectedEnabled)
                    problems.Add($"{label}: defaultEnabled must be {(expectedEnabled ? "true" : "false")}");
            }

            var options = new HashSet<string>(StringComparer.Ordinal);
            var optionParents = new List<(string Id, string Parent)>();
            if (!TryGetArray(pack, "options", out var optionsEl))
            {
                problems.Add($"{label}: options must be a list");
            }
            else
            {
                var optionIndex = 0;
                foreach (var o in optionsEl.EnumerateArray())
                {
                    var index = optionIndex++;
                    if (o.ValueKind != JsonValueKind.Object)
                    {
                        problems.Add($"{label}: option #{index}: expected an object");
                        continue;
                    }
                    var optionId = Str(o, "id");
                    var optionLabel = $"{label}: option #{index}";
                    if (string.IsNullOrEmpty(optionId))
                        problems.Add($"{optionLabel}: missing id");
                    else
                    {
                        optionLabel = $"{label}: option #{index} \"{optionId}\"";
                        if (!NamedIdPattern.IsMatch(optionId)) problems.Add($"{optionLabel}: {NamedIdRule}");
                        if (!options.Add(optionId)) problems.Add($"{label}: option \"{optionId}\": duplicate id");
                    }
                    if (string.IsNullOrWhiteSpace(Str(o, "label"))) problems.Add($"{optionLabel}: missing label");
                    if (!o.TryGetProperty("default", out var optionDefault)
                        || optionDefault.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                        problems.Add($"{optionLabel}: default must be true or false");
                    if (o.TryGetProperty("parent", out var parentEl) && parentEl.ValueKind != JsonValueKind.Null)
                    {
                        if (parentEl.ValueKind != JsonValueKind.String)
                            problems.Add($"{optionLabel}: parent must be text");
                        else if (!string.IsNullOrEmpty(optionId))
                            optionParents.Add((optionId, parentEl.GetString()!));
                    }
                }
            }
            foreach (var (optionId, parent) in optionParents)
            {
                if (parent == optionId) problems.Add($"{label}: option \"{optionId}\": parent cannot be itself");
                else if (!options.Contains(parent)) problems.Add($"{label}: option \"{optionId}\": unknown parent \"{parent}\"");
            }

            var settings = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!TryGetArray(pack, "settings", out var settingsEl))
            {
                problems.Add($"{label}: settings must be a list");
            }
            else
            {
                var settingIndex = 0;
                foreach (var s in settingsEl.EnumerateArray())
                {
                    var index = settingIndex++;
                    if (s.ValueKind != JsonValueKind.Object)
                    {
                        problems.Add($"{label}: setting #{index}: expected an object");
                        continue;
                    }
                    var settingId = Str(s, "id");
                    var settingLabel = $"{label}: setting #{index}";
                    if (string.IsNullOrEmpty(settingId))
                        problems.Add($"{settingLabel}: missing id");
                    else
                    {
                        settingLabel = $"{label}: setting #{index} \"{settingId}\"";
                        if (!NamedIdPattern.IsMatch(settingId)) problems.Add($"{settingLabel}: {NamedIdRule}");
                        if (settings.ContainsKey(settingId)) problems.Add($"{label}: setting \"{settingId}\": duplicate id");
                    }
                    if (string.IsNullOrWhiteSpace(Str(s, "label"))) problems.Add($"{settingLabel}: missing label");
                    var typeText = Str(s, "type");
                    if (typeText is not ("bool" or "int"))
                        problems.Add($"{settingLabel}: type must be bool or int");
                    if (!string.IsNullOrEmpty(settingId) && !settings.ContainsKey(settingId))
                        settings.Add(settingId, typeText is "bool" or "int" ? typeText : "");
                    ValidateSettingDefault(s, settingLabel, typeText, problems);
                }
            }

            declared[packId] = (options, settings);
        }

        var expectedByNumber = ReviewedUnsupported.Value.ToDictionary(u => u.Number);
        var seenUnsupported = new HashSet<int>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var card in cards)
        {
            if (!TryGetInt(card, "n", out var n))
            {
                problems.Add("Card entry missing whole number \"n\"");
                continue;
            }
            var packId = Str(card, "pack") ?? "";
            var id = Str(card, "id") ?? "";
            var label = $"Card {n} ({packId}:{id})";
            if (!Ranges.TryGetValue(packId, out var range)) problems.Add($"{label}: unknown pack");
            else if (n < range.From || n > range.To) problems.Add($"{label}: number outside pack range {range.From}–{range.To}");
            if (!IdPattern.IsMatch(id)) problems.Add($"{label}: card id may only use lowercase letters, digits and dashes");
            if (!seen.Add(packId + ":" + id)) problems.Add($"{label}: duplicate card id in pack");
            var name = Str(card, "name");
            if (string.IsNullOrWhiteSpace(name)) problems.Add($"{label}: missing name");
            if (Str(card, "kind") is not ("plane" or "phenomenon")) problems.Add($"{label}: kind must be plane or phenomenon");

            var scryfallId = Str(card, "scryfallId");
            if (!string.IsNullOrEmpty(scryfallId) && !Guid.TryParse(scryfallId, out _))
                problems.Add($"{label}: scryfallId \"{scryfallId}\" is not a valid Scryfall id");

            string? status = null;
            if (card.TryGetProperty("status", out var statusEl) && statusEl.ValueKind != JsonValueKind.Null)
            {
                if (statusEl.ValueKind != JsonValueKind.String)
                    problems.Add($"{label}: status must be null or \"unsupported\"");
                else
                {
                    status = statusEl.GetString();
                    if (status != "unsupported") problems.Add($"{label}: unknown status \"{status}\"");
                }
            }
            if (expectedByNumber.TryGetValue(n, out var expected))
            {
                if (status != "unsupported")
                    problems.Add($"{label}: reviewed unsupported card must have status \"unsupported\"");
                else if (packId != expected.Pack || id != expected.Id || name != expected.Name)
                    problems.Add($"{label}: reviewed unsupported card must be {expected.Pack}:{expected.Id} \"{expected.Name}\"");
                else
                    seenUnsupported.Add(n);
            }
            else if (status == "unsupported")
            {
                problems.Add($"{label}: unexpected unsupported card");
            }

            var source = Str(card, "source");
            if (string.IsNullOrWhiteSpace(source))
            {
                problems.Add($"{label}: missing source");
            }
            else
            {
                var sourcePath = ResolveSourcePath(legacyRoot, source);
                if (sourcePath is null) problems.Add($"{label}: unsafe source path \"{source}\"");
                else
                {
                    var sourceProblem = SourceFileProblem(legacyRoot, sourcePath, source);
                    if (sourceProblem is not null) problems.Add($"{label}: {sourceProblem}");
                }
            }

            if (card.TryGetProperty("requiresOption", out var requiresEl) && requiresEl.ValueKind != JsonValueKind.Null)
            {
                if (requiresEl.ValueKind != JsonValueKind.String)
                    problems.Add($"{label}: requiresOption must be text");
                else
                {
                    var requiresOption = requiresEl.GetString()!;
                    if (!(declared.TryGetValue(packId, out var d) && d.Options.Contains(requiresOption)))
                        problems.Add($"{label}: requiresOption \"{requiresOption}\" is not declared by the pack");
                }
            }

            if (!TryGetArray(card, "behaviours", out var behavioursEl))
            {
                problems.Add($"{label}: behaviours must be a list");
            }
            else
            {
                foreach (var behaviour in behavioursEl.EnumerateArray())
                {
                    if (behaviour.ValueKind != JsonValueKind.Object)
                    {
                        problems.Add($"{label}: behaviour entry must be an object");
                        continue;
                    }
                    var type = Str(behaviour, "type") ?? "";
                    if (!registry.KnownTypes.Contains(type)) problems.Add($"{label}: unknown behaviour \"{type}\"");
                    var parameters = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (var p in behaviour.EnumerateObject())
                    {
                        if (p.Name == "type") continue;
                        var value = Scalar(p.Value);
                        if (value is null)
                        {
                            problems.Add($"{label}: behaviour \"{type}\": parameter \"{p.Name}\" must be a single value");
                            continue;
                        }
                        parameters[p.Name] = value;
                        var expectedType = SettingRefType(type, p.Name);
                        if (expectedType is null || !value.StartsWith(SettingPrefix, StringComparison.Ordinal)) continue;
                        var setting = value[SettingPrefix.Length..];
                        if (!(declared.TryGetValue(packId, out var ds) && ds.Settings.TryGetValue(setting, out var actualType)))
                            problems.Add($"{label}: behaviour \"{type}\" references undeclared setting \"{setting}\"");
                        else if (actualType != expectedType)
                            problems.Add($"{label}: behaviour \"{type}\": \"{p.Name}\" must reference a setting of type {expectedType}, but \"{setting}\" is {(actualType.Length == 0 ? "invalid" : actualType)}");
                    }
                    var def = new BehaviourDef(type, parameters);
                    if (registry.KnownTypes.Contains(type) && !registry.TryCreate(def, out _, out var error))
                        problems.Add($"{label}: behaviour \"{type}\": {error}");
                }
            }
        }

        foreach (var expected in ReviewedUnsupported.Value.OrderBy(u => u.Number))
            if (!seenUnsupported.Contains(expected.Number))
                problems.Add($"Missing reviewed unsupported card {expected.Number} ({expected.Pack}:{expected.Id} \"{expected.Name}\")");
    }

    private static void ValidateSettingDefault(JsonElement setting, string label, string? type, List<string> problems)
    {
        if (!setting.TryGetProperty("default", out var defEl) || defEl.ValueKind == JsonValueKind.Null)
        {
            problems.Add($"{label}: missing default");
            return;
        }
        if (type == "bool")
        {
            if (defEl.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                problems.Add($"{label}: default must be true or false");
            if (PropertyPresent(setting, "min", out _) || PropertyPresent(setting, "max", out _))
                problems.Add($"{label}: bool setting must not declare min or max");
        }
        else if (type == "int")
        {
            var defaultOk = TryWholeNumber(defEl, out var defaultValue);
            if (!defaultOk) problems.Add($"{label}: default must be a whole number");
            int? min = null, max = null;
            if (PropertyPresent(setting, "min", out var minEl))
            {
                if (!TryWholeNumber(minEl, out var minValue)) problems.Add($"{label}: min must be a whole number");
                else min = minValue;
            }
            if (PropertyPresent(setting, "max", out var maxEl))
            {
                if (!TryWholeNumber(maxEl, out var maxValue)) problems.Add($"{label}: max must be a whole number");
                else max = maxValue;
            }
            if (min is { } lo && max is { } hi && lo > hi)
                problems.Add($"{label}: min must not be greater than max");
            else if (defaultOk && (min is { } a && defaultValue < a || max is { } b && defaultValue > b))
                problems.Add($"{label}: default must be within min and max");
        }
    }

    private static string? SettingRefType(string behaviourType, string paramName) => (behaviourType, paramName) switch
    {
        ("thresholdPlaneswalk", "count") => "int",
        ("thresholdPlaneswalk", "resetAfter") => "bool",
        ("onLeaveReset", "enabled") => "bool",
        ("onLeaveReminder", "onlyIfCounters") => "bool",
        ("onLeaveReminder", "resetAfter") => "bool",
        _ => null,
    };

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
            if (pack.TryGetProperty("strings", out var strings))
            {
                w.WritePropertyName("strings");
                strings.WriteTo(w);
            }
            w.WriteStartArray("cards");
            foreach (var card in cards)
            {
                var id = Str(card, "id") ?? "";
                var label = $"Card {card.GetProperty("n").GetInt32()} ({Str(pack, "id")}:{id})";
                var sourceText = Str(card, "source");
                var source = ResolveSourcePath(legacyRoot, sourceText);
                if (!IdPattern.IsMatch(id) || source is null)
                {
                    problems.Add($"{label}: unsafe output/source path");
                    continue;
                }
                var sourceProblem = SourceFileProblem(legacyRoot, source, sourceText ?? "");
                if (sourceProblem is not null)
                {
                    problems.Add($"{label}: {sourceProblem}");
                    continue;
                }
                var fileName = id + Path.GetExtension(source).ToLowerInvariant();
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
        if (source.Contains(':') || source.Contains('\\') || source.Any(char.IsControl) || Path.IsPathRooted(source)) return null;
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

    private static string? SourceFileProblem(string legacyRoot, string sourcePath, string source)
    {
        try
        {
            var rootFull = Path.GetFullPath(legacyRoot);
            var relative = Path.GetRelativePath(rootFull, sourcePath);
            var segments = relative
                .Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries)
                .Where(s => s != ".").ToList();
            if (segments.Count == 0) return $"source image not found: {source}";
            var current = rootFull;
            for (var i = 0; i < segments.Count; i++)
            {
                current = Path.Combine(current, segments[i]);
                FileAttributes attributes;
                try
                {
                    attributes = File.GetAttributes(current);
                }
                catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
                {
                    return $"source image not found: {source}";
                }
                catch (UnauthorizedAccessException)
                {
                    return $"source image couldn't be read: {source}";
                }
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    return $"source image must not be a link: {source}";
                if (i == segments.Count - 1 && (attributes & FileAttributes.Directory) != 0)
                    return $"source image is not a file: {source}";
            }
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return $"source image couldn't be read: {source}";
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
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;

    private static bool TryGetArray(JsonElement e, string name, out JsonElement array)
    {
        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out array) && array.ValueKind == JsonValueKind.Array)
            return true;
        array = default;
        return false;
    }

    private static bool TryGetInt(JsonElement e, string name, out int value)
    {
        value = 0;
        return e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
            && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out value);
    }

    private static bool TryWholeNumber(JsonElement e, out int value)
    {
        value = 0;
        if (e.ValueKind != JsonValueKind.Number) return false;
        if (e.TryGetInt32(out value)) return true;
        if (e.TryGetDouble(out var d) && d == Math.Floor(d) && Math.Abs(d) <= int.MaxValue)
        {
            value = (int)d;
            return true;
        }
        return false;
    }

    private static bool PropertyPresent(JsonElement e, string name, out JsonElement value)
    {
        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out value) && value.ValueKind != JsonValueKind.Null)
            return true;
        value = default;
        return false;
    }

    private static string? Scalar(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString(),
        JsonValueKind.Number => TryWholeNumber(v, out var whole) ? whole.ToString(CultureInfo.InvariantCulture) : v.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => null,
    };

    private static IReadOnlyList<UnsupportedCard> LoadReviewedUnsupported()
    {
        var assembly = typeof(Converter).Assembly;
        var resourceName = assembly.GetManifestResourceNames()
            .Single(n => n.EndsWith("reviewed-unsupported.json", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resourceName)!;
        using var doc = JsonDocument.Parse(stream);
        var result = new List<UnsupportedCard>();
        foreach (var e in doc.RootElement.EnumerateArray())
            result.Add(new UnsupportedCard(
                e.GetProperty("number").GetInt32(), e.GetProperty("pack").GetString()!,
                e.GetProperty("id").GetString()!, e.GetProperty("name").GetString()!));
        return result;
    }
}
