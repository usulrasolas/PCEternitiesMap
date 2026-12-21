using EternitiesMap.App.Presentation;
using EternitiesMap.Core;
using EternitiesMap.Core.Cards;
using static EternitiesMap.App.Tests.TestSupport.TestCards;

namespace EternitiesMap.App.Tests.Presentation;

public class DeckPreviewTests
{
    private static readonly IReadOnlyList<CardDef> Cards =
        [.. Planes(3, from: 1), Phen("X"), Phen("Y")];

    [Theory]
    [InlineData(PhenomenonMode.Official, "Planar deck: 5 cards (3 planes, 2 phenomena)")]
    [InlineData(PhenomenonMode.OnMap, "Planar deck: 5 cards (3 planes, 2 phenomena)")]
    [InlineData(PhenomenonMode.Classic, "Planar deck: 3 planes · 2 phenomena rolled separately (Classic)")]
    [InlineData(PhenomenonMode.Off, "Planar deck: 3 planes · phenomena off")]
    public void Preview_CountsWhatTheGameWillDeal(PhenomenonMode mode, string expected) =>
        Assert.Equal(expected, DeckPreview.For(Cards, mode));

    [Fact]
    public void Preview_Singular_AndEmpty()
    {
        Assert.Equal("Planar deck: 1 card (1 plane, 0 phenomena)", DeckPreview.For([Plane("A")], PhenomenonMode.Official));
        Assert.Equal("Planar deck: 2 cards (1 plane, 1 phenomenon)", DeckPreview.For([Plane("A"), Phen("X")], PhenomenonMode.Official));
        Assert.Equal("Planar deck: no cards — turn on at least one card set", DeckPreview.For([], PhenomenonMode.Classic));
        Assert.Equal("Planar deck: no planes — turn on at least one card set with planes",
            DeckPreview.For([Phen("X"), Phen("Y")], PhenomenonMode.Off));
    }

    [Theory]
    [InlineData(0, "Deck: empty")]
    [InlineData(1, "Deck: 1 card")]
    [InlineData(37, "Deck: 37 cards")]
    public void CardsLeft(int n, string expected) => Assert.Equal(expected, DeckPreview.CardsLeft(n));
}
