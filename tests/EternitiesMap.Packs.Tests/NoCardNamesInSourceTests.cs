using System.Text.Json;
using System.Text.RegularExpressions;
using EternitiesMap.Packs.Tests.TestSupport;

namespace EternitiesMap.Packs.Tests;

/// <summary>Guard rail: card data lives in packs; engine and library source never names a card, a card id or an image file.</summary>
public class NoCardNamesInSourceTests
{
    private const int MinLength = 6;
    private static readonly Regex ImageLiteral = new(@"""c\d{1,3}\.(jpg|png|jpeg)""", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>A regular "…" literal (escapes allowed); verbatim and raw strings are close enough for a guard rail.</summary>
    private static readonly Regex StringLiteral = new(@"""(?:[^""\\]|\\.)*""", RegexOptions.Compiled);

    private static (SortedSet<string> Names, SortedSet<string> Ids) CardsInBuiltInPacks()
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var packFile in Directory.EnumerateFiles(RepoPaths.BuiltInPacks, "pack.json", SearchOption.AllDirectories))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(packFile));
            foreach (var card in doc.RootElement.GetProperty("cards").EnumerateArray())
            {
                if (card.TryGetProperty("name", out var n) && n.GetString() is { Length: >= MinLength } name) names.Add(name);
                if (card.TryGetProperty("id", out var i) && i.GetString() is { Length: >= MinLength } id) ids.Add(id);
            }
        }
        return (names, ids);
    }

    /// <summary>Every .cs and .axaml file under src/ (bin and obj excluded), as (repo-relative path, lines).</summary>
    private static List<(string Path, string[] Lines)> SourceFiles()
    {
        var sep = Path.DirectorySeparatorChar;
        var files = Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".axaml", StringComparison.OrdinalIgnoreCase))
            .Where(f => !f.Contains($"{sep}bin{sep}") && !f.Contains($"{sep}obj{sep}"))
            .Select(f => (Path.GetRelativePath(RepoPaths.Root, f), File.ReadAllLines(f)))
            .ToList();
        Assert.NotEmpty(files);
        return files;
    }

    [Fact]
    public void Source_ContainsNoCardNames()
    {
        var (names, _) = CardsInBuiltInPacks();
        Assert.NotEmpty(names);
        // (?<!\w)…(?!\w) rather than \b, so names that end in punctuation ("Past Blast!") still match.
        var patterns = names.Select(n => (Name: n, Re: new Regex(@"(?<!\w)" + Regex.Escape(n) + @"(?!\w)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))).ToList();
        var hits = new List<string>();

        foreach (var (rel, lines) in SourceFiles())
        {
            for (var i = 0; i < lines.Length; i++)
            {
                foreach (var (name, re) in patterns)
                    if (re.IsMatch(lines[i])) hits.Add($"{rel}:{i + 1}: card name \"{name}\"");
                if (ImageLiteral.IsMatch(lines[i])) hits.Add($"{rel}:{i + 1}: image-style literal");
            }
        }

        Assert.True(hits.Count == 0, "Card names or image literals found in src/:\n" + string.Join("\n", hits));
    }

    [Fact]
    public void Source_StringLiteralsContainNoCardIds()
    {
        var (_, ids) = CardsInBuiltInPacks();
        Assert.NotEmpty(ids);
        // Whole slug tokens only: "astral-arena" matches, "astral-arena-2" and "my-astral-arena" do not.
        var patterns = ids.Select(id => (Id: id, Re: new Regex(@"(?<![a-z0-9-])" + Regex.Escape(id) + @"(?![a-z0-9-])",
            RegexOptions.CultureInvariant))).ToList();
        var hits = new List<string>();

        foreach (var (rel, lines) in SourceFiles())
        {
            for (var i = 0; i < lines.Length; i++)
            {
                foreach (Match literal in StringLiteral.Matches(lines[i]))
                    foreach (var (id, re) in patterns)
                        if (re.IsMatch(literal.Value)) hits.Add($"{rel}:{i + 1}: card id \"{id}\"");
            }
        }

        Assert.True(hits.Count == 0, "Card ids found in string literals in src/:\n" + string.Join("\n", hits));
    }
}
