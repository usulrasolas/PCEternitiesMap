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

    [Fact]
    public void Get_Unknown_Throws() => Assert.Throws<ArgumentException>(() => ErrorCards.Get("nope"));
}
