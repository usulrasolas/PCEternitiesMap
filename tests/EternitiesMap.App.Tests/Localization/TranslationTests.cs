using System.Xml.Linq;

namespace EternitiesMap.App.Tests.Localization;

/// <summary>What can be checked about a translation without speaking the language: status and game terms.</summary>
public class TranslationTests
{
    private static readonly string[] Languages = ["es", "de", "fr", "ja"];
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
        (string English, string Spanish, string German, string French, string Japanese)[] glossary =
        [
            ("planeswalk", "camin", "eltenwand", "transplan", "プレインズウォーク"),
            ("phenomen", "enómen", "hänomen", "hénomène", "現象"),
            ("chaos", "aos", "haos", "haos", "カオス"),
            ("planar deck", "mazo planar", "eltendeck", "deck planaire", "次元デッキ"),
            // The map of the table is not a "Karte": that is what German calls each card.
            (" map", "mapa", "pielfeld", "plateau", "マップ"),
        ];
        var english = Read(file, "");
        var translated = Read(file, "." + language);
        var wrong = new List<string>();
        foreach (var (key, source) in english)
            foreach (var (term, es, de, fr, ja) in glossary)
                if (source.Contains(term, StringComparison.OrdinalIgnoreCase)
                    && !translated[key].Contains(language switch { "es" => es, "de" => de, "fr" => fr, _ => ja }, StringComparison.OrdinalIgnoreCase))
                    wrong.Add($"{key}: \"{translated[key]}\" lacks the term for \"{term}\"");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }
}

/// <summary>French elides "de" before a vowel ("d'Alex"), which a placeholder can't know: don't put one before a name.</summary>
public class FrenchElisionTests
{
    [Fact]
    public void NoDeBeforeAPlaceholder()
    {
        var hits = new[] { "EternitiesMap.App/Strings", "EternitiesMap.Core/CoreStrings", "EternitiesMap.Packs/PackStrings" }
            .SelectMany(f => XDocument.Load(Path.Combine(RepoRoot.Path, "src", f + ".fr.resx")).Root!.Elements("data"))
            .Where(d => System.Text.RegularExpressions.Regex.IsMatch((string)d.Element("value")!, @"\b[Dd]e \{\d"))
            // "de 2 à 12", "de {0} à": numbers never elide.
            .Where(d => (string)d.Attribute("name")! is not ("Players_Invalid"))
            .Select(d => $"{(string)d.Attribute("name")!}: {(string)d.Element("value")!}")
            .ToList();
        Assert.True(hits.Count == 0, string.Join("\n", hits));
    }
}

/// <summary>Points left from the French review: one verb for undo, and the space before ";".</summary>
public class FrenchWordingTests
{
    [Fact]
    public void UndoAndSeparator_AreConsistent()
    {
        var fr = System.Globalization.CultureInfo.GetCultureInfo("fr");
        string App(string key) => Strings.ResourceManager.GetString(key, fr)!;

        Assert.Equal("Défaire", App("Common_Undo"));
        Assert.StartsWith("Défait", App("Event_Undid"));
        Assert.Equal("Rien à défaire", EternitiesMap.Core.CoreStrings.ResourceManager.GetString("Undo_Nothing", fr));
        Assert.Equal("\u00a0; ", App("Common_ClauseSeparator"));
        Assert.EndsWith("révélée", App("Event_Revealed"));
    }
}

public class JapaneseWordingTests
{
    /// <summary>"A・B" joins A and B, which would say the planes are drawn separately as well.</summary>
    [Fact]
    public void ClassicDeckSummary_SaysOnlyPhenomenaAreDrawnSeparately() =>
        Assert.Equal("次元デッキ：{0}（{1}は別に抽選：クラシック）",
            Strings.ResourceManager.GetString("Deck_Classic", System.Globalization.CultureInfo.GetCultureInfo("ja")));
}
