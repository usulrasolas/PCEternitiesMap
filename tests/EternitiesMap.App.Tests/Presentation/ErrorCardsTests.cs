using System.Text.RegularExpressions;
using EternitiesMap.App.Presentation;

namespace EternitiesMap.App.Tests.Presentation;

public class ErrorCardsTests
{
    private static readonly string[] ExpectedIds =
    [
        "unknown-plane", "invalid-plane", "critical-planar",
        "unknown-phenomenon", "invalid-phenomenon",
        "minor-logic", "major-logic",
        "critical-logic", "unhandled-exception", "expected-exception",
        "no-planes", "critical-phenomenon",
    ];

    [Fact]
    public void All_TwelveCards_UniqueIds_TextPresent()
    {
        Assert.Equal(12, ErrorCards.All.Count);
        Assert.Equal(12, ErrorCards.All.Select(c => c.Id).Distinct().Count());
        Assert.All(ErrorCards.All, c =>
        {
            Assert.False(string.IsNullOrWhiteSpace(c.Name));
            Assert.False(string.IsNullOrWhiteSpace(c.TypeLine));
            Assert.False(string.IsNullOrWhiteSpace(c.Text));
            Assert.False(string.IsNullOrWhiteSpace(c.Meaning));
        });
    }

    [Fact]
    public void All_ContainsAllTwelveBundledIds() =>
        Assert.Equal(ExpectedIds, ErrorCards.All.Select(c => c.Id));

    [Theory]
    [InlineData("unknown-plane", "An Unknown Place", "Unknown plane")]
    [InlineData("invalid-plane", "Betwixt The Aether Itself", "Invalid plane")]
    [InlineData("critical-planar", "The Place That Should Have Never Been", "Critical planar error")]
    [InlineData("unknown-phenomenon", "Somewhere, Something Happened", "Unknown phenomenon")]
    [InlineData("invalid-phenomenon", "A Tree Falls, and Leaves No Trace", "Invalid phenomenon")]
    [InlineData("minor-logic", "Minor Universal Correction", "Minor logic error")]
    [InlineData("major-logic", "Multiverse Degradation Detected", "Major logic error")]
    [InlineData("critical-logic", "The End of Everything", "Critical logic error")]
    [InlineData("unhandled-exception", "Something Has Gone Wrong", "Unhandled exception")]
    [InlineData("expected-exception", "Hang On, This Could Get Rough", "Expected exception")]
    [InlineData("no-planes", "An Empty World", "Started game with no planes")]
    [InlineData("critical-phenomenon", "A ‘Minor’ Hole in Space-Time", "Critical phenomenon error")]
    public void Get_ByBundledId(string id, string name, string meaning)
    {
        var card = ErrorCards.Get(id);
        Assert.Equal(id, card.Id);
        Assert.Equal(name, card.Name);
        Assert.Equal(meaning, card.Meaning);
        Assert.Contains("Error", card.TypeLine);
    }

    [Theory]
    [InlineData(ErrorCards.NoPlanes, "An Empty World")]
    [InlineData(ErrorCards.Unhandled, "Something Has Gone Wrong")]
    [InlineData(ErrorCards.CriticalLogic, "The End of Everything")]
    [InlineData(ErrorCards.ExpectedException, "Hang On, This Could Get Rough")]
    public void Get_ByNamedId(string id, string name) => Assert.Equal(name, ErrorCards.Get(id).Name);

    [Fact]
    public void Text_NoPlaceholders_SymbolsAreValid_AndExpectedFlavorsPresent()
    {
        var symbol = new Regex(@"\{(chaos|planeswalk|\d+)\}", RegexOptions.CultureInvariant);
        Assert.All(ErrorCards.All, c =>
        {
            Assert.DoesNotContain("card(s)", c.Text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("plane(s)", c.Text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("{", symbol.Replace(c.Text, ""));
            Assert.DoesNotContain("}", symbol.Replace(c.Text, ""));
            if (c.Flavor is not null) Assert.False(string.IsNullOrWhiteSpace(c.Flavor));
        });
        Assert.Equal(
            ["unknown-phenomenon", "invalid-phenomenon", "critical-phenomenon"],
            ErrorCards.All.Where(c => c.Flavor is not null).Select(c => c.Id));
    }

    [Theory]
    [InlineData("no-planes", ErrorSeverity.Notice)]
    [InlineData("expected-exception", ErrorSeverity.Notice)]
    [InlineData("unknown-plane", ErrorSeverity.Recovered)]
    [InlineData("unknown-phenomenon", ErrorSeverity.Recovered)]
    [InlineData("invalid-phenomenon", ErrorSeverity.Recovered)]
    [InlineData("minor-logic", ErrorSeverity.Recovered)]
    [InlineData("invalid-plane", ErrorSeverity.Degraded)]
    [InlineData("major-logic", ErrorSeverity.Degraded)]
    [InlineData("unhandled-exception", ErrorSeverity.Degraded)]
    [InlineData("critical-planar", ErrorSeverity.Fatal)]
    [InlineData("critical-phenomenon", ErrorSeverity.Fatal)]
    [InlineData("critical-logic", ErrorSeverity.Fatal)]
    public void Severity_ByBundledId(string id, ErrorSeverity severity) => Assert.Equal(severity, ErrorCards.Get(id).Severity);

    [Fact]
    public void Severity_OrderedLeastToWorst() =>
        Assert.True(ErrorSeverity.Notice < ErrorSeverity.Recovered && ErrorSeverity.Recovered < ErrorSeverity.Degraded
            && ErrorSeverity.Degraded < ErrorSeverity.Fatal);

    [Fact]
    public void Severity_NotStated_IsDegraded_AndTheFallbackCardIsToo()
    {
        var (cards, error) = ErrorCards.Read(Json(
            "{\"cards\":[{\"id\":\"a\",\"meaning\":\"m\",\"name\":\"n\",\"typeLine\":\"t\",\"text\":\"x\"}]}"));
        Assert.Null(error);
        Assert.Equal(ErrorSeverity.Degraded, Assert.Single(cards).Severity);
        Assert.Equal(ErrorSeverity.Degraded, ErrorCards.Fallback("x").Severity);
    }

    [Theory]
    [InlineData("\"Fatal\"", ErrorSeverity.Fatal)]
    [InlineData("\"recovered\"", ErrorSeverity.Recovered)]
    public void Severity_ReadByName_AnyCase(string json, ErrorSeverity severity)
    {
        var (cards, _) = ErrorCards.Read(Json(
            "{\"cards\":[{\"id\":\"a\",\"severity\":" + json + ",\"meaning\":\"m\",\"name\":\"n\",\"typeLine\":\"t\",\"text\":\"x\"}]}"));
        Assert.Equal(severity, Assert.Single(cards).Severity);
    }

    /// <summary>One bad severity costs that card its severity, not the app all its cards.</summary>
    [Theory]
    [InlineData("\"dire\"")]
    [InlineData("\"\"")]
    [InlineData("\"3\"")]
    [InlineData("\"notice, fatal\"")]
    [InlineData("3")]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("[\"fatal\"]")]
    [InlineData("{\"a\":[1,{\"b\":2}]}")]
    public void Severity_Unknown_IsDegradedForThatCardOnly_AndSaidSo(string json)
    {
        var (cards, error) = ErrorCards.Read(Json(
            "{\"cards\":[{\"id\":\"a\",\"severity\":" + json + ",\"meaning\":\"m\",\"name\":\"n\",\"typeLine\":\"t\",\"text\":\"x\"},"
            + "{\"id\":\"b\",\"severity\":\"notice\",\"meaning\":\"m\",\"name\":\"n\",\"typeLine\":\"t\",\"text\":\"x\"}]}"));
        Assert.Equal(["a", "b"], cards.Select(c => c.Id));
        Assert.Equal(ErrorSeverity.Degraded, cards[0].Severity);
        Assert.Equal(ErrorSeverity.Notice, cards[1].Severity);
        Assert.Contains("1 unknown severity", error);
    }

    [Fact]
    public void Read_ByteOrderMark_IsAccepted()
    {
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(System.Text.Encoding.UTF8.GetBytes(
            "{\"cards\":[{\"id\":\"a\",\"meaning\":\"m\",\"name\":\"n\",\"typeLine\":\"t\",\"text\":\"x\"}]}")).ToArray();
        var (cards, error) = ErrorCards.Read(new MemoryStream(bytes));
        Assert.Single(cards);
        Assert.Null(error);
    }

    [Fact]
    public void Bundled_File_LoadsWithoutError() => Assert.Null(ErrorCards.LoadError);

    [Fact]
    public void Get_Unknown_ReturnsFallbackKeepingTheId()
    {
        var card = ErrorCards.Get("nope");
        Assert.Equal("nope", card.Id);
        Assert.Equal(ErrorCards.Fallback("nope"), card);
        Assert.False(string.IsNullOrWhiteSpace(card.Name));
        Assert.False(string.IsNullOrWhiteSpace(card.Text));
        Assert.Contains("Error", card.TypeLine);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void Fallback_BlankId_StillHasAnId(string? id) => Assert.Equal("unknown-error", ErrorCards.Fallback(id).Id);

    private static MemoryStream Json(string text) => new(System.Text.Encoding.UTF8.GetBytes(text));

    [Fact]
    public void Read_MissingResource_NoCardsAndAReason()
    {
        var (cards, error) = ErrorCards.Read(null);
        Assert.Empty(cards);
        Assert.Contains("not embedded", error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"cards\": null}")]
    [InlineData("{\"cards\": 5}")]
    [InlineData("{\"cards\": [{\"id\": 5}]}")]
    public void Read_DamagedFile_NoCardsAndAReason_NeverThrows(string json)
    {
        var (cards, error) = ErrorCards.Read(Json(json));
        Assert.Empty(cards);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void Read_UnusableEntries_AreLeftOut_AndCounted()
    {
        const string good = "{\"id\":\"a\",\"meaning\":\"m\",\"name\":\"n\",\"typeLine\":\"t\",\"text\":\"x\"}";
        var (cards, error) = ErrorCards.Read(Json(
            "{\"cards\":[" + good + ", null, {\"id\":\"b\"}, {\"id\":\"c\",\"meaning\":\"m\",\"name\":\"n\",\"typeLine\":\"t\",\"text\":\" \"}, " + good + "]}"));
        Assert.Equal(["a"], cards.Select(c => c.Id));
        Assert.Contains("4 unusable", error);
    }

    [Fact]
    public void Read_GoodFile_NoError()
    {
        var (cards, error) = ErrorCards.Read(Json(
            "{\"cards\":[{\"id\":\"a\",\"meaning\":\"m\",\"name\":\"n\",\"typeLine\":\"t\",\"text\":\"x\",\"flavor\":null}]}"));
        Assert.Equal("a", Assert.Single(cards).Id);
        Assert.Null(error);
    }
}
