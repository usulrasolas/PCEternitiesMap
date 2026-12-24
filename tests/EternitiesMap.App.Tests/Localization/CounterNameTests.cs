using EternitiesMap.App.ViewModels;

namespace EternitiesMap.App.Tests.Localization;

public class CounterNameTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("  ", false)]
    [InlineData("counter", false)]
    [InlineData("Counters", false)]
    [InlineData("scroll", true)]
    public void OnlyARealNameCountsAsNamed(string? name, bool named) => Assert.Equal(named, BoardViewModel.IsNamedCounter(name));
}
