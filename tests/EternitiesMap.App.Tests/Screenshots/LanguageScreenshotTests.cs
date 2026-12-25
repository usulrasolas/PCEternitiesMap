using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EternitiesMap.App.Tests.Localization;

namespace EternitiesMap.App.Tests.Screenshots;

/// <summary>The same screens in each translation, for looking at: longer words must not be clipped.</summary>
[Trait("Category", "Screenshots")]
[Collection(UiCultureCollection.Name)]
public sealed class LanguageScreenshotTests
{
    [AvaloniaTheory]
    [InlineData("es")]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("ja")]
    public void Screens(string language)
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            foreach (var (width, height) in new[] { (1280, 720), (1080, 1920) })
            {
                using (var menu = new ScreenshotTests.Stack())
                {
                    menu.Window.Show();
                    Dispatcher.UIThread.RunJobs();
                    foreach (var (tab, name) in new[] { (1, "settings"), (3, "card-sets"), (4, "players") })
                    {
                        menu.Window.GetVisualDescendants().OfType<TabControl>().First().SelectedIndex = tab;
                        ScreenshotTests.Capture(menu.Window, $"{language}-menu-{name}", width, height);
                    }
                }
                using var board = new ScreenshotTests.Stack();
                board.StartGame("pca:aretopolis");
                ScreenshotTests.Capture(board.Window, $"{language}-board-idle", width, height);
                board.Board.PlaneswalkCommand.Execute(null);
                ScreenshotTests.Capture(board.Window, $"{language}-board-choosing", width, height);
            }
        }
        finally { CultureInfo.CurrentUICulture = before; }
    }
}
