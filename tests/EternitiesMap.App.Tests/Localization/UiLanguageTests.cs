using System.Globalization;
using EternitiesMap.App.Services;

namespace EternitiesMap.App.Tests.Localization;

[Collection(UiCultureCollection.Name)]
public class UiLanguageTests
{
    [Theory]
    [InlineData("", "fr-FR")]
    [InlineData("zz", "en-US")]
    [InlineData("!!", "ja-JP")]
    [InlineData("en", "fr-FR")]
    [InlineData("EN", "fr-FR")]
    public void UnsupportedChoicesResolveToEnglish(string setting, string os) =>
        Assert.Equal("en", UiLanguage.Resolve(setting, new CultureInfo(os)).Name);

    [Theory]
    [InlineData("", "de-DE", "de")]
    [InlineData("", "es-MX", "es")]
    [InlineData("fr", "de-AT", "de")]
    [InlineData("es", "de-DE", "es")]
    public void SupportedLanguagesAreUsed(string setting, string os, string expected) =>
        Assert.Equal(expected, UiLanguage.Resolve(setting, new CultureInfo(os)).Name);

    [Fact]
    public void Apply_ChangesTheUiCultureOnly()
    {
        var (ui, format, byDefault) = (CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture, CultureInfo.DefaultThreadCurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            UiLanguage.Apply(CultureInfo.GetCultureInfo("en"));
            Assert.Equal("en", CultureInfo.CurrentUICulture.Name);
            Assert.Equal("en", CultureInfo.DefaultThreadCurrentUICulture?.Name);
            Assert.Equal("de-DE", CultureInfo.CurrentCulture.Name);
        }
        finally
        {
            (CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture, CultureInfo.DefaultThreadCurrentUICulture) = (ui, format, byDefault);
        }
    }
}
