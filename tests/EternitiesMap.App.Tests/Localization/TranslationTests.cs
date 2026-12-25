using System.Xml.Linq;

namespace EternitiesMap.App.Tests.Localization;

/// <summary>What can be checked about a translation without speaking the language: status and game terms.</summary>
public class TranslationTests
{
    private static readonly string[] Languages = ["es", "de"];
    private static readonly string[] Files =
    [
        "EternitiesMap.App/Strings", "EternitiesMap.Core/CoreStrings", "EternitiesMap.Packs/PackStrings",
    ];

    private static Dictionary<string, string> Read(string file, string suffix) =>
        XDocument.Load(Path.Combine(RepoRoot.Path, "src", file + suffix + ".resx")).Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string)d.Element("value")!, StringComparer.Ordinal);

    public static TheoryData<string, string> All()
    {
        var data = new TheoryData<string, string>();
        foreach (var language in Languages)
            foreach (var file in Files)
                data.Add(language, file);
        return data;
    }

    [Theory]
    [MemberData(nameof(All))]
    public void SaysWhetherANativeSpeakerHasCheckedIt(string language, string file) =>
        Assert.Contains(Read(file, "." + language)["ReviewStatus"], new[] { "NotCheckedByNativeSpeaker", "Reviewed" });

    /// <summary>The words printed on the cards (docs/translations.md).</summary>
    [Theory]
    [MemberData(nameof(All))]
    public void UsesTheGlossaryTerms(string language, string file)
    {
        (string English, string Spanish, string German)[] glossary =
        [
            ("planeswalk", "camin", "eltenwand"),
            ("phenomen", "enómen", "hänomen"),
            ("chaos", "aos", "haos"),
            ("planar deck", "mazo planar", "eltendeck"),
            // The map of the table is not a "Karte": that is what German calls each card.
            (" map", "mapa", "pielfeld"),
        ];
        var english = Read(file, "");
        var translated = Read(file, "." + language);
        var wrong = new List<string>();
        foreach (var (key, source) in english)
            foreach (var (term, es, de) in glossary)
                if (source.Contains(term, StringComparison.OrdinalIgnoreCase)
                    && !translated[key].Contains(language == "es" ? es : de, StringComparison.OrdinalIgnoreCase))
                    wrong.Add($"{key}: \"{translated[key]}\" lacks the term for \"{term}\"");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }
}
