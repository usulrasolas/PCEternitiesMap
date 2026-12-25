using System.Globalization;
using EternitiesMap.App.Services;
using EternitiesMap.App.Tests.TestSupport;
using EternitiesMap.App.Tests.ViewModels;
using EternitiesMap.App.ViewModels;
using EternitiesMap.Packs.Settings;
using static EternitiesMap.App.Tests.TestSupport.TestCards;

namespace EternitiesMap.App.Tests.Localization;

/// <summary>Bug reports and the app log are read by the maintainer: no translated text, and names stay findable.</summary>
public class EnglishReportTests
{
    [Fact]
    public void BoardReport_ListsEvents_NotTranslatedMessages()
    {
        var game = TestGames.Create([Plane("P0"), .. Planes(12, from: 1)], players: ["Ann", "Bo"], start: true);
        using var vm = new BoardViewModel(game, new FakeImages(), new FakeClock(), new StartMenuFixture.FakeLinks(), () => { });
        vm.Tracker!.NextTurnCommand.Execute(null);
        vm.ShowReason("a translated refusal");
        vm.PlaneswalkCommand.Execute(null);
        vm.ChaosCommand.Execute(null);

        var report = vm.Describe();

        Assert.Contains("Recent events (newest first):", report);
        Assert.Contains("TurnAdvanced \"Bo\"", report);
        Assert.DoesNotContain("'s turn", report);
        Assert.DoesNotContain("a translated refusal", report);
        Assert.Contains("undo: available", report);
    }

    private sealed class TwoLanguageStore : IUserSettingsStore
    {
        public (UserSettings Settings, string? Warning) Load() => (new UserSettings(), "loaded");
        public string? WarningIn(CultureInfo language) => language.Name == "de" ? "Warnung" : "warning";
        public void Save(UserSettings s) { }
    }

    [Fact]
    public void SettingsWarning_IsShownInTheChosenLanguage_AndLoggedInEnglish()
    {
        var before = CultureInfo.CurrentUICulture;
        var nowhere = Path.Combine(Path.GetTempPath(), "em-none-" + Guid.NewGuid().ToString("N"));
        try
        {
            var services = AppServices.Load(nowhere, nowhere, new TwoLanguageStore(),
                _ => CultureInfo.CurrentUICulture = new CultureInfo("de"));
            Assert.Equal("Warnung", services.StartupWarnings[0]);
            Assert.Equal("warning", services.LogWarnings[0]);
        }
        finally { CultureInfo.CurrentUICulture = before; }
    }
}
