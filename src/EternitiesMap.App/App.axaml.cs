using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Logging;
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

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var services = AppServices.Load(AppPaths.BuiltInPacks(AppContext.BaseDirectory), AppPaths.UserPacks(),
                new JsonUserSettingsStore(AppPaths.SettingsFile()));
            MainWindow? window = null;
            var links = new LauncherLinkOpener(() => window);
            var cardBack = BitmapLoader.CardBack();
            var main = new MainWindowViewModel(new DispatcherClock(), links,
                catalog => new ImageCache(catalog, path => BitmapLoader.Load(path, BitmapLoader.MaxCardWidth), cardBack,
                    message => Logger.TryGet(LogEventLevel.Warning, "Images")?.Log(null, message)));
            window = new MainWindow { DataContext = main };
            window.Closed += (_, _) => main.Dispose();
            main.ShowMenu(new StartMenuViewModel(services, links, main.ShowGame, AppPaths.UserPacks(), new SystemRandom()));
            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
