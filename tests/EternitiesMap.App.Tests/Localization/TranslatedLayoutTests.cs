using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EternitiesMap.App.Controls;
using EternitiesMap.App.Tests.Screenshots;
using EternitiesMap.App.Views;

namespace EternitiesMap.App.Tests.Localization;

[Collection(UiCultureCollection.Name)]
public sealed class TranslatedLayoutTests
{
    private static void Settle(Window window)
    {
        window.Show();
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }

    [AvaloniaTheory]
    [InlineData("es", 1280, 720)]
    [InlineData("es", 1080, 1920)]
    [InlineData("de", 1280, 720)]
    [InlineData("de", 1080, 1920)]
    [InlineData("fr", 1280, 720)]
    [InlineData("fr", 1080, 1920)]
    [InlineData("ja", 1280, 720)]
    [InlineData("ja", 1080, 1920)]
    public void BoardTextFits(string language, int width, int height)
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            using var stack = new ScreenshotTests.Stack();
            stack.StartGame("pca:aretopolis");
            stack.Window.Width = width;
            stack.Window.Height = height;
            Settle(stack.Window);
            var view = stack.Window.GetVisualDescendants().OfType<BoardView>().Single();
            var cut = new List<string>();

            var status = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "StatusText");
            const string name = "Alexandra";
            string[] lines =
            [
                string.Format(Strings.Status_TurnIdle, name), Strings.Status_Idle, Strings.Status_WalkTargetHellride,
                string.Format(Strings.Status_Phenomenon, "Interplanar Tunnel"), string.Format(Strings.Status_Merge, "Spatial Merging"),
                string.Format(Strings.Status_RevealAll, "Pools of Becoming", 3), string.Format(Strings.Status_Scry, "Stairs to Infinity", "Aretopolis"),
            ];
            foreach (var line in lines)
            {
                stack.Board.Status = line;
                Settle(stack.Window);
                if (status.TextLayout.TextLines.Any(l => l.HasOverflowed || l.HasCollapsed)) cut.Add("status: " + line);
            }

            foreach (var button in view.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Bounds.Width > 0))
                foreach (var text in button.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text is not null))
                {
                    var right = text.TranslatePoint(new Point(text.TextLayout.WidthIncludingTrailingWhitespace, 0), button)!.Value.X;
                    if (right > button.Bounds.Width + 0.5) cut.Add($"button: {text.Text} ({right:F0} > {button.Bounds.Width:F0})");
                }

            Assert.True(cut.Count == 0, string.Join("\n", cut));
        }
        finally { CultureInfo.CurrentUICulture = before; }
    }

    [Theory]
    [InlineData("Phenomena", true)]
    [InlineData("Alex & Jo, 2!", true)]
    [InlineData("Fenómenos", false)]
    [InlineData("Phänomene", false)]
    [InlineData("José", false)]
    public void TheTitleFontHasNoAccentedLetters(string text, bool drawable) => Assert.Equal(drawable, TitleFonts.CanDraw(text));

    [AvaloniaTheory]
    [InlineData("en", true)]
    [InlineData("de", false)]
    [InlineData("es", false)]
    [InlineData("fr", false)]
    [InlineData("ja", false)]
    public void HeadingsUseAFontThatCanDrawThem(string language, bool titleFont)
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            using var stack = new ScreenshotTests.Stack();
            Settle(stack.Window);
            var tab = stack.Window.GetVisualDescendants().OfType<TabItem>().First();
            Assert.Equal(titleFont, tab.FontFamily.Name.Contains("Planewalker", StringComparison.Ordinal));
        }
        finally { CultureInfo.CurrentUICulture = before; }
    }

    /// <summary>Nothing on screen in German is still an English string that German words differently.</summary>
    [AvaloniaFact]
    public void GermanScreens_ShowNoEnglishInterfaceText()
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            var english = CultureInfo.GetCultureInfo("en");
            var german = CultureInfo.GetCultureInfo("de");
            var leftovers = new HashSet<string>(StringComparer.Ordinal);
            var set = Strings.ResourceManager.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: true)!;
            foreach (System.Collections.DictionaryEntry entry in set)
                if ((string)entry.Value! != Strings.ResourceManager.GetString((string)entry.Key, german))
                    leftovers.Add((string)entry.Value!);
            Assert.NotEqual(Strings.ResourceManager.GetString("StartMenu_NewGame", english),
                Strings.ResourceManager.GetString("StartMenu_NewGame", german));

            CultureInfo.CurrentUICulture = german;
            var seen = new List<string>();
            void Collect(Window window) => seen.AddRange(window.GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.IsEffectivelyVisible && t.Text is { } text && leftovers.Contains(text)).Select(t => t.Text!));

            using (var menu = new ScreenshotTests.Stack())
            {
                Settle(menu.Window);
                for (var tab = 0; tab < 5; tab++)
                {
                    menu.Window.GetVisualDescendants().OfType<TabControl>().First().SelectedIndex = tab;
                    Settle(menu.Window);
                    Collect(menu.Window);
                }
            }
            using var board = new ScreenshotTests.Stack();
            board.StartGame("pca:aretopolis");
            Settle(board.Window);
            Collect(board.Window);
            board.Board.ToggleLogCommand.Execute(null);
            Settle(board.Window);
            Collect(board.Window);
            board.Board.MenuCommand.Execute(null);
            Settle(board.Window);
            Collect(board.Window);

            Assert.Empty(seen.Distinct());
        }
        finally { CultureInfo.CurrentUICulture = before; }
    }

    /// <summary>Japanese glyphs reach just below their line box; a clipping status line shaves the second row.</summary>
    [AvaloniaFact]
    public void TheStatusLine_DoesNotClipItsGlyphs()
    {
        using var stack = new ScreenshotTests.Stack();
        stack.StartGame();
        Settle(stack.Window);
        Assert.False(stack.Window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "StatusText").ClipToBounds);
    }
}
