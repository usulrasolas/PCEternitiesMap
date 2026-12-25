using Avalonia.Media;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Logging;
using Avalonia.Input.Platform;
using Avalonia.Markup.Xaml;
using Avalonia.Rendering.Composition;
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
    /// <summary>Characters Inter lacks (Japanese) come from the bundled Noto Sans JP, not from whatever the system has.</summary>
    public static FontManagerOptions Fonts => new()
    {
        FontFallbacks = [new FontFallback { FontFamily = new FontFamily("avares://EternitiesMap.App/Assets/Fonts#Noto Sans JP") }],
    };

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .With(Fonts)
            .With(Compositor())
            .LogToTrace();

    /// <summary>
    /// Each changed spot is redrawn on its own. By default the compositor merges scattered ones into large rectangles,
    /// which makes the twinkling stars about ten times as costly. 16 is also the most stars that twinkle at once
    /// (Layout/TwinkleSchedule). The tests use the same options.
    /// </summary>
    internal static CompositionOptions Compositor() => new()
    {
        UseRegionDirtyRectClipping = true,
        MaxDirtyRects = 16,
    };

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
            // Present from here until the app closes properly (Services/SessionMarker): a marker found now belongs
            // to a session that never got that far.
            var marker = new SessionMarker(AppPaths.Logs());
            var unclean = marker.Begin(CrashLog.AppVersion);
            desktop.Exit += (_, _) => marker.End();
            // Also when the system asks the process to end (SIGTERM at logout or shutdown, Environment.Exit): that
            // is a proper close as far as the app can tell. Not raised for a crash, so a crash still leaves the marker.
            AppDomain.CurrentDomain.ProcessExit += (_, _) => marker.End();
            if (unclean is not null)
                appLog.Write($"The previous session did not close properly (process {unclean.ProcessId}, started "
                    + $"{unclean.StartedUtc?.ToString("O", System.Globalization.CultureInfo.InvariantCulture) ?? "unknown"}, version {unclean.Version ?? "unknown"})");
            // The interface language, before any text is produced: the system's until the settings have been read.
            var system = System.Globalization.CultureInfo.CurrentUICulture;
            UiLanguage.OperatingSystem = system;
            UiLanguage.Apply(UiLanguage.Resolve("", system));
            var services = AppServices.Load(AppPaths.BuiltInPacks(AppContext.BaseDirectory), AppPaths.UserPacks(),
                new JsonUserSettingsStore(AppPaths.SettingsFile()),
                settings => UiLanguage.Apply(UiLanguage.Resolve(settings.Language, system)));
            foreach (var warning in services.LogWarnings) appLog.Write("Startup warning: " + warning);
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
            StartMenuViewModel NewMenu() => new(services, links, main.ShowGame, AppPaths.UserPacks(), new SystemRandom(), downloader, ui);
            window = new MainWindow { DataContext = main };
            window.Closed += (_, _) =>
            {
                uiThreadWatch?.Dispose();
                main.Menu?.CancelDownloadCommand.Execute(null);
                main.Dispose();
                http.Dispose();
            };
            main.ShowMenu(NewMenu(), NewMenu);
            crashes.Context = main.DescribeState;
            crashes.PlayerNames = main.PlayerNames;
            main.CopyText = text => window.Clipboard is { } clipboard
                ? clipboard.SetTextAsync(text)
                : Task.FromException(new InvalidOperationException("Clipboard isn't available"));
            uiThreadWatch = crashes.WatchUiThread(main, () => desktop.Shutdown());
            ShowStartupNotice(main, crashes, unclean);
            GraphicsProbe.Attach(window, appLog.Write);
            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// What the app says first about how the last session ended, if anything. A fatal crash report from it: "The End
    /// of Everything", with the report. Only its marker (Services/SessionMarker): something the crash handlers could
    /// not see, or the system ending the app; not known to be a fault, so the mild card and no claim that it was one.
    /// </summary>
    internal static void ShowStartupNotice(MainWindowViewModel main, CrashReporter crashes, PreviousSession? unclean)
    {
        if (crashes.Log.TakeUnseenFatal() is { } lastCrash)
            main.ShowNotice(ErrorCards.Get(ErrorCards.CriticalLogic), "Eternities Map closed unexpectedly last time.", lastCrash,
                fingerprint: CrashLog.ReadFingerprint(lastCrash));
        else if (unclean is not null)
            main.ShowNotice(ErrorCards.Get(ErrorCards.ExpectedException), PreviousSessionText(unclean), logFolder: crashes.Log.Folder);
    }

    /// <summary>What the start-up notice says about a session that left its marker behind and no fatal crash report.</summary>
    internal static string PreviousSessionText(PreviousSession previous)
    {
        var when = previous.StartedUtc is { } started
            ? $" (the session started {started.ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)})"
            : "";
        return $"Eternities Map may not have closed properly last time{when}. The app did not record a crash: the system may have "
            + "ended it (a shutdown, a forced quit), or it failed in a way the app could not record. Nothing needs doing. "
            + $"If you see this often, {AppLog.FileName} in the log folder may show what led up to it.";
    }
}
