using System.Text.Json;
using System.Text.RegularExpressions;
using EternitiesMap.Packs.Tests.TestSupport;

namespace EternitiesMap.Packs.Tests;

/// <summary>Guard rail: card data lives in packs; engine and library source never names a card, a card id or an image file.</summary>
public class NoCardNamesInSourceTests
{
    private const int MinLength = 3;
    private static readonly Regex ImageLiteral = new(@"""c\d{1,3}\.(jpg|png|jpeg)""", RegexOptions.IgnoreCase | RegexOptions.Compiled);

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

    /// <summary>Every .cs and .axaml file under src/ and tools/ (bin and obj excluded), as (repo-relative path, text, lines).</summary>
    private static List<(string Path, string Text, string[] Lines)> SourceFiles()
    {
        var sep = Path.DirectorySeparatorChar;
        var files = new[] { "src", "tools" }
            .Select(root => Path.Combine(RepoPaths.Root, root))
            .Where(Directory.Exists)
            .SelectMany(root => Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories))
            .Where(f => f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".axaml", StringComparison.OrdinalIgnoreCase))
            .Where(f => !f.Contains($"{sep}bin{sep}") && !f.Contains($"{sep}obj{sep}"))
            .OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => (Path: Path.GetRelativePath(RepoPaths.Root, f), Text: File.ReadAllText(f), Lines: File.ReadAllLines(f)))
            .ToList();
        Assert.NotEmpty(files);
        return files;
    }

    /// <summary>
    /// Extracts C# string literal contents (regular, verbatim @"" and raw """ forms, including interpolated and
    /// multiline ones) with the offset of each content start in <paramref name="source"/>.
    /// </summary>
    internal static List<(string Text, int ContentStart)> ExtractStringLiterals(string source)
    {
        var literals = new List<(string Text, int ContentStart)>();
        var i = 0;
        while (i < source.Length)
        {
            var c = source[i];
            if (c == '/' && i + 1 < source.Length)
            {
                if (source[i + 1] == '/')
                {
                    i += 2;
                    while (i < source.Length && source[i] != '\n') i++;
                    continue;
                }
                if (source[i + 1] == '*')
                {
                    i += 2;
                    while (i + 1 < source.Length && !(source[i] == '*' && source[i + 1] == '/')) i++;
                    i = Math.Min(source.Length, i + 2);
                    continue;
                }
            }
            if (c == '\'')
            {
                i++;
                while (i < source.Length)
                {
                    if (source[i] == '\\') { i += 2; continue; }
                    if (source[i] == '\'' || source[i] == '\n') { i++; break; }
                    i++;
                }
                continue;
            }

            // A string literal may be prefixed by any combination of '$' and '@' (interpolated/verbatim).
            var prefixStart = i;
            var j = i;
            var verbatim = false;
            while (j < source.Length && (source[j] == '$' || source[j] == '@'))
            {
                if (source[j] == '@') verbatim = true;
                j++;
            }
            if (j >= source.Length || source[j] != '"')
            {
                i = prefixStart + 1;
                continue;
            }

            if (verbatim)
            {
                var start = j + 1;
                var k = start;
                while (k < source.Length)
                {
                    if (source[k] == '"')
                    {
                        if (k + 1 < source.Length && source[k + 1] == '"') { k += 2; continue; }
                        break;
                    }
                    k++;
                }
                var end = Math.Min(k, source.Length);
                literals.Add((source[start..end], start));
                i = Math.Min(k + 1, source.Length);
                continue;
            }

            var quoteEnd = j;
            while (quoteEnd < source.Length && source[quoteEnd] == '"') quoteEnd++;
            var quoteCount = quoteEnd - j;
            if (quoteCount >= 3)
            {
                var start = quoteEnd;
                var k = start;
                var end = source.Length;
                while (k < source.Length)
                {
                    if (source[k] == '"')
                    {
                        var runStart = k;
                        while (k < source.Length && source[k] == '"') k++;
                        if (k - runStart >= quoteCount)
                        {
                            end = runStart;
                            break;
                        }
                    }
                    else k++;
                }
                literals.Add((source[start..end], start));
                i = k;
                continue;
            }
            if (quoteCount == 2)
            {
                literals.Add(("", j + 1));
                i = j + 2;
                continue;
            }

            var regularStart = j + 1;
            var rk = regularStart;
            while (rk < source.Length)
            {
                var ch = source[rk];
                if (ch == '\\') { rk += 2; continue; }
                if (ch == '"' || ch == '\n') break;
                rk++;
            }
            var regularEnd = Math.Min(rk, source.Length);
            literals.Add((source[regularStart..regularEnd], regularStart));
            i = Math.Min(rk + 1, source.Length);
        }
        return literals;
    }

    internal static int LineNumber(string source, int offset)
    {
        var line = 1;
        for (var i = 0; i < offset && i < source.Length; i++)
            if (source[i] == '\n') line++;
        return line;
    }

    internal static List<(int Line, string Id)> FindCardIdHits(string source, IEnumerable<string> ids)
    {
        // Whole slug tokens only: "astral-arena" matches, "astral-arena-2" and "my-astral-arena" do not.
        var patterns = ids.Select(id => (Id: id, Re: new Regex(@"(?<![a-z0-9-])" + Regex.Escape(id) + @"(?![a-z0-9-])",
            RegexOptions.CultureInvariant))).ToList();
        var hits = new List<(int Line, string Id)>();
        foreach (var (text, contentStart) in ExtractStringLiterals(source))
            foreach (var (id, re) in patterns)
                foreach (Match match in re.Matches(text))
                    hits.Add((LineNumber(source, contentStart + match.Index), id));
        return hits;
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

        foreach (var (rel, _, lines) in SourceFiles())
        {
            for (var i = 0; i < lines.Length; i++)
            {
                foreach (var (name, re) in patterns)
                    if (re.IsMatch(lines[i])) hits.Add($"{rel}:{i + 1}: card name \"{name}\"");
                if (ImageLiteral.IsMatch(lines[i])) hits.Add($"{rel}:{i + 1}: image-style literal");
            }
        }

        Assert.True(hits.Count == 0, "Card names or image literals found in src/ or tools/:\n" + string.Join("\n", hits));
    }

    [Fact]
    public void Source_StringLiteralsContainNoCardIds()
    {
        var (_, ids) = CardsInBuiltInPacks();
        Assert.NotEmpty(ids);
        var hits = new List<string>();

        foreach (var (rel, text, _) in SourceFiles())
            foreach (var (line, id) in FindCardIdHits(text, ids))
                hits.Add($"{rel}:{line}: card id \"{id}\"");

        Assert.True(hits.Count == 0, "Card ids found in string literals in src/ or tools/:\n" + string.Join("\n", hits));
    }

    [Theory]
    [InlineData("var x = \"astral-arena\";", 1)]
    [InlineData("var x = \"\\\"astral-arena\\\"\";", 1)]
    [InlineData("var x = $\"prefix {n} astral-arena\";", 1)]
    [InlineData("var x = @\"astral-arena\";", 1)]
    [InlineData("var x = @\"say \"\"astral-arena\"\" now\";", 1)]
    [InlineData("var x = @\"first\nastral-arena\";", 2)]
    [InlineData("var x = \"\"\"\nastral-arena\n\"\"\";", 2)]
    [InlineData("var x = $$\"\"\"\n  astral-arena\n  \"\"\";", 2)]
    public void Guard_DetectsCardIdInEveryLiteralForm(string source, int line)
    {
        var hit = Assert.Single(FindCardIdHits(source, ["astral-arena"]));
        Assert.Equal(line, hit.Line);
        Assert.Equal("astral-arena", hit.Id);
    }
}
