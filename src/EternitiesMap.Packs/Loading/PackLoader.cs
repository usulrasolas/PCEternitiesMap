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
            var read = ManifestReader.Read(json);
            if (read.Manifest is null)
            {
                failures.Add(new PackLoadFailure(source.Name, folder, read.Error ?? "pack.json could not be read"));
                continue;
            }
            try { packs.Add(Build(source, folder, read, registry)); }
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
        for (var i = 0; i < m.Options.Count; i++)
        {
            var o = m.Options[i];
            if (o.Id.Length == 0) warnings.Add($"{m.Id}: option #{i}: missing id");
            else if (!NamedIdPattern().IsMatch(o.Id)) warnings.Add($"{m.Id}: option #{i}: {IdRule}");
            else if (options.Any(x => x.Id == o.Id)) warnings.Add($"{m.Id}: option \"{o.Id}\": duplicate id");
            else
            {
                var standard = StandardPackOptions.All.FirstOrDefault(s => s.Id == o.Id);
                if (standard is null || o == standard) options.Add(o);
                else
                {
                    warnings.Add($"{m.Id}: option \"{o.Id}\" is reserved; using the standard kind toggle");
                    options.Add(standard);
                }
            }
        }
        // Every pack offers the standard kind toggles; conflicting declarations were replaced above.
        foreach (var standard in StandardPackOptions.All)
            if (!options.Any(x => x.Id == standard.Id)) options.Add(standard);

        options = ValidateOptionParents(m.Id, options, warnings);

        var settings = new List<PackSettingDecl>();
        for (var i = 0; i < m.Settings.Count; i++)
        {
            var s = m.Settings[i];
            if (s.Id.Length == 0) { warnings.Add($"{m.Id}: setting #{i}: missing id"); continue; }
            if (!NamedIdPattern().IsMatch(s.Id)) { warnings.Add($"{m.Id}: setting #{i}: {IdRule}"); continue; }
            if (settings.Any(x => x.Id == s.Id)) { warnings.Add($"{m.Id}: setting \"{s.Id}\": duplicate id"); continue; }
            var problem = SettingProblem(s);
            if (problem is not null) warnings.Add($"{m.Id}: setting \"{s.Id}\": {problem}");
            else settings.Add(s);
        }

        var cleaned = m with { Options = options, Settings = settings };
        var optionIds = options.Select(o => o.Id).ToHashSet(StringComparer.Ordinal);
        var settingIds = settings.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);

        var cards = new List<CardDef>();
        var required = new Dictionary<string, string>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var cardWarnings = new List<string>();
        var skippedFieldByIndex = new Dictionary<int, string>();
        foreach (var entry in m.Cards)
        {
            var (card, reason, silent, field, note) = BuildCard(source, folder, m.Id, entry, optionIds, settingIds, seen, registry);
            if (note is not null && !silent) cardWarnings.Add($"{CardLabel(m, entry.Index)}: {note}");
            if (card is not null)
            {
                seen.Add(entry.Id);
                cards.Add(card);
                if (entry.RequiresOption is not null) required[entry.Id] = entry.RequiresOption;
            }
            else if (!silent)
            {
                cardWarnings.Add($"{CardLabel(m, entry.Index)}: {reason}");
                if (field is not null) skippedFieldByIndex[entry.Index] = field;
            }
        }

        var all = ReaderWarnings(m, read.Warnings, skippedFieldByIndex).Concat(warnings).Concat(cardWarnings).ToList();
        return new LoadedPack(cleaned, source.Name, folder, cards, all, required);
    }

    /// <summary>
    /// Checks each option's optional parent: unknown parents, self-parenting and cycles produce a readable warning
    /// and are cleared (the option stays usable as a top-level option). Never throws.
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
                warnings.Add($"{packId}: option \"{o.Id}\": parent cannot be itself");
                parent[o.Id] = null;
            }
            else if (!ids.Contains(o.Parent))
            {
                warnings.Add($"{packId}: option \"{o.Id}\": unknown parent \"{o.Parent}\"");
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
                    warnings.Add($"{packId}: option \"{cycle[0]}\": parent hierarchy forms a cycle ({chain})");
                    foreach (var id in cycle) parent[id] = null;
                    break;
                }
                index[current] = path.Count;
                path.Add(current);
                current = parent[current];
            }
            foreach (var id in path) done.Add(id);
        }

        return options.Select(o => parent[o.Id] == o.Parent ? o : o with { Parent = parent[o.Id] }).ToList();
    }

    private static string CardLabel(PackManifest m, int index) =>
        m.Cards.FirstOrDefault(c => c.Index == index) is { Id.Length: > 0 } entry
            ? $"{m.Id}/{entry.Id}" : $"{m.Id}/(card #{index})";

    /// <summary>
    /// Pack-prefixes the reader's warnings; card warnings are relabelled with the card id. A warning about the
    /// field a skipped card was rejected for is dropped, since the loader's skip message already reports it.
    /// </summary>
    private static IEnumerable<string> ReaderWarnings(PackManifest m, IReadOnlyList<string> readerWarnings,
        Dictionary<int, string> skippedFieldByIndex)
    {
        foreach (var w in readerWarnings)
        {
            var match = CardWarning().Match(w);
            if (!match.Success)
            {
                yield return $"{m.Id}: {w}";
                continue;
            }
            var index = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            var field = match.Groups[2].Success ? match.Groups[2].Value : null;
            if (field is not null && skippedFieldByIndex.TryGetValue(index, out var skipped) && IsSameField(field, skipped))
                continue;
            var label = CardLabel(m, index);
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

    /// <returns><c>Field</c> names the card field a skip is about (null when the reason is not about one field);
    /// <c>Note</c> is a warning about a loaded (or skipped) card that is not the skip reason.</returns>
    private static (CardDef? Card, string Reason, bool Silent, string? Field, string? Note) BuildCard(IPackSource source, string folder,
        string packId, CardEntry e, HashSet<string> optionIds, HashSet<string> settingIds, HashSet<string> seen,
        BehaviourRegistry registry)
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

        var hasImage = !string.IsNullOrEmpty(e.Image);
        if (!hasImage && scryfallId is null) return Skip("needs an image or a scryfallId");
        if (hasImage)
        {
            if (!StaysInsidePack(e.Image!)) return Skip("image path must stay inside the pack folder");
            if (!source.FileExists(folder, e.Image!))
            {
                var hint = source.ListFiles(folder).Any(f => string.Equals(f, e.Image, StringComparison.OrdinalIgnoreCase))
                    ? " (check upper/lower case)" : "";
                return Skip($"image \"{e.Image}\" not found{hint}");
            }
        }

        if (e.RequiresOptionMalformed || e.RequiresOption is not null && !optionIds.Contains(e.RequiresOption))
            return Skip($"requires unknown option \"{e.RequiresOption ?? ""}\"", "requiresOption");
        if (e.BehavioursMalformed) return Skip("behaviours must be a list of objects", "behaviours");

        var behaviours = new List<BehaviourDef>();
        foreach (var b in e.Behaviours)
        {
            foreach (var v in b.Params.Values)
            {
                if (v.StartsWith(SettingPrefix, StringComparison.Ordinal) && !settingIds.Contains(v[SettingPrefix.Length..]))
                    return Skip($"behaviour \"{b.Type}\" refers to unknown setting \"{v[SettingPrefix.Length..]}\"");
            }
            var def = new BehaviourDef(b.Type, b.Params);
            if (!registry.TryCreate(def, out _, out var error)) return Skip(error ?? $"Behaviour \"{b.Type}\" is invalid");
            behaviours.Add(def);
        }

        return (new CardDef($"{packId}:{e.Id}", e.Name, kind, e.CounterName, behaviours,
            hasImage ? e.Image : null, scryfallId), "", false, null, note);
    }

    private static bool StaysInsidePack(string path) =>
        !path.Contains('\\') && !Path.IsPathRooted(path) && !(path.Length >= 2 && path[1] == ':')
        && !path.Any(char.IsControl) && !path.Split('/').Contains("..");
}
