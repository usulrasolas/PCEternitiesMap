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
    private ErrorNoticeViewModel? _shown;
    private readonly List<long> _burst = [];
    private int _followUpReports;

    /// <summary>This many errors within <see cref="LoopWindow"/>, with a card up, is a loop and not a run of bad luck.</summary>
    internal const int LoopCount = 3;
    internal static readonly TimeSpan LoopWindow = TimeSpan.FromSeconds(2);

    /// <summary>Errors that arrive while a card is up and still get a report of their own.</summary>
    internal const int MaxFollowUpReports = 5;

    /// <summary>
    /// More errors than this on one card, however slowly they come, and the app gives up: nobody has dismissed the
    /// card through all of them, so either nobody can (the window is stuck) or something is failing over and over.
    /// </summary>
    internal const int MaxErrorsOnOneCard = 10;

    private int _onThisCard;

    /// <summary>The clock the loop guard measures with (monotonic); tests replace it.</summary>
    internal TimeProvider Time { get; set; } = TimeProvider.System;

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
        // Remembered, so the same exception coming round again as an unobserved task is not written a second time.
        try { _reported.AddOrUpdate(exception, Marker); }
        catch (Exception) { /* remembering is a nicety */ }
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
            OnUnobservedTask(e.Exception);
            e.SetObserved();
        };
    }

    internal void OnProcessCrash(Exception exception) => Report(exception, fatal: true);

    /// <summary>
    /// A task's exception nobody looked at. An error thrown from a dispatcher job is raised as a card and then, once
    /// the job's task is collected, turns up here as well: that second coming is not reported again, or a run of
    /// errors would fill the folder with copies and push the first report out.
    /// </summary>
    internal void OnUnobservedTask(AggregateException exception)
    {
        try
        {
            var inner = exception.Flatten().InnerExceptions;
            if (inner.Count > 0 && inner.All(AlreadyReported)) return;
        }
        catch (Exception) { /* can't tell: report it */ }
        Report(exception, fatal: false);
    }

    private bool AlreadyReported(Exception exception) => _reported.TryGetValue(exception, out _);

    private static readonly object Marker = new();
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Exception, object> _reported = [];

    /// <summary>
    /// UI-thread exceptions: logged and shown as an error card — "Something Has Gone Wrong" unless <see cref="Raise"/>
    /// is told otherwise (keep going or <paramref name="quit"/>).
    /// Dispose to stop watching.
    /// </summary>
    public IDisposable WatchUiThread(MainWindowViewModel main, Action quit)
    {
        _main = main;
        _quit = quit;
        _burst.Clear();
        _followUpReports = 0;
        _onThisCard = 0;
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
    /// While a card raised here is still up, a further error does not replace it: it is counted on that card
    /// ("+1 more"), unless it is more severe, in which case it takes the card's place.
    /// False (leave it unhandled: the process ends, reported as fatal) when no window is being watched, or when
    /// the exception came from laying out or drawing the window (which stops painting after it), or when
    /// <see cref="LoopCount"/> errors arrive within <see cref="LoopWindow"/> while a card raised here is up, or more
    /// than <see cref="MaxErrorsOnOneCard"/> in all on one card — so the app can't loop or sit frozen.
    /// </summary>
    public bool Raise(string cardId, Exception exception, string? details)
    {
        var card = ErrorCards.Get(cardId);
        if (_main is not { } main)
        {
            Report(exception, fatal: false, card);
            return false;
        }
        // A failure while the window was being laid out or drawn: it stops painting after that, so a card would be
        // set but never seen and the app would sit there frozen. Not handled: the process ends, and the desktop
        // host's own message box says so, with the report.
        if (ErrorFingerprint.IsLayoutOrRenderFailure(exception))
        {
            Report(exception, fatal: true, card);
            return false;
        }
        // A card raised here that is still up: this error comes on top of it.
        var shown = _shown is not null && ReferenceEquals(main.Notice, _shown) ? _shown : null;
        if (shown is null)
        {
            _burst.Clear();
            _followUpReports = 0;
            _onThisCard = 0;
        }
        _onThisCard++;
        _burst.Add(Time.GetTimestamp());
        if (_burst.Count > LoopCount) _burst.RemoveAt(0);
        // Two ways to call it a loop: errors coming fast, or simply too many on one card however slowly (a loop
        // whose every round takes seconds, or a window that no longer shows the card to be dismissed).
        var fast = _burst.Count == LoopCount && Time.GetElapsedTime(_burst[0], _burst[^1]) <= LoopWindow;
        if (shown is not null && (fast || _onThisCard > MaxErrorsOnOneCard))
        {
            // Leave it unhandled (the process ends): record it as fatal now so the process handler's
            // duplicate for the same exception is suppressed.
            Report(exception, fatal: true, card);
            return false;
        }
        if (shown is not null && card.Severity <= shown.Card.Severity)
        {
            // The first error stays on screen: it is the one closest to the cause, and its report is the one the
            // buttons copy. Later ones are counted beside it. Only so many get a report of their own, so a slow
            // stream of them cannot push the first report out of the folder (only the newest reports are kept).
            var code = ErrorFingerprint.Of(exception);
            var reported = false;
            if (_followUpReports < MaxFollowUpReports)
            {
                _followUpReports++;
                reported = Report(exception, fatal: false, card) is not null;
            }
            else
            {
                // No report of its own, but not without trace.
                try { AppLog.Write($"Error with no report of its own (too many on one card): card {card.Id}; fingerprint {code}"); }
                catch (Exception) { }
            }
            try { shown.AddFollowUp(card, code, reported); }
            catch (Exception counting)
            {
                // A subscriber to the count threw. Logged, not reported: a report per error here would have no cap.
                try { AppLog.Write($"Counting an error on the card failed: {counting.GetType().Name}"); }
                catch (Exception) { }
            }
            return true;
        }
        var earlier = shown is null ? 0 : shown.EarlierErrors + shown.MoreErrors + 1;
        var path = Report(exception, fatal: false, card);
        // Raise is called from exception filters, where anything thrown is swallowed and read as "not handled": the
        // original exception would then travel on and be raised a second time, under the wrong card. So a failure
        // while showing the card (a subscriber, the view) is reported here and never leaves. The card is up as far
        // as the window's state goes, and it counts towards the loop guard: an error while showing the card is the
        // loop the guard exists for.
        // What is shown is cleaned like the report: the details are an exception message (paths, names), they are
        // screenshotted, and they become the title of a public GitHub issue.
        try
        {
            // A worse error than the one on screen takes its place (it may need Quit), and says what came before it.
            main.ShowNotice(card, Clean(details), path, card.Severity >= ErrorSeverity.Degraded ? _quit : null,
                ErrorFingerprint.Of(exception), earlier);
        }
        catch (Exception showing) { Report(showing, fatal: false, card); }
        _shown = main.Notice;
        // The card's Copy button reads this file: later reports must not tidy it away.
        Log.Pin(_shown?.LogPath);
        return _shown is not null;
    }

    private sealed class Unsubscribe(Action action) : IDisposable
    {
        public void Dispose() => action();
    }
}
