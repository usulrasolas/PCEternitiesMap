using Avalonia.Threading;
using EternitiesMap.App.Presentation;
using EternitiesMap.App.ViewModels;

namespace EternitiesMap.App.Services;

/// <summary>
/// Catches crashes and writes reports someone can send. The desktop host creates it first thing (so crashes during
/// start-up are reported too) and installs the process-wide handlers; the app adds the UI-thread handler once its
/// window exists, and supplies <see cref="Context"/> (settings, game state, recent messages) for the reports.
/// </summary>
public sealed class CrashReporter(CrashLog log)
{
    private static readonly object BootstrapGate = new();
    private static CrashReporter? _current;

    /// <summary>The reporter the desktop host (or the app fallback) installed; null in tests and when hosted elsewhere.</summary>
    public static CrashReporter? Current
    {
        get => _current;
        set => _current = value;
    }

    /// <summary>
    /// Test seam: replaces the real process-wide event subscriptions so install idempotence can be tested without
    /// touching the process crash events. Null uses AppDomain/TaskScheduler.
    /// </summary>
    internal static Action<CrashReporter>? ProcessHandlerInstallHook { get; set; }

    private int _handlersInstalled;

    /// <summary>True once <see cref="InstallProcessHandlers"/> has installed the subscriptions on this instance.</summary>
    internal bool ProcessHandlersInstalled => Volatile.Read(ref _handlersInstalled) != 0;

    /// <summary>
    /// Returns <see cref="Current"/> if present; otherwise creates a reporter for <paramref name="log"/> and makes it
    /// Current. Always ensures the process-wide handlers are installed exactly once. The desktop host calls this
    /// first, and the app calls it again as a fallback when started without the host.
    /// </summary>
    public static CrashReporter EnsureInstalled(CrashLog log)
    {
        lock (BootstrapGate)
        {
            var reporter = _current ?? new CrashReporter(log);
            _current = reporter;
            reporter.InstallProcessHandlers();
            return reporter;
        }
    }

    public CrashLog Log { get; } = log;

    /// <summary>Describes the app's state for a report; it may throw (the report is written regardless).</summary>
    public Func<string>? Context { get; set; }

    /// <summary>
    /// The current players' names, which reports replace with "Player 1", "Player 2", …; it may throw (the report is
    /// written regardless, with the names it has seen before).
    /// </summary>
    public Func<IReadOnlyList<string>>? PlayerNames { get; set; }

    /// <summary>The app's running log: its newest lines go into every report, and every report written gets a line in it.</summary>
    public AppLog AppLog { get; set; } = new(log.Folder);

    /// <summary>How many of the app log's newest lines a report carries.</summary>
    public const int RecentLogLines = 50;

    // Every name seen during this run, in the order first seen: a player removed from the game is still redacted in
    // the messages that mention them, and "Player 2" stays the same person from one report to the next.
    private readonly List<string> _playerNames = [];

    private readonly object _gate = new();
    private Exception? _lastFatal;
    private MainWindowViewModel? _main;
    private Action? _quit;
    private int _repeats;
    private ErrorNoticeViewModel? _shown;

    /// <summary>
    /// Writes a report; null when it couldn't be written. A fatal exception already reported is not written again.
    /// <paramref name="card"/> is the error card this error stands under, when it has one (shown over the window, or
    /// only named in a toast).
    /// </summary>
    public string? Report(Exception exception, bool fatal, ErrorCard? card = null)
    {
        if (fatal)
        {
            lock (_gate)
            {
                if (ReferenceEquals(_lastFatal, exception)) return null;
                _lastFatal = exception;
            }
        }
        string context;
        try { context = Context?.Invoke() ?? ""; }
        catch (Exception ex) { context = $"(state unavailable: {ex.GetType().Name}: {ex.Message})"; }
        IReadOnlyList<string> recent;
        try { recent = AppLog.Tail(RecentLogLines); }
        catch (Exception) { recent = []; }
        var path = Log.Write(exception, fatal, context, card is null ? null : Describe(card), recent, KnownPlayerNames());
        // After the report, so the line is in the next report's "Recent log" and never in its own.
        try
        {
            AppLog.Write($"Crash report: {(fatal ? "fatal" : "not fatal")}; card {card?.Id ?? "(none)"}; "
                + $"fingerprint {ErrorFingerprint.Of(exception)}; {(path is null ? "could not be written" : Path.GetFileName(path))}");
        }
        catch (Exception) { }
        return path;
    }

    /// <summary>
    /// <paramref name="text"/> with the home folder, user name and players' names taken out, as in a report; when that
    /// can't be done in full, a plain sentence instead of the text. Never throws.
    /// </summary>
    public string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return text;
        try
        {
            var cleaned = Log.Redactor.Redact(text, KnownPlayerNames());
            return Redactor.IsIncomplete(cleaned) ? "The details are in the crash report." : cleaned;
        }
        catch (Exception)
        {
            return "The details are in the crash report.";
        }
    }

    /// <summary>The names from <see cref="PlayerNames"/> added to those seen before. Never throws.</summary>
    private IReadOnlyList<string> KnownPlayerNames()
    {
        try
        {
            IReadOnlyList<string>? current = null;
            try { current = PlayerNames?.Invoke(); }
            catch (Exception) { }
            lock (_gate)
            {
                foreach (var name in current ?? [])
                {
                    if (!string.IsNullOrWhiteSpace(name) && !_playerNames.Contains(name, StringComparer.OrdinalIgnoreCase))
                        _playerNames.Add(name);
                }
                return _playerNames.ToList();
            }
        }
        catch (Exception)
        {
            return [];
        }
    }

    /// <summary>"major-logic — Multiverse Degradation Detected (degraded)": how a report names the card that was shown.</summary>
    internal static string Describe(ErrorCard card) => $"{card.Id} — {card.Name} ({card.Severity.ToString().ToLowerInvariant()})";

    /// <summary>Exceptions no thread caught (the process ends) and task exceptions nobody observed (logged only).</summary>
    public void InstallProcessHandlers()
    {
        if (Interlocked.Exchange(ref _handlersInstalled, 1) != 0) return;
        if (ProcessHandlerInstallHook is { } hook)
        {
            hook(this);
            return;
        }
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            OnProcessCrash(e.ExceptionObject as Exception ?? new InvalidOperationException(e.ExceptionObject?.ToString()));
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Report(e.Exception, fatal: false);
            e.SetObserved();
        };
    }

    internal void OnProcessCrash(Exception exception) => Report(exception, fatal: true);

    /// <summary>
    /// UI-thread exceptions: logged and shown as an error card — "Something Has Gone Wrong" unless <see cref="Raise"/>
    /// is told otherwise (keep going or <paramref name="quit"/>).
    /// Dispose to stop watching.
    /// </summary>
    public IDisposable WatchUiThread(MainWindowViewModel main, Action quit)
    {
        _main = main;
        _quit = quit;
        _repeats = 0;
        _shown = null;
        Dispatcher.UIThread.UnhandledException += OnUiException;
        return new Unsubscribe(() => Dispatcher.UIThread.UnhandledException -= OnUiException);
    }

    private void OnUiException(object? sender, DispatcherUnhandledExceptionEventArgs e) => e.Handled = HandleUiException(e.Exception);

    /// <summary>An exception nobody expected on the UI thread: "Something Has Gone Wrong". See <see cref="Raise"/>.</summary>
    internal bool HandleUiException(Exception exception) => Raise(ErrorCards.Unhandled, exception, exception.Message);

    /// <summary>
    /// The one way an exception becomes an error card: writes the report, then shows the card
    /// <paramref name="cardId"/> with <paramref name="details"/>, the report and what to do next (Quit is offered
    /// from <see cref="ErrorSeverity.Degraded"/> up). True when the exception is dealt with. Never throws.
    /// False (leave it unhandled: the process ends, reported as fatal) when no window is being watched, or when
    /// errors keep coming while a card raised here is already up — e.g. one thrown while drawing it — so the app
    /// can't loop.
    /// </summary>
    public bool Raise(string cardId, Exception exception, string? details)
    {
        var card = ErrorCards.Get(cardId);
        if (_main is not { } main)
        {
            Report(exception, fatal: false, card);
            return false;
        }
        _repeats = _shown is not null && ReferenceEquals(main.Notice, _shown) ? _repeats + 1 : 0;
        if (_repeats >= 2)
        {
            // Leave it unhandled (the process ends): record it as fatal now so the process handler's
            // duplicate for the same exception is suppressed.
            Report(exception, fatal: true, card);
            return false;
        }
        var path = Report(exception, fatal: false, card);
        // Raise is called from exception filters, where anything thrown is swallowed and read as "not handled": the
        // original exception would then travel on and be raised a second time, under the wrong card. So a failure
        // while showing the card (a subscriber, the view) is reported here and never leaves. The card is up as far
        // as the window's state goes, and it counts towards the loop guard: an error while showing the card is the
        // loop the guard exists for.
        // What is shown is cleaned like the report: the details are an exception message (paths, names), they are
        // screenshotted, and they become the title of a public GitHub issue.
        try { main.ShowNotice(card, Clean(details), path, card.Severity >= ErrorSeverity.Degraded ? _quit : null, ErrorFingerprint.Of(exception)); }
        catch (Exception showing) { Report(showing, fatal: false, card); }
        _shown = main.Notice;
        return _shown is not null;
    }

    private sealed class Unsubscribe(Action action) : IDisposable
    {
        public void Dispose() => action();
    }
}
