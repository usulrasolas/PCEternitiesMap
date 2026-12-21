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
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
