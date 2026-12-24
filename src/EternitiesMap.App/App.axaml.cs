using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Logging;
using Avalonia.Input.Platform;
using Avalonia.Markup.Xaml;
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
            // Crash reports (Services/CrashReporter): the host's reporter, or one of our own when started another way,
            // installing the process handlers if the host hasn't already. Its app log takes the notes below.
            var crashes = CrashReporter.EnsureInstalled(new CrashLog(AppPaths.Logs()));
            var appLog = crashes.AppLog;
            appLog.Write($"Eternities Map {CrashLog.AppVersion} started (session {CrashLog.SessionId})");
            var services = AppServices.Load(AppPaths.BuiltInPacks(AppContext.BaseDirectory), AppPaths.UserPacks(),
                new JsonUserSettingsStore(AppPaths.SettingsFile()));
            foreach (var warning in services.StartupWarnings) appLog.Write("Startup warning: " + warning);
            MainWindow? window = null;
            IDisposable? uiThreadWatch = null;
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
                    message =>
                    {
                        Logger.TryGet(LogEventLevel.Warning, "Images")?.Log(null, message);
                        appLog.Write("Images: " + message);
                    }, scryfallCache, useScryfall),
                downloader, ui);
            var menu = new StartMenuViewModel(services, links, main.ShowGame, AppPaths.UserPacks(), new SystemRandom(), downloader, ui);
            window = new MainWindow { DataContext = main };
            window.Closed += (_, _) =>
            {
                uiThreadWatch?.Dispose();
                menu.CancelDownloadCommand.Execute(null);
                main.Dispose();
                http.Dispose();
            };
            main.ShowMenu(menu);
            crashes.Context = main.DescribeState;
            crashes.PlayerNames = main.PlayerNames;
            main.CopyText = text => window.Clipboard is { } clipboard
                ? clipboard.SetTextAsync(text)
                : Task.FromException(new InvalidOperationException("Clipboard isn't available"));
            uiThreadWatch = crashes.WatchUiThread(main, () => desktop.Shutdown());
            if (crashes.Log.TakeUnseenFatal() is { } lastCrash)
                main.ShowNotice(ErrorCards.Get(ErrorCards.CriticalLogic), "Eternities Map closed unexpectedly last time.", lastCrash,
                    fingerprint: CrashLog.ReadFingerprint(lastCrash));
            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
