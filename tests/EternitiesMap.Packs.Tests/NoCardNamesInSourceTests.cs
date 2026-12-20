using System.Text.Json;
using System.Text.RegularExpressions;
using EternitiesMap.Packs.Tests.TestSupport;

namespace EternitiesMap.Packs.Tests;

/// <summary>Guard rail: card data lives in packs; engine and library source never names a card or an image file.</summary>
public class NoCardNamesInSourceTests
{
    private const int MinNameLength = 6;
    private static readonly Regex ImageLiteral = new(@"""c\d{1,3}\.(jpg|png|jpeg)""", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    [Fact]
    public void Source_ContainsNoCardNames()
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var packFile in Directory.EnumerateFiles(RepoPaths.BuiltInPacks, "pack.json", SearchOption.AllDirectories))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(packFile));
            foreach (var card in doc.RootElement.GetProperty("cards").EnumerateArray())
                if (card.TryGetProperty("name", out var n) && n.GetString() is { Length: >= MinNameLength } name)
                    names.Add(name);
        }
        Assert.NotEmpty(names);

        var patterns = names.Select(n => (Name: n, Re: new Regex(@"\b" + Regex.Escape(n) + @"\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))).ToList();
        var srcRoot = Path.Combine(RepoPaths.Root, "src");
        var sep = Path.DirectorySeparatorChar;
        var hits = new List<string>();

        foreach (var file in Directory.EnumerateFiles(srcRoot, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{sep}bin{sep}") || file.Contains($"{sep}obj{sep}")) continue;
            var rel = Path.GetRelativePath(RepoPaths.Root, file);
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                foreach (var (name, re) in patterns)
                    if (re.IsMatch(lines[i])) hits.Add($"{rel}:{i + 1}: card name \"{name}\"");
                if (ImageLiteral.IsMatch(lines[i])) hits.Add($"{rel}:{i + 1}: image-style literal");
            }
        }

        Assert.True(hits.Count == 0, "Card names or image literals found in src/:\n" + string.Join("\n", hits));
    }
}
