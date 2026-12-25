using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EternitiesMap.App.Services;
using EternitiesMap.App.Tests.TestSupport;
using EternitiesMap.App.Tests.ViewModels;
using EternitiesMap.App.ViewModels;
using EternitiesMap.App.Views;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Packs.Settings;

namespace EternitiesMap.App.Tests.Localization;

/// <summary>Tests that change the process-wide UI language must not run beside tests that read text.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class UiCultureCollection
{
    public const string Name = "UI culture";
}

[Collection(UiCultureCollection.Name)]
public sealed class LanguagePickerTests : IDisposable
{
    private readonly StartMenuFixture _f = new();
    private readonly CultureInfo? _default = CultureInfo.DefaultThreadCurrentUICulture;
    private readonly CultureInfo _current = CultureInfo.CurrentUICulture;
    private readonly CultureInfo _os = UiLanguage.OperatingSystem;

    public LanguagePickerTests() => UiLanguage.OperatingSystem = CultureInfo.GetCultureInfo("en-US");

    public void Dispose()
    {
        CultureInfo.DefaultThreadCurrentUICulture = _default;
        CultureInfo.CurrentUICulture = _current;
        UiLanguage.OperatingSystem = _os;
        _f.Dispose();
    }

    [Fact]
    public void Choices_MarkUncheckedTranslations()
    {
        var menu = _f.Menu();

        Assert.Equal(["System default", "English", "Español (Not Checked by Native Speaker)", "Deutsch (Not Checked by Native Speaker)",
            "Français (Not Checked by Native Speaker)",
            "日本語 (Not Checked by Native Speaker)"],
            menu.Languages.Select(l => l.Label));
        Assert.Equal("", menu.SelectedLanguage.Code);
    }

    [Fact]
    public void ALanguageThisBuildLacks_ShowsSystemDefault_AndIsKept()
    {
        _f.Store = new StartMenuFixture.FakeStore(new UserSettings { Language = "it" });
        var menu = _f.Menu();

        menu.SelectedLanguage = menu.SelectedLanguage; // what the combo box writes back on load

        Assert.Equal("", menu.SelectedLanguage.Code);
        Assert.Equal(0, _f.Store.Saves);
    }

    [AvaloniaFact]
    public void Picking_SavesAndRebuildsTheMenu_KeepingPlayersAndTab()
    {
        _f.WritePack(_f.BuiltIn, "one", StartMenuFixture.Pack("one",
            extra: """, "strings": { "es": { "name": "Uno" } }"""));
        var services = _f.Services();
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        StartMenuViewModel Create() => new(services, _f.Links, main.ShowGame, _f.User, new SystemRandom(1));
        main.ShowMenu(Create(), Create);
        var window = new MainWindow { DataContext = main, Width = 1280, Height = 800 };
        window.Show();
        var first = main.Menu!;
        first.Players.NewName = "Ann";
        first.Players.AddCommand.Execute(null);
        first.Players.NewName = "Bo";
        first.Players.AddCommand.Execute(null);
        first.SelectedTab = 1;

        first.SelectedLanguage = first.Languages.Single(l => l.Code == "es");
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var menu = main.Menu!;
        Assert.NotSame(first, menu);
        Assert.Equal("es", _f.Store.Saved!.Language);
        Assert.Equal(["Ann", "Bo"], menu.Players.Names.Select(n => n.Name));
        Assert.Equal(1, menu.SelectedTab);
        Assert.Equal("Uno", menu.Packs.Single().Name);
        var view = window.GetVisualDescendants().OfType<StartMenuView>().Single();
        Assert.Contains(view.GetVisualDescendants().OfType<Button>(), b => b.Content as string == "Nueva partida");
    }

    [AvaloniaFact]
    public void ErrorCardButtons_FollowALanguageChange()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var window = new MainWindow { DataContext = main, Width = 1280, Height = 800 };
        window.Show();
        string[] Buttons() => new[] { "ErrorOkButton", "ErrorCopyButton", "ErrorGitHubButton", "ErrorLogButton", "ErrorQuitButton" }
            .Select(n => window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == n).Content as string ?? "").ToArray();
        void Show()
        {
            main.ShowNotice(EternitiesMap.App.Presentation.ErrorCards.Get("no-planes"), "details");
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
        Show();
        Assert.Equal(["OK", "Copy report", "Report on GitHub", "Open log folder", "Quit"], Buttons());
        main.Notice = null;

        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("es");
        Show();

        Assert.Equal(["Aceptar", "Copiar informe", "Informar en GitHub", "Abrir carpeta de registros", "Salir"], Buttons());
    }
}
