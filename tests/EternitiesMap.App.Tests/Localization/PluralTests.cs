using System.Globalization;
using EternitiesMap.App.Presentation;

namespace EternitiesMap.App.Tests.Localization;

public class PluralTests
{
    [Theory]
    [InlineData(1, "en", "one 1")]
    [InlineData(0, "en", "other 0")]
    [InlineData(2, "en", "other 2")]
    [InlineData(0, "fr", "one 0")]
    [InlineData(1, "fr", "one 1")]
    [InlineData(2, "fr", "other 2")]
    public void PicksTheFormForTheUiLanguage(int n, string language, string expected)
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(language);
            Assert.Equal(expected, Plural.Format(n, "one {0}", "other {0}"));
        }
        finally { CultureInfo.CurrentUICulture = before; }
    }

    [Fact]
    public void ExtraArgumentsStartAtOne() => Assert.Equal("2 of 5", Plural.Format(2, "{0} of {1}", "{0} of {1}", 5));
}
