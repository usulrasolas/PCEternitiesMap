using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using EternitiesMap.App.Presentation;
using EternitiesMap.App.Services;
using EternitiesMap.App.Tests.TestSupport;
using EternitiesMap.App.Tests.ViewModels;
using EternitiesMap.App.ViewModels;

namespace EternitiesMap.App.Tests.Services;

[Collection(CrashReporterCollection.Name)]
public sealed class CrashReporterTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "emap-reporter-" + Guid.NewGuid().ToString("N"));
    private readonly StartMenuFixture _f = new();

    public void Dispose()
    {
        _f.Dispose();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private static Exception Thrown(string message = "boom")
    {
        try { throw new InvalidOperationException(message, new FormatException("inner cause")); }
        catch (Exception ex) { return ex; }
    }

    [Fact]
    public void Report_IncludesVersionContextAndInnerException()
    {
        var reporter = new CrashReporter(new CrashLog(_dir)) { Context = () => "Screen: board\nDeck: 12 cards" };
        var text = File.ReadAllText(reporter.Report(Thrown(), fatal: false)!);
        Assert.Contains($"Version: {CrashLog.AppVersion}", text, StringComparison.Ordinal);
        Assert.Contains("Deck: 12 cards", text);
        Assert.Contains("inner cause", text);
        Assert.Contains("FormatException", text);
        Assert.Contains("review", text, StringComparison.OrdinalIgnoreCase); // privacy note before sending
    }

    [Fact]
    public void Report_ContextThatThrows_StillWritesTheCrash()
    {
        var reporter = new CrashReporter(new CrashLog(_dir)) { Context = () => throw new NullReferenceException("ctx") };
        var text = File.ReadAllText(reporter.Report(Thrown(), fatal: false)!);
        Assert.Contains("boom", text);
        Assert.Contains("state unavailable", text);
    }

    [Fact]
    public void Fatal_SameExceptionTwice_WritesOneReport()
    {
        var reporter = new CrashReporter(new CrashLog(_dir));
        var ex = Thrown();
        reporter.Report(ex, fatal: true);   // Program.Main's catch
        reporter.OnProcessCrash(ex);        // then the runtime's unhandled-exception event for the rethrow
        Assert.Single(Directory.GetFiles(_dir, "crash-*-fatal.txt"));
    }

    [Fact]
    public void Log_KeepsOnlyTheNewestReports()
    {
        var now = new DateTime(2026, 1, 2, 3, 4, 5, 678);
        var log = new CrashLog(_dir, () => now);
        for (var i = 0; i < CrashLog.KeepReports + 5; i++)
        {
            log.Write(Thrown("n" + i), fatal: false);
            now = now.AddMilliseconds(2); // distinct timestamps, no wall-clock sleep
        }
        var files = Directory.GetFiles(_dir, "crash-*.txt");
        Assert.Equal(CrashLog.KeepReports, files.Length);
        Assert.Contains(files, f => File.ReadAllText(f).Contains("n" + (CrashLog.KeepReports + 4)));
    }

    [AvaloniaFact]
    public void UiThreadException_IsLogged_AndShownAsSomethingHasGoneWrong()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        main.ShowMenu(_f.Menu());
        var reporter = new CrashReporter(new CrashLog(_dir)) { Context = main.DescribeState };
        var quits = 0;
        using (reporter.WatchUiThread(main, () => quits++))
        {
            Dispatcher.UIThread.Post(() => throw new InvalidOperationException("ui boom"));
            Dispatcher.UIThread.RunJobs();
        }

        Assert.Equal(ErrorCards.Unhandled, main.Notice?.Card.Id);
        Assert.Equal("ui boom", main.Notice!.Details);
        var text = File.ReadAllText(main.Notice.LogPath!);
        Assert.Contains("ui boom", text);
        Assert.Contains("Screen: start menu", text);
        main.Notice.QuitCommand.Execute(null);
        Assert.Equal(1, quits);
    }

    [AvaloniaFact]
    public void UiThreadException_ThirdInARowWhileShown_IsLeftUnhandled()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var reporter = new CrashReporter(new CrashLog(_dir));
        var handled = new List<bool>();
        using (reporter.WatchUiThread(main, () => { }))
        {
            for (var i = 0; i < 3; i++) handled.Add(reporter.HandleUiException(new InvalidOperationException("again " + i)));
        }
        Assert.Equal([true, true, false], handled);
        Assert.Equal(3, Directory.GetFiles(_dir, "crash-*.txt").Length); // every one is still logged
        Assert.Single(Directory.GetFiles(_dir, "crash-*-fatal.txt")); // the last one is recorded as fatal once
    }

    [AvaloniaFact]
    public void Raise_ShowsTheNamedCard_ItsDetailsAndReport_AndTheReportNamesTheCard()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var reporter = new CrashReporter(new CrashLog(_dir));
        using var watch = reporter.WatchUiThread(main, () => { });

        Assert.True(reporter.Raise(ErrorCards.MajorLogic, Thrown("engine boom"), "what happened"));

        Assert.Equal(ErrorCards.MajorLogic, main.Notice?.Card.Id);
        Assert.Equal("what happened", main.Notice!.Details);
        Assert.True(main.Notice.CanQuit); // degraded: the players may want out
        var text = File.ReadAllText(main.Notice.LogPath!);
        Assert.Contains("Error card (shown, or only named): major-logic — Multiverse Degradation Detected (degraded)", text);
        Assert.Contains("engine boom", text);
    }

    [AvaloniaFact]
    public void Raise_BelowDegraded_OffersNoQuit()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var reporter = new CrashReporter(new CrashLog(_dir));
        using var watch = reporter.WatchUiThread(main, () => { });

        Assert.True(reporter.Raise(ErrorCards.MinorLogic, Thrown(), null));

        Assert.Equal(ErrorCards.MinorLogic, main.Notice?.Card.Id);
        Assert.False(main.Notice!.CanQuit);
        Assert.NotNull(main.Notice.LogPath);
    }

    [AvaloniaFact]
    public void Raise_NoWindowWatched_StillWritesTheReport_AndIsNotHandled()
    {
        var reporter = new CrashReporter(new CrashLog(_dir));
        Assert.False(reporter.Raise(ErrorCards.MajorLogic, Thrown(), "x"));
        Assert.Contains("Error card (shown, or only named): major-logic", File.ReadAllText(Assert.Single(Directory.GetFiles(_dir, "crash-*.txt"))));
    }

    [AvaloniaFact]
    public void Raise_LoopGuard_CountsAnyCardRaisedHere_AndStartsAgainOnceTheCardIsDismissedOrReplaced()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var reporter = new CrashReporter(new CrashLog(_dir));
        using var watch = reporter.WatchUiThread(main, () => { });

        // Different cards in a row while one is up still count as a loop.
        Assert.True(reporter.Raise(ErrorCards.MajorLogic, Thrown("1"), null));
        Assert.True(reporter.Raise(ErrorCards.Unhandled, Thrown("2"), null));
        main.Notice!.DismissCommand.Execute(null);
        // Dismissed: the count starts again.
        Assert.True(reporter.Raise(ErrorCards.MajorLogic, Thrown("3"), null));
        Assert.True(reporter.Raise(ErrorCards.MajorLogic, Thrown("4"), null));
        // A card someone else put up in between is not ours: the count starts again.
        main.ShowNotice(ErrorCards.Get(ErrorCards.NoPlanes), "not from the reporter");
        Assert.True(reporter.Raise(ErrorCards.MajorLogic, Thrown("5"), null));
        Assert.True(reporter.Raise(ErrorCards.MajorLogic, Thrown("6"), null));
        Assert.False(reporter.Raise(ErrorCards.MajorLogic, Thrown("7"), null));

        Assert.Single(Directory.GetFiles(_dir, "crash-*-fatal.txt"));
        Assert.Contains("Error card (shown, or only named): major-logic", File.ReadAllText(Directory.GetFiles(_dir, "crash-*-fatal.txt")[0]));
    }

    [AvaloniaFact]
    public void Raise_ShowingTheCardThrows_NeverThrows_ReportsThatToo_AndStillCountsTowardsTheLoopGuard()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var reporter = new CrashReporter(new CrashLog(_dir));
        using var watch = reporter.WatchUiThread(main, () => { });
        main.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.Notice) && main.Notice is not null)
                throw new InvalidOperationException("the view threw while showing the card");
        };

        // Handled: the card is up as far as the window's state goes. Throwing here would be swallowed by the
        // exception filter Raise is called from, and the original exception raised again under another card.
        Assert.True(reporter.Raise(ErrorCards.MajorLogic, Thrown("1"), null));
        Assert.Equal(ErrorCards.MajorLogic, main.Notice?.Card.Id);
        var reports = Directory.GetFiles(_dir, "crash-*.txt").Select(File.ReadAllText).ToList();
        Assert.Equal(2, reports.Count); // the error, and the failure to show it
        Assert.Single(reports, r => r.Contains("the view threw while showing the card"));

        Assert.True(reporter.Raise(ErrorCards.MajorLogic, Thrown("2"), null));
        // Third while the card is up: given up on, not shown again.
        Assert.False(reporter.Raise(ErrorCards.MajorLogic, Thrown("3"), null));
        Assert.Single(Directory.GetFiles(_dir, "crash-*-fatal.txt"));
    }

    [Fact]
    public void Report_WithoutACard_SaysNoneWasShown()
    {
        var path = new CrashReporter(new CrashLog(_dir)).Report(Thrown(), fatal: false)!;
        Assert.Contains("Error card (shown, or only named): (none)", File.ReadAllText(path));
    }

    [Fact]
    public void EnsureInstalled_SetsCurrentAndInstallsProcessHandlersExactlyOnce()
    {
        var previousCurrent = CrashReporter.Current;
        var previousHook = CrashReporter.ProcessHandlerInstallHook;
        var installs = 0;
        try
        {
            CrashReporter.Current = null;
            CrashReporter.ProcessHandlerInstallHook = _ => installs++;
            var log = new CrashLog(_dir);

            var first = CrashReporter.EnsureInstalled(log);
            Assert.Same(first, CrashReporter.Current);
            Assert.Same(log, first.Log);
            Assert.True(first.ProcessHandlersInstalled);
            Assert.Equal(1, installs);

            var second = CrashReporter.EnsureInstalled(new CrashLog(_dir));
            Assert.Same(first, second);
            Assert.Same(first, CrashReporter.Current);
            Assert.Equal(1, installs); // installing again is a no-op

            first.InstallProcessHandlers();
            Assert.Equal(1, installs);
        }
        finally
        {
            CrashReporter.Current = previousCurrent;
            CrashReporter.ProcessHandlerInstallHook = previousHook;
        }
    }
}
