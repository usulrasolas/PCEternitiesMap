using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using EternitiesMap.App.Views;

namespace EternitiesMap.App.Tests.Views;

public sealed class EmbeddedFontTests
{
    private static FontFamily Resource(string key)
    {
        Assert.True(Application.Current!.TryFindResource(key, out var value), key);
        return Assert.IsType<FontFamily>(value);
    }

    [AvaloniaTheory]
    [InlineData("TitleFont", "Planewalker")]
    [InlineData("SymbolFont", "Planewalker Dings")]
    public void FontResources_ResolveToTheEmbeddedFace_NotAFallback(string key, string family)
    {
        var typeface = new Typeface(Resource(key));
        Assert.True(FontManager.Current.TryGetGlyphTypeface(typeface, out var glyphs));
        Assert.Equal(family, glyphs.FamilyName);
    }

    [AvaloniaFact]
    public void StartMenu_TabHeaders_And_NewGame_UseTitleFont()
    {
        var title = Resource("TitleFont");
        var view = new StartMenuView();
        var window = new Window { Content = view };
        window.Show();
        foreach (var tab in view.GetVisualDescendants().OfType<TabItem>())
            Assert.Equal(title, tab.FontFamily);
        var newGame = view.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "New Game");
        Assert.Equal(title, newGame.FontFamily);
    }
}
