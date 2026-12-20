using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Logging;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using EternitiesMap.App.Presentation;
using EternitiesMap.App.Services;
using EternitiesMap.App.ViewModels;
using EternitiesMap.App.Views;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Packs;
using EternitiesMap.Packs.Images;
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
            // One handler for the app's lifetime; redirects are refused (the client checks hosts itself).
            var http = new SocketsHttpHandler { AllowAutoRedirect = false };
            var client = new ScryfallClient(http, new RequestGate(TimeSpan.FromMilliseconds(100), TimeProvider.System));
            var scryfallCache = new ScryfallDiskCache(AppPaths.ScryfallCache());
            var downloader = new ScryfallDownloader(client, scryfallCache);
            var ui = new AvaloniaUiDispatcher();
            var main = new MainWindowViewModel(new DispatcherClock(), links,
                (catalog, useScryfall) => new ImageCache(catalog, path => BitmapLoader.Load(path, BitmapLoader.MaxCardWidth), cardBack,
                    message => Logger.TryGet(LogEventLevel.Warning, "Images")?.Log(null, message), scryfallCache, useScryfall),
                downloader, ui);
            var menu = new StartMenuViewModel(services, links, main.ShowGame, AppPaths.UserPacks(), new SystemRandom(), downloader, ui);
            window = new MainWindow { DataContext = main };
            window.Closed += (_, _) =>
            {
                menu.CancelDownloadCommand.Execute(null);
                main.Dispose();
                http.Dispose();
            };
            main.ShowMenu(menu);
            WatchForCrashes(new CrashLog(AppPaths.Logs()), main, desktop);
            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Crash handling. An exception on the UI thread is logged and shown as "Something Has Gone Wrong" (keep going or quit);
    /// one that ends the process is logged as fatal and shown as "The End of Everything" on the next start. A task's
    /// unobserved exception is only logged.
    /// </summary>
    private static void WatchForCrashes(CrashLog log, MainWindowViewModel main, IClassicDesktopStyleApplicationLifetime desktop)
    {
        if (log.TakeUnseenFatal() is { } last)
            main.ShowNotice(ErrorCards.Get(ErrorCards.CriticalLogic), "Eternities Map closed unexpectedly last time.", last);

        // Errors that keep coming while the card is up (e.g. one thrown while drawing it) must not trap the app in a loop:
        // the third in a row is left unhandled and ends the process (logged as fatal by the handler below).
        var repeats = 0;
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            var path = log.Write(e.Exception, fatal: false);
            repeats = main.Notice?.Card.Id == ErrorCards.Unhandled ? repeats + 1 : 0;
            if (repeats >= 2) return;
            e.Handled = true;
            main.ShowNotice(ErrorCards.Get(ErrorCards.Unhandled), e.Exception.Message, path, () => desktop.Shutdown());
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            log.Write(e.ExceptionObject as Exception ?? new InvalidOperationException(e.ExceptionObject?.ToString()), fatal: true);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            log.Write(e.Exception, fatal: false);
            e.SetObserved();
        };
    }
}
