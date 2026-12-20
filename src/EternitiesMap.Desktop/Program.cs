using Avalonia;
using EternitiesMap.App;

namespace EternitiesMap.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        App.App.BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
}
