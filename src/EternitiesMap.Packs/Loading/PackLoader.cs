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

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*$")]
    private static partial Regex IdPattern();

    public static (IReadOnlyList<LoadedPack> Packs, IReadOnlyList<PackLoadFailure> Failures)
        LoadAll(IPackSource source, BehaviourRegistry registry)
    {
        var packs = new List<LoadedPack>();
        var failures = new List<PackLoadFailure>();
        foreach (var folder in source.PackFolders())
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
            packs.Add(Build(source, folder, read, registry));
        }
        return (packs, failures);
    }

    private static LoadedPack Build(IPackSource source, string folder, ManifestReadResult read, BehaviourRegistry registry)
    {
        var m = read.Manifest!;
        var warnings = read.Warnings.Select(w => $"{m.Id}: {w}").ToList();

        var options = new List<PackOption>();
        for (var i = 0; i < m.Options.Count; i++)
        {
            var o = m.Options[i];
            if (o.Id.Length == 0) warnings.Add($"{m.Id}: option #{i}: missing id");
            else if (options.Any(x => x.Id == o.Id)) warnings.Add($"{m.Id}: option \"{o.Id}\": duplicate id");
            else options.Add(o);
        }

        var settings = new List<PackSettingDecl>();
        for (var i = 0; i < m.Settings.Count; i++)
        {
            var s = m.Settings[i];
            if (s.Id.Length == 0) { warnings.Add($"{m.Id}: setting #{i}: missing id"); continue; }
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
        for (var i = 0; i < m.Cards.Count; i++)
        {
            var entry = m.Cards[i];
            var label = entry.Id.Length == 0 ? $"{m.Id}/(card #{i})" : $"{m.Id}/{entry.Id}";
            var (card, reason, silent) = BuildCard(source, folder, m.Id, entry, optionIds, settingIds, seen, registry);
            if (card is not null)
            {
                seen.Add(entry.Id);
                cards.Add(card);
                if (entry.RequiresOption is not null) required[entry.Id] = entry.RequiresOption;
            }
            else if (!silent) warnings.Add($"{label}: {reason}");
        }
        return new LoadedPack(cleaned, source.Name, folder, cards, warnings, required);
    }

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

    private static (CardDef? Card, string Reason, bool Silent) BuildCard(IPackSource source, string folder, string packId,
        CardEntry e, HashSet<string> optionIds, HashSet<string> settingIds, HashSet<string> seen, BehaviourRegistry registry)
    {
        static (CardDef?, string, bool) Skip(string reason) => (null, reason, false);

        if (e.Id.Length == 0) return Skip("missing id");
        if (!IdPattern().IsMatch(e.Id)) return Skip("card id may only use lowercase letters, digits and dashes");
        if (e.Name.Length == 0) return Skip("missing name");
        if (e.Status == "unsupported") return (null, "", true);
        if (e.Status is not null) return Skip($"unknown status \"{e.Status}\"");
        if (seen.Contains(e.Id)) return Skip("duplicate card id");

        CardKind kind;
        switch (e.Kind)
        {
            case "plane": kind = CardKind.Plane; break;
            case "phenomenon": kind = CardKind.Phenomenon; break;
            default: return Skip("kind must be \"plane\" or \"phenomenon\"");
        }

        var hasImage = !string.IsNullOrEmpty(e.Image);
        if (!hasImage && string.IsNullOrEmpty(e.ScryfallId)) return Skip("needs an image or a scryfallId");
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

        if (e.RequiresOption is not null && !optionIds.Contains(e.RequiresOption))
            return Skip($"requires unknown option \"{e.RequiresOption}\"");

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
            hasImage ? e.Image : null, e.ScryfallId), "", false);
    }

    private static bool StaysInsidePack(string path) =>
        !path.Contains('\\') && !Path.IsPathRooted(path) && !(path.Length >= 2 && path[1] == ':')
        && !path.Split('/').Contains("..");
}
