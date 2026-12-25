using Avalonia;
using Avalonia.Headless;
using EternitiesMap.App.Tests;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace EternitiesMap.App.Tests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<EternitiesMap.App.App>()
            .UseSkia()
            .WithInterFont()
            .With(EternitiesMap.App.App.Fonts)
            .With(EternitiesMap.App.App.Compositor())
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
