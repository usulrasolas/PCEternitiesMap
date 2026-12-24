using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace EternitiesMap.App.Tests.Localization;

/// <summary>Every translation has exactly the English keys and, per key, the same placeholders.</summary>
public class ResourceFilesTests
{
    private static Dictionary<string, string> Read(string path) =>
        XDocument.Load(path).Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value") ?? "", StringComparer.Ordinal);

    private static string Placeholders(string value) =>
        string.Join(",", Regex.Matches(value, @"(?<!\{)\{(\d+)[^{}]*\}").Select(m => m.Groups[1].Value).Distinct().Order());

    private static IEnumerable<string> Problems(IReadOnlyDictionary<string, string> english, IReadOnlyDictionary<string, string> other)
    {
        foreach (var key in english.Keys.Except(other.Keys)) yield return $"missing {key}";
        foreach (var key in other.Keys.Except(english.Keys)) yield return $"unknown {key}";
        foreach (var (key, value) in other)
        {
            if (string.IsNullOrWhiteSpace(value)) yield return $"empty {key}";
            else if (english.TryGetValue(key, out var source) && Placeholders(source) != Placeholders(value))
                yield return $"placeholders differ in {key}";
        }
    }

    private static List<string> NeutralFiles() =>
        Directory.EnumerateFiles(Path.Combine(RepoRoot.Path, "src"), "*.resx", SearchOption.AllDirectories)
            .Where(f => !System.IO.Path.GetFileNameWithoutExtension(f).Contains('.'))
            .ToList();

    [Fact]
    public void EveryTranslationMatchesEnglish()
    {
        var neutral = NeutralFiles();
        Assert.Equal(3, neutral.Count);
        foreach (var file in neutral)
        {
            var english = Read(file);
            foreach (var (key, value) in english)
            {
                Assert.False(string.IsNullOrWhiteSpace(value), $"{file}: {key} is empty");
                CompositeFormat.Parse(value);
            }
            var name = System.IO.Path.GetFileNameWithoutExtension(file);
            foreach (var translation in Directory.EnumerateFiles(System.IO.Path.GetDirectoryName(file)!, name + ".*.resx"))
                Assert.Empty(Problems(english, Read(translation)));
        }
    }

    [Fact]
    public void Comparison_ReportsMissingKeysAndPlaceholders()
    {
        var english = new Dictionary<string, string> { ["A"] = "{0} of {1}", ["B"] = "b" };
        var bad = new Dictionary<string, string> { ["A"] = "{0}", ["C"] = "c" };
        Assert.Equal(["missing B", "placeholders differ in A", "unknown C"], Problems(english, bad).Order());
    }
}
