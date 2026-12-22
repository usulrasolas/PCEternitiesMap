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

    private readonly object _gate = new();
    private Exception? _lastFatal;
    private MainWindowViewModel? _main;
    private Action? _quit;
    private int _repeats;

    /// <summary>Writes a report; null when it couldn't be written. A fatal exception already reported is not written again.</summary>
    public string? Report(Exception exception, bool fatal)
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
        return Log.Write(exception, fatal, context);
    }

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
    /// UI-thread exceptions: logged and shown as "Something Has Gone Wrong" (keep going or <paramref name="quit"/>).
    /// Dispose to stop watching.
    /// </summary>
    public IDisposable WatchUiThread(MainWindowViewModel main, Action quit)
    {
        _main = main;
        _quit = quit;
        _repeats = 0;
        Dispatcher.UIThread.UnhandledException += OnUiException;
        return new Unsubscribe(() => Dispatcher.UIThread.UnhandledException -= OnUiException);
    }

    private void OnUiException(object? sender, DispatcherUnhandledExceptionEventArgs e) => e.Handled = HandleUiException(e.Exception);

    /// <summary>
    /// Logs the exception and shows the error card; false (leave it unhandled: the process ends, reported as fatal) when
    /// errors keep coming while the card is already up — e.g. one thrown while drawing it — so the app can't loop.
    /// </summary>
    internal bool HandleUiException(Exception exception)
    {
        if (_main is not { } main)
        {
            Report(exception, fatal: false);
            return false;
        }
        _repeats = main.Notice?.Card.Id == ErrorCards.Unhandled ? _repeats + 1 : 0;
        if (_repeats >= 2)
        {
            // Leave it unhandled (the process ends): record it as fatal now so the process handler's
            // duplicate for the same exception is suppressed.
            Report(exception, fatal: true);
            return false;
        }
        var path = Report(exception, fatal: false);
        main.ShowNotice(ErrorCards.Get(ErrorCards.Unhandled), exception.Message, path, _quit);
        return true;
    }

    private sealed class Unsubscribe(Action action) : IDisposable
    {
        public void Dispose() => action();
    }
}
