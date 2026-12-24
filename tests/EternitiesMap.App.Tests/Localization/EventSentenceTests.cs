using EternitiesMap.App.Presentation;
using EternitiesMap.Core.Events;
using static EternitiesMap.App.Tests.TestSupport.TestCards;

namespace EternitiesMap.App.Tests.Localization;

public class EventSentenceTests
{
    [Fact]
    public void PlayerNameWithBraces_IsShownLiterally() =>
        Assert.Equal("{0}{x}'s turn", EventText.For(new TurnAdvanced("{0}{x}", false))!.Text);

    [Fact]
    public void TwoDestinations_UseTheirOwnSentence()
    {
        Assert.Equal("Hellrode to A and B", EventText.For(new Planeswalked([Plane("A"), Plane("B")], true))!.Text);
        Assert.Equal("Hellrode to {0} and {1}", Strings.Event_HellrodeToTwo);
    }
}
