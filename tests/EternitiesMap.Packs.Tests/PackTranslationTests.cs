using System.Globalization;
using EternitiesMap.Core.Behaviours;
using EternitiesMap.Packs.Loading;
using EternitiesMap.Packs.Tests.TestSupport;

namespace EternitiesMap.Packs.Tests;

public class PackTranslationTests
{
    private static string Pack(string strings) => $$"""
        { "formatVersion": 1, "id": "p", "name": "Set", "description": "About",
          "options": [ { "id": "extra", "label": "Extra cards" }, { "id": "more", "label": "More" } ],
          "settings": [ { "id": "max", "label": "Maximum", "type": "int", "default": 5 } ],
          "cards": [ { "id": "x", "name": "X", "kind": "plane", "image": "a.jpg", "counterName": "scroll",
                       "behaviours": [ { "type": "chaosReminder", "message": "Draw for {card} ({counters})" } ] } ],
          "strings": {{strings}} }
        """;

    private const string Spanish = """
        { "es": { "name": "Colección", "description": "Sobre", "options": { "extra": "Cartas extra" },
                  "settings": { "max": "Máximo" }, "counters": { "scroll": "pergamino" },
                  "messages": { "Draw for {card} ({counters})": "Roba por {card} ({counters})" } } }
        """;

    private static LoadedPack Load(string json, string language)
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(language);
            var (packs, failures) = PackLoader.LoadAll(new InMemoryPackSource().Add("f", json, "a.jpg"), BehaviourRegistry.CreateDefault());
            Assert.Empty(failures);
            return Assert.Single(packs);
        }
        finally { CultureInfo.CurrentUICulture = before; }
    }

    [Fact]
    public void TheUiLanguagesStrings_ReplaceTheEnglishOnes()
    {
        var p = Load(Pack(Spanish), "es-MX");

        Assert.Equal("Colección", p.Manifest.Name);
        Assert.Equal("Sobre", p.Manifest.Description);
        Assert.Equal("Cartas extra", p.Manifest.Options.Single(o => o.Id == "extra").Label);
        Assert.Equal("More", p.Manifest.Options.Single(o => o.Id == "more").Label); // not translated: English
        Assert.Equal("Máximo", p.Manifest.Settings.Single().Label);
        var card = p.Cards.Single();
        Assert.Equal("X", card.Name);
        Assert.Equal("pergamino", card.CounterName);
        Assert.Equal("Roba por {card} ({counters})", card.Behaviours.Single().Params["message"]);
        Assert.Empty(p.Warnings);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void OtherLanguages_KeepEnglish(string language) => Assert.Equal("Set", Load(Pack(Spanish), language).Manifest.Name);

    [Fact]
    public void AMessageWithDifferentPlaceholders_IsIgnoredWithAWarning()
    {
        var p = Load(Pack("""{ "es": { "messages": { "Draw for {card} ({counters})": "Roba por {card}" } } }"""), "es");

        Assert.Equal("Draw for {card} ({counters})", p.Cards.Single().Behaviours.Single().Params["message"]);
        Assert.Contains("placeholders", Assert.Single(p.Warnings));
    }

    [Theory]
    [InlineData("5")]
    [InlineData("""{ "es": 5 }""")]
    [InlineData("""{ "es": { "name": 5, "options": [1], "counters": { "scroll": "" } } }""")]
    public void AMalformedBlock_KeepsEnglish_AndStillLoads(string strings)
    {
        var p = Load(Pack(strings), "es");

        Assert.Equal("Set", p.Manifest.Name);
        Assert.Equal("scroll", p.Cards.Single().CounterName);
        Assert.NotEmpty(p.Warnings);
    }

    [Fact]
    public void AKeyThatMatchesNothing_IsReported()
    {
        var p = Load(Pack("""{ "es": { "options": { "extr": "x" }, "counters": { "scrol": "y" }, "messages": { "typo": "z" }, "settings": { "mx": "w" } } }"""), "es");

        Assert.Equal(["\"extr\"", "\"mx\"", "\"scrol\"", "\"typo\""],
            p.Warnings.Select(w => System.Text.RegularExpressions.Regex.Match(w, "\"[^\"]*\"").Value).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void AnUnnamedCounter_StaysUnnamed()
    {
        var json = Pack("""{ "es": { "counters": { "counters": "contadores raros" } } }""").Replace("\"counterName\": \"scroll\"", "\"counterName\": \"counters\"");

        Assert.False(Load(json, "es").Cards.Single().HasNamedCounter);
    }

    [Fact]
    public void KeysForTextThatIsDeclaredButSkipped_AreNotReportedAsMistyped()
    {
        var json = """
            { "formatVersion": 1, "id": "p", "name": "Set",
              "settings": [ { "id": "bad", "label": "Bad", "type": "int", "default": "x" } ],
              "cards": [ { "id": "x", "name": "X", "kind": "plane", "image": "a.jpg" },
                         { "id": "y", "name": "Y", "kind": "plane", "image": "a.jpg", "status": "unsupported", "counterName": "doom",
                           "behaviours": [ { "type": "chaosReminder", "message": "Later" } ] } ],
              "strings": { "es": { "settings": { "bad": "b" }, "counters": { "doom": "d" }, "messages": { "Later": "l" },
                                   "options": { "includePlanes": "i" } } } }
            """;

        Assert.DoesNotContain(Load(json, "es").Warnings, w => w.Contains("matches nothing"));
    }
}
