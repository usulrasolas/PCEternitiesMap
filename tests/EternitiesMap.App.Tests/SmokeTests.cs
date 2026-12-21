using Avalonia.Headless.XUnit;
using EternitiesMap.App.Tests.TestSupport;
using EternitiesMap.App.Tests.ViewModels;
using EternitiesMap.App.ViewModels;
using EternitiesMap.App.Views;

namespace EternitiesMap.App.Tests;

public class SmokeTests
{
    [AvaloniaFact]
    public void MainWindow_Opens_WithTitle()
    {
        var window = new MainWindow { DataContext = new MainWindowViewModel(new FakeClock(), new StartMenuFixture.FakeLinks(), (_, _) => new FakeImages()) };
        window.Show();

        Assert.Equal("Eternities Map", window.Title);
        Assert.NotNull(window.Content);
    }
}
