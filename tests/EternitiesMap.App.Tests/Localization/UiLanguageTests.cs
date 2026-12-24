using System.Globalization;
using EternitiesMap.App.Services;

namespace EternitiesMap.App.Tests.Localization;

public class UiLanguageTests
{
    [Theory]
    [InlineData("", "de-DE")]
    [InlineData("zz", "en-US")]
    [InlineData("!!", "ja-JP")]
    [InlineData("en", "fr-FR")]
    [InlineData("EN", "fr-FR")]
    public void UnsupportedChoicesResolveToEnglish(string setting, string os) =>
        Assert.Equal("en", UiLanguage.Resolve(setting, new CultureInfo(os)).Name);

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
