using System.Globalization;
using System.Text.RegularExpressions;
using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;
using EternitiesMap.Packs.Manifest;

namespace EternitiesMap.Packs.Loading;

/// <summary>Reads, validates and builds the cards of every pack in a source. Never throws on bad content.</summary>
public static partial class PackLoader
{
    private const string SettingPrefix = "setting:";
    private const string IdRule = "id must start with a letter and use only letters, digits, '-' or '_'";
    public const int MaxOptionDepth = 32;

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9-]*\z")]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"\A[A-Za-z][A-Za-z0-9_-]*\z")]
    private static partial Regex NamedIdPattern();

    /// <summary>A reader warning about a card: "cards[i]: problem" or "cards[i].field…: problem".</summary>
    [GeneratedRegex(@"^cards\[(\d+)\](?:\.([^:]+))?: (.*)$")]
    private static partial Regex CardWarning();

    public static (IReadOnlyList<LoadedPack> Packs, IReadOnlyList<PackLoadFailure> Failures)
        LoadAll(IPackSource source, BehaviourRegistry registry)
    {
        var packs = new List<LoadedPack>();
        var failures = new List<PackLoadFailure>();
        IReadOnlyList<string> folders;
        try { folders = source.PackFolders().ToList(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            failures.Add(new PackLoadFailure(source.Name, "", $"packs folder couldn't be read: {ex.Message}"));
            folders = [];
        }
        failures.AddRange(source.TakeEnumerationFailures());
        foreach (var folder in folders)
        {
            string? json;
            try { json = source.ReadText(folder, "pack.json"); }
            catch (IOException ex)
            {
                failures.Add(new PackLoadFailure(source.Name, folder, $"pack.json couldn't be read: {ex.Message}"));
                continue;
            }
            if (json is null)
            {
                failures.Add(new PackLoadFailure(source.Name, folder, "pack.json not found"));
                continue;
            }
            try
            {
                var read = ManifestReader.Read(json);
                if (read.Manifest is null)
                {
                    failures.Add(new PackLoadFailure(source.Name, folder, read.Error ?? "pack.json could not be read"));
                    continue;
                }
                packs.Add(Build(source, folder, read, registry));
            }
            catch (Exception ex)
            {
                failures.Add(new PackLoadFailure(source.Name, folder, $"pack couldn't be loaded: {ex.Message}"));
            }
        }
        return (packs, failures);
    }

    private static LoadedPack Build(IPackSource source, string folder, ManifestReadResult read, BehaviourRegistry registry)
    {
        var m = read.Manifest!;
        var warnings = new List<string>();

        var options = new List<PackOption>();
        var optionIds = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < m.Options.Count; i++)
        {
            var o = m.Options[i];
            if (o.Id.Length == 0) { Warn(warnings, $"{m.Id}: option #{i}: missing id"); continue; }
            if (!NamedIdPattern().IsMatch(o.Id)) { Warn(warnings, $"{m.Id}: option #{i}: {IdRule}"); continue; }
            if (!optionIds.Add(o.Id)) { Warn(warnings, $"{m.Id}: option \"{o.Id}\": duplicate id"); continue; }
            if (string.IsNullOrWhiteSpace(o.Label)) Warn(warnings, $"{m.Id}: option \"{o.Id}\": missing label");
            var standard = StandardPackOptions.All.FirstOrDefault(s => s.Id == o.Id);
            if (standard is null || o == standard) options.Add(o);
            else
            {
                Warn(warnings, $"{m.Id}: option \"{o.Id}\" is reserved; using the standard kind toggle");
                options.Add(standard);
            }
        }
        // Every pack offers the standard kind toggles; conflicting declarations were replaced above.
        foreach (var standard in StandardPackOptions.All)
            if (!optionIds.Contains(standard.Id))
            {
                options.Add(standard);
                optionIds.Add(standard.Id);
            }

        options = ValidateOptionParents(m.Id, options, warnings);

        var settings = new List<PackSettingDecl>();
        var settingsById = new Dictionary<string, PackSettingDecl>(StringComparer.Ordinal);
        for (var i = 0; i < m.Settings.Count; i++)
        {
            var s = m.Settings[i];
            if (s.Id.Length == 0) { Warn(warnings, $"{m.Id}: setting #{i}: missing id"); continue; }
            if (!NamedIdPattern().IsMatch(s.Id)) { Warn(warnings, $"{m.Id}: setting #{i}: {IdRule}"); continue; }
            if (settingsById.ContainsKey(s.Id)) { Warn(warnings, $"{m.Id}: setting \"{s.Id}\": duplicate id"); continue; }
            if (string.IsNullOrWhiteSpace(s.Label)) Warn(warnings, $"{m.Id}: setting \"{s.Id}\": missing label");
            var problem = SettingProblem(s);
            if (problem is not null) Warn(warnings, $"{m.Id}: setting \"{s.Id}\": {problem}");
            else
            {
                settings.Add(s);
                settingsById[s.Id] = s;
            }
        }

        var cleaned = m with { Options = options, Settings = settings };
        var cardIdsByIndex = new Dictionary<int, string>();
        foreach (var entry in m.Cards) cardIdsByIndex[entry.Index] = entry.Id;

        var cards = new List<CardDef>();
        var required = new Dictionary<string, string>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var cardWarnings = new List<string>();
        var skippedFieldByIndex = new Dictionary<int, string>();
        // One listing per pack instead of one directory walk per card (quadratic for large packs). ListFiles has the
        // same exact-case, no-links rules as FileExists; if it cannot be read, fall back to per-card checks so the
        // error handling stays as it was.
        List<string>? files = null;
        var filesFailed = false;
        HashSet<string>? exactFiles = null;
        HashSet<string>? filesByCaseInsensitivePath = null;
        List<string>? Files()
        {
            if (files is null && !filesFailed)
            {
                try { files = source.ListFiles(folder).ToList(); }
                catch (IOException) { filesFailed = true; }
            }
            return files;
        }
        IReadOnlySet<string> ListImageFiles() =>
            filesByCaseInsensitivePath ??= (Files() ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool ImageExists(string image) => Files() is { } list
            ? (exactFiles ??= list.ToHashSet(StringComparer.Ordinal)).Contains(image)
            : source.FileExists(folder, image);
        foreach (var entry in m.Cards)
        {
            var label = CardLabel(m.Id, cardIdsByIndex, entry.Index);
            var (card, reason, silent, field, note) = BuildCard(folder, m.Id, entry, optionIds, settingsById,
                seen, registry, ListImageFiles, ImageExists);
            if (note is not null && !silent) Warn(cardWarnings, $"{label}: {note}");
            if (card is not null)
            {
                seen.Add(entry.Id);
                cards.Add(card);
                if (entry.RequiresOption is not null) required[entry.Id] = entry.RequiresOption;
            }
            else if (!silent)
            {
                Warn(cardWarnings, $"{label}: {reason}");
                if (field is not null) skippedFieldByIndex[entry.Index] = field;
            }
        }

        // Last, once everything is validated against the English text (reserved options compare labels).
        if (m.Translation is { } translation) (cleaned, cards) = Translate(m, cleaned, cards, translation, warnings);

        var all = new List<string>();
        foreach (var warning in ReaderWarnings(m.Id, read.Warnings, skippedFieldByIndex, cardIdsByIndex)
                     .Concat(warnings).Concat(cardWarnings))
        {
            if (all.Count >= ManifestReader.MaxWarnings) break;
            all.Add(warning);
        }
        return new LoadedPack(cleaned, source.Name, folder, cards, all, required);
    }

    /// <summary>The pack's shown text in the UI language; ids, card names and behaviour wiring are untouched.</summary>
    /// <param name="declared">The manifest as written: a key is mistyped only when nothing there has it, not when what it
    /// names was skipped (unsupported or broken cards and settings).</param>
    private static (PackManifest, List<CardDef>) Translate(PackManifest declared, PackManifest m, List<CardDef> cards,
        PackTranslation t, List<string> warnings)
    {
        static string Or(IReadOnlyDictionary<string, string> map, string key, string english) =>
            map.TryGetValue(key, out var value) ? value : english;

        var rejected = new HashSet<string>(StringComparer.Ordinal);
        BehaviourDef Behaviour(BehaviourDef b)
        {
            if (!b.Params.TryGetValue("message", out var english) || !t.Messages.TryGetValue(english, out var message))
                return b;
            if (Placeholders(message) != Placeholders(english))
            {
                if (rejected.Add(english))
                    Warn(warnings, $"{m.Id}: translated message ignored, its placeholders differ from \"{english}\"");
                return b;
            }
            return new BehaviourDef(b.Type, new Dictionary<string, string>(b.Params) { ["message"] = message });
        }

        // A mistyped key would otherwise just leave that text English, with nothing to say why.
        void Unmatched(string section, IEnumerable<string> keys, IEnumerable<string?> known)
        {
            foreach (var key in keys.Except(known.OfType<string>(), StringComparer.Ordinal))
                Warn(warnings, $"{m.Id}: translated {section} \"{key}\" matches nothing in the pack");
        }
        Unmatched("option", t.Options.Keys, declared.Options.Select(o => o.Id).Concat(StandardPackOptions.All.Select(o => o.Id)));
        Unmatched("setting", t.Settings.Keys, declared.Settings.Select(x => x.Id));
        Unmatched("counter", t.Counters.Keys, declared.Cards.Select(c => c.CounterName));
        Unmatched("message", t.Messages.Keys,
            declared.Cards.SelectMany(c => c.Behaviours).Select(b => b.Params.GetValueOrDefault("message")));

        var manifest = m with
        {
            Name = t.Name ?? m.Name,
            Description = t.Description ?? m.Description,
            Options = m.Options.Select(o => o with { Label = Or(t.Options, o.Id, o.Label) }).ToList(),
            Settings = m.Settings.Select(s => s with { Label = Or(t.Settings, s.Id, s.Label) }).ToList(),
        };
        return (manifest, cards.Select(c => c with
        {
            // An unnamed counter ("counters") stays unnamed: a translation would read as a name.
            CounterName = c.HasNamedCounter ? Or(t.Counters, c.CounterName!, c.CounterName!) : c.CounterName,
            Behaviours = c.Behaviours.Select(Behaviour).ToList(),
        }).ToList());
    }

    private static string Placeholders(string message) =>
        string.Join(",", Regex.Matches(message, @"\{[^{}]*\}").Select(m => m.Value).Order(StringComparer.Ordinal));

    /// <summary>
    /// Checks each option's optional parent: unknown parents, self-parenting, cycles and over-deep chains produce a
    /// readable warning and are cleared (the option stays usable as a top-level option). Never throws.
    /// </summary>
    private static List<PackOption> ValidateOptionParents(string packId, List<PackOption> options, List<string> warnings)
    {
        var ids = options.Select(o => o.Id).ToHashSet(StringComparer.Ordinal);
        var parent = options.ToDictionary(o => o.Id, o => o.Parent, StringComparer.Ordinal);
        foreach (var o in options)
        {
            if (o.Parent is null) continue;
            if (o.Parent == o.Id)
            {
                Warn(warnings, $"{packId}: option \"{o.Id}\": parent cannot be itself");
                parent[o.Id] = null;
            }
            else if (!ids.Contains(o.Parent))
            {
                Warn(warnings, $"{packId}: option \"{o.Id}\": unknown parent \"{o.Parent}\"");
                parent[o.Id] = null;
            }
        }

        var done = new HashSet<string>(StringComparer.Ordinal);
        foreach (var o in options)
        {
            if (done.Contains(o.Id)) continue;
            var path = new List<string>();
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            var current = (string?)o.Id;
            while (current is not null && !done.Contains(current))
            {
                if (index.TryGetValue(current, out var start))
                {
                    var cycle = path.Skip(start).ToList();
                    var chain = string.Join(" -> ", cycle.Append(current));
                    Warn(warnings, $"{packId}: option \"{cycle[0]}\": parent hierarchy forms a cycle ({chain})");
                    foreach (var id in cycle) parent[id] = null;
                    break;
                }
                index[current] = path.Count;
                path.Add(current);
                current = parent[current];
            }
            foreach (var id in path) done.Add(id);
        }

        foreach (var o in options)
        {
            var depth = 0;
            var current = parent[o.Id];
            var seenChain = new HashSet<string>(StringComparer.Ordinal) { o.Id };
            while (current is not null && depth <= MaxOptionDepth)
            {
                depth++;
                if (!seenChain.Add(current)) { current = null; break; }
                current = parent.TryGetValue(current, out var next) ? next : null;
            }
            if (depth > MaxOptionDepth)
            {
                parent[o.Id] = null;
                Warn(warnings, $"{packId}: option \"{o.Id}\": parent hierarchy is too deep (maximum {MaxOptionDepth})");
            }
        }

        return options.Select(o => parent[o.Id] == o.Parent ? o : o with { Parent = parent[o.Id] }).ToList();
    }

    private static string CardLabel(string packId, IReadOnlyDictionary<int, string> cardIdsByIndex, int index) =>
        cardIdsByIndex.TryGetValue(index, out var id) && id.Length > 0
            ? $"{packId}/{id}" : $"{packId}/(card #{index})";

    /// <summary>
    /// Pack-prefixes the reader's warnings; card warnings are relabelled with the card id. A warning about the
    /// field a skipped card was rejected for is dropped, since the loader's skip message already reports it.
    /// </summary>
    private static IEnumerable<string> ReaderWarnings(string packId, IReadOnlyList<string> readerWarnings,
        Dictionary<int, string> skippedFieldByIndex, IReadOnlyDictionary<int, string> cardIdsByIndex)
    {
        foreach (var w in readerWarnings)
        {
            var match = CardWarning().Match(w);
            if (!match.Success)
            {
                yield return $"{packId}: {w}";
                continue;
            }
            var index = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            var field = match.Groups[2].Success ? match.Groups[2].Value : null;
            if (field is not null && skippedFieldByIndex.TryGetValue(index, out var skipped) && IsSameField(field, skipped))
                continue;
            var label = CardLabel(packId, cardIdsByIndex, index);
            yield return field is null ? $"{label}: {match.Groups[3].Value}" : $"{label}: {field}: {match.Groups[3].Value}";
        }
    }

    private static bool IsSameField(string path, string field) =>
        path == field || path.StartsWith(field + "[", StringComparison.Ordinal) || path.StartsWith(field + ".", StringComparison.Ordinal);

    private static string? SettingProblem(PackSettingDecl s)
    {
        if (s.Type == PackSettingType.Unknown) return "type must be \"bool\" or \"int\"";
        if (s.Type == PackSettingType.Bool)
            return s.Default is "true" or "false" ? null : "default must be true or false";
        if (s.Min is { } lo && s.Max is { } hi && lo > hi) return "min must not be greater than max";
        if (!int.TryParse(s.Default, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var d))
            return "default must be a whole number";
        if (s.Min is { } min && d < min || s.Max is { } max && d > max)
            return (s.Min, s.Max) switch
            {
                ({ } a, { } b) => $"default must be between {a} and {b}",
                ({ } a, null) => $"default must be at least {a}",
                (_, { } b) => $"default must be at most {b}",
                _ => "default is out of range",
            };
        return null;
    }

    /// <summary>Which behaviour parameters resolve <c>setting:</c> references and the setting type they require.</summary>
    private static PackSettingType? SettingRefType(string behaviourType, string paramName) => (behaviourType, paramName) switch
    {
        ("thresholdPlaneswalk", "count") => PackSettingType.Int,
        ("thresholdPlaneswalk", "resetAfter") => PackSettingType.Bool,
        ("onLeaveReset", "enabled") => PackSettingType.Bool,
        ("onLeaveReminder", "onlyIfCounters") => PackSettingType.Bool,
        ("onLeaveReminder", "resetAfter") => PackSettingType.Bool,
        _ => null,
    };

    private static string TypeName(PackSettingType type) => type switch
    {
        PackSettingType.Bool => "bool",
        PackSettingType.Int => "int",
        _ => "unknown",
    };

    /// <returns><c>Field</c> names the card field a skip is about (null when the reason is not about one field);
    /// <c>Note</c> is a warning about a loaded (or skipped) card that is not the skip reason.</returns>
    private static (CardDef? Card, string Reason, bool Silent, string? Field, string? Note) BuildCard(string folder,
        string packId, CardEntry e, HashSet<string> optionIds, IReadOnlyDictionary<string, PackSettingDecl> settingsById,
        HashSet<string> seen, BehaviourRegistry registry, Func<IReadOnlySet<string>> listImageFiles,
        Func<string, bool> imageExists)
    {
        string? note = null;
        (CardDef?, string, bool, string?, string?) Skip(string reason, string? field = null) => (null, reason, false, field, note);

        if (e.Id.Length == 0) return Skip("missing id", "id");
        if (!IdPattern().IsMatch(e.Id)) return Skip("card id may only use lowercase letters, digits and dashes", "id");
        if (e.Name.Length == 0) return Skip("missing name", "name");
        if (e.Status == "unsupported") return (null, "", true, null, null);
        if (e.Status is not null) return Skip($"unknown status \"{e.Status}\"", "status");
        if (seen.Contains(e.Id)) return Skip("duplicate card id");

        CardKind kind;
        switch (e.Kind)
        {
            case "plane": kind = CardKind.Plane; break;
            case "phenomenon": kind = CardKind.Phenomenon; break;
            default: return Skip("kind must be \"plane\" or \"phenomenon\"", "kind");
        }

        // An empty id is treated as absent; a non-empty invalid guid is treated as absent with a warning.
        var scryfallId = e.ScryfallId;
        if (scryfallId is not null)
        {
            if (scryfallId.Length == 0) scryfallId = null;
            else if (!Guid.TryParse(scryfallId, out _))
            {
                note = "scryfallId is not a valid Scryfall id";
                scryfallId = null;
            }
        }

        var counterName = string.IsNullOrWhiteSpace(e.CounterName) ? null : e.CounterName;

        var hasImage = !string.IsNullOrEmpty(e.Image);
        if (!hasImage && scryfallId is null) return Skip("needs an image or a scryfallId");
        if (hasImage)
        {
            if (!StaysInsidePack(e.Image!)) return Skip("image path must stay inside the pack folder");
            if (!imageExists(e.Image!))
            {
                var hint = listImageFiles().Contains(e.Image!) ? " (check upper/lower case)" : "";
                return Skip($"image \"{e.Image}\" not found{hint}");
            }
        }

        if (e.RequiresOptionMalformed || e.RequiresOption is not null && !optionIds.Contains(e.RequiresOption))
            return Skip($"requires unknown option \"{e.RequiresOption ?? ""}\"", "requiresOption");
        if (e.BehavioursMalformed) return Skip("behaviours must be a list of objects", "behaviours");
        if (e.BehavioursTooMany)
            return Skip($"too many behaviours (maximum {ManifestReader.MaxBehavioursPerCard})", "behaviours");

        var behaviours = new List<BehaviourDef>();
        foreach (var b in e.Behaviours)
        {
            foreach (var (paramName, v) in b.Params)
            {
                if (SettingRefType(b.Type, paramName) is not { } expected) continue;
                if (!v.StartsWith(SettingPrefix, StringComparison.Ordinal)) continue;
                var settingId = v[SettingPrefix.Length..];
                if (!settingsById.TryGetValue(settingId, out var decl))
                    return Skip($"behaviour \"{b.Type}\" refers to unknown setting \"{settingId}\"");
                if (decl.Type != expected)
                    return Skip($"behaviour \"{b.Type}\": \"{paramName}\" must reference a setting of type {TypeName(expected)}, but \"{settingId}\" is {TypeName(decl.Type)}");
            }
            var def = new BehaviourDef(b.Type, b.Params);
            if (!registry.TryCreate(def, out _, out var error)) return Skip(error ?? $"Behaviour \"{b.Type}\" is invalid");
            behaviours.Add(def);
        }

        return (new CardDef($"{packId}:{e.Id}", e.Name, kind, counterName, behaviours,
            hasImage ? e.Image : null, scryfallId), "", false, null, note);
    }

    private static bool StaysInsidePack(string path) =>
        !path.Contains('\\') && !Path.IsPathRooted(path) && !(path.Length >= 2 && path[1] == ':')
        && !path.Any(char.IsControl) && !path.Split('/').Contains("..");

    private static void Warn(List<string> warnings, string message)
    {
        if (warnings.Count < ManifestReader.MaxWarnings) warnings.Add(message);
    }
}
