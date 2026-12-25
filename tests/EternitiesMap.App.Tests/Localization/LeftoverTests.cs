using System.Globalization;
using EternitiesMap.App.Services;
using EternitiesMap.App.Tests.TestSupport;
using EternitiesMap.App.Tests.ViewModels;
using EternitiesMap.App.ViewModels;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Packs.Settings;
using static EternitiesMap.App.Tests.TestSupport.TestCards;

namespace EternitiesMap.App.Tests.Localization;

/// <summary>Points left open by the review of the Spanish and German translations.</summary>
[Collection(UiCultureCollection.Name)]
public sealed class LeftoverTests : IDisposable
{
    private readonly CultureInfo _before = CultureInfo.CurrentUICulture;
    private readonly StartMenuFixture _f = new();

    public void Dispose()
    {
        CultureInfo.CurrentUICulture = _before;
        _f.Dispose();
    }

    private static BoardViewModel Board(EternitiesMap.Core.Game game) =>
        new(game, new FakeImages(), new FakeClock(), new StartMenuFixture.FakeLinks(), () => { });

    /// <summary>A Japanese sentence puts no space or punctuation beside a name, so the report must not hold sentences.</summary>
    [Theory]
    [InlineData("de")]
    [InlineData("ja")]
    public void Report_HasNoPlayerName_AfterRedaction(string language)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        using var vm = Board(TestGames.Create([Plane("P0"), .. Planes(12, from: 1)], players: ["Annika", "Björn"], start: true));
        vm.Tracker!.NextTurnCommand.Execute(null);

        var report = new Redactor(null, null, ignoreCase: false).Redact(vm.Describe(), ["Annika", "Björn"]);

        Assert.DoesNotContain("Annika", report);
        Assert.DoesNotContain("Björn", report);
        Assert.Contains("TurnAdvanced \"Player 2\"", report);
    }

    [Fact]
    public void Report_NamesTheRefusedAction()
    {
        using var vm = Board(TestGames.Create([Plane("P0"), .. Planes(12, from: 1)], start: true));

        vm.ChooseCommand.Execute("top");

        Assert.Contains("refused: () => game.Choose(", vm.Describe());
    }

    [Fact]
    public void NoPlanesCard_DescribesItInEnglish_WhileTheBannerIsTranslated()
    {
        var menu = _f.Menu();
        string? details = null;
        menu.ShowError = (_, text) => details = text;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");

        menu.NewGameCommand.Execute(null);

        Assert.Equal("No cards are enabled — turn on at least one card set", details);
        Assert.StartsWith("Keine Karten", menu.Banner);
    }

    [Theory]
    [InlineData("DE")]
    [InlineData("de")]
    public void ASavedCode_SelectsItsLanguage_InAnyCase(string saved)
    {
        _f.Store = new StartMenuFixture.FakeStore(new UserSettings { Language = saved });

        Assert.Equal("de", _f.Menu().SelectedLanguage.Code);
    }

    /// <summary>The label reads one file's status, so the three must say the same.</summary>
    [Theory]
    [InlineData("es")]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("ja")]
    public void ReviewStatus_AgreesAcrossTheThreeFiles(string language)
    {
        var culture = CultureInfo.GetCultureInfo(language);
        var app = Strings.ResourceManager.GetString("ReviewStatus", culture);

        Assert.Equal(app, EternitiesMap.Core.CoreStrings.ResourceManager.GetString("ReviewStatus", culture));
        Assert.Equal(app, EternitiesMap.Packs.PackStrings.ResourceManager.GetString("ReviewStatus", culture));
    }
}
