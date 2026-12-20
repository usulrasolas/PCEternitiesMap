using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using EternitiesMap.App.Services;
using EternitiesMap.App.ViewModels;
using EternitiesMap.App.Views;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Packs;
using EternitiesMap.Packs.Settings;

namespace EternitiesMap.App;

public partial class App : Application
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    private static readonly object PendingPlaceholder = new();

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var services = AppServices.Load(AppPaths.BuiltInPacks(AppContext.BaseDirectory), AppPaths.UserPacks(),
                new JsonUserSettingsStore(AppPaths.SettingsFile()));
            MainWindow? window = null;
            var links = new LauncherLinkOpener(() => window);
            // Task 7 supplies the Avalonia bitmap loader and the drawn card-back placeholder.
            var main = new MainWindowViewModel(new DispatcherClock(), links,
                catalog => new ImageCache(catalog, _ => null, PendingPlaceholder));
            window = new MainWindow { DataContext = main };
            main.ShowMenu(new StartMenuViewModel(services, links, main.ShowGame, AppPaths.UserPacks(), new SystemRandom()));
            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
