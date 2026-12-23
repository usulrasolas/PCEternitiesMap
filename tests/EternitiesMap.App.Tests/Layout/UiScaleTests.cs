using Avalonia;
using EternitiesMap.App.Layout;

namespace EternitiesMap.App.Tests.Layout;

public class UiScaleTests
{
    [Theory]
    [InlineData(1280, 720, 1.0)]     // below the reference: base size
    [InlineData(1920, 1080, 1.0)]
    [InlineData(2560, 1440, 4.0 / 3)]
    [InlineData(3840, 2160, 2.0)]    // 4K TV
    [InlineData(3440, 1440, 4.0 / 3)] // ultrawide: limited by height
    [InlineData(1080, 1920, 1.0)]    // portrait: limited by width, never below 1
    [InlineData(7680, 4320, 3.0)]    // capped
    [InlineData(0, 0, 1.0)]          // first layout pass
    public void For_IsTheSmallerRatioAgainst1080p_ClampedToOneAndMax(double width, double height, double expected) =>
        Assert.Equal(expected, UiScale.For(new Size(width, height)), 6);
}
