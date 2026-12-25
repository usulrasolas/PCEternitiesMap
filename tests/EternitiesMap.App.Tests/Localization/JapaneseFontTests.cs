using System.Globalization;
using Avalonia.Headless.XUnit;
using Avalonia.Media;

namespace EternitiesMap.App.Tests.Localization;

/// <summary>Neither Inter nor the title font has Japanese: the bundled Noto Sans JP supplies it, on any machine.</summary>
public class JapaneseFontTests
{
    [AvaloniaTheory]
    [InlineData('次')]
    [InlineData('ウ')]
    [InlineData('の')]
    [InlineData('。')]
    public void JapaneseCharactersComeFromTheBundledFont(char character)
    {
        Assert.True(FontManager.Current.TryMatchCharacter(character, FontStyle.Normal, FontWeight.Normal, FontStretch.Normal,
            FontFamily.Default, CultureInfo.GetCultureInfo("ja"), out var typeface));
        Assert.True(FontManager.Current.TryGetGlyphTypeface(typeface, out var glyphs));
        Assert.Equal("Noto Sans JP", glyphs.FamilyName);
    }
}
