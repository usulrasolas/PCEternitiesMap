using System.Globalization;
using EternitiesMap.App.ViewModels;
using EternitiesMap.Core.Cards;
using EternitiesMap.Packs.Manifest;

namespace EternitiesMap.App.Tests.Localization;

public class CounterNameTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("  ", false)]
    [InlineData("counter", false)]
    [InlineData("Counters", false)]
    [InlineData("scroll", true)]
    public void OnlyARealNameCountsAsNamed(string? name, bool named) =>
        Assert.Equal(named, new CardDef("p:c", "C", CardKind.Plane, name, []).HasNamedCounter);

    [Fact]
    public void StandardPackOptions_ShowResourceLabels()
    {
        var option = new PackOptionItemViewModel("p", StandardPackOptions.IncludePlanes with { Label = "anything" }, true, _ => { });
        Assert.Equal(Strings.CardSets_IncludePlanes, option.Label);
        Assert.Equal("Include planes", option.Label);
    }

    [Fact]
    public void DownloadedSize_UsesTheUiLanguagesNumberStyle()
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("de");
            Assert.StartsWith("1,5", StartMenuViewModel.Megabytes(1.5));
        }
        finally { CultureInfo.CurrentUICulture = before; }
    }
}
