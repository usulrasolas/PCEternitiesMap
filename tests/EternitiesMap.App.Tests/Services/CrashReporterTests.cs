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
    public void Report_CarriesTheNewestFiftyLinesOfTheAppLog_OldestFirst()
    {
        var reporter = new CrashReporter(new CrashLog(_dir));
        for (var i = 1; i <= 60; i++) reporter.AppLog.Write($"note {i:00}");

        var text = File.ReadAllText(reporter.Report(Thrown(), fatal: false)!);

        var section = text[text.IndexOf("===== Recent log =====", StringComparison.Ordinal)..text.IndexOf("===== Exception =====", StringComparison.Ordinal)];
        var notes = section.Split(Environment.NewLine).Where(l => l.Contains(" note ")).Select(l => l[^7..]).ToList();
        Assert.Equal(CrashReporter.RecentLogLines, notes.Count);
        Assert.Equal(Enumerable.Range(11, 50).Select(i => $"note {i:00}"), notes);
    }

    [Fact]
    public void Report_ByDefault_LogsToTheFolderOfTheReports()
    {
        var reporter = new CrashReporter(new CrashLog(_dir));
        Assert.Equal(_dir, reporter.AppLog.Folder);
    }

    [Fact]
    public void Report_LeavesOneLineInTheAppLog_ForTheNextReportToCarry()
    {
        var reporter = new CrashReporter(new CrashLog(_dir));
        var ex = Thrown();

        var first = reporter.Report(ex, fatal: false, ErrorCards.Get(ErrorCards.MajorLogic))!;
        var line = Assert.Single(reporter.AppLog.Tail(10));
        Assert.EndsWith($"Crash report: not fatal; card major-logic; fingerprint {ErrorFingerprint.Of(ex)}; {Path.GetFileName(first)}", line);
        Assert.DoesNotContain("Crash report:", File.ReadAllText(first)); // a report does not list itself
        Assert.Contains(line, File.ReadAllLines(Path.Combine(_dir, "app.log")));

        var second = reporter.Report(Thrown(), fatal: true)!;
        Assert.Contains(line, File.ReadAllText(second));
        Assert.EndsWith($"Crash report: fatal; card (none); fingerprint {ErrorFingerprint.Of(ex)}; {Path.GetFileName(second)}", reporter.AppLog.Tail(1)[0]);
    }

    [Fact]
    public void Report_ReplacesThePlayersNames_FromTheProvider()
    {
        var reporter = new CrashReporter(new CrashLog(_dir))
        {
            Context = () => "Players: Zoltan, Mirabel; active: Mirabel",
            PlayerNames = () => ["Zoltan", "Mirabel"],
        };
        reporter.AppLog.Write("Mirabel's image is missing");

        var text = File.ReadAllText(reporter.Report(new InvalidOperationException("Zoltan broke it"), fatal: false)!);

        Assert.DoesNotContain("Zoltan", text);
        Assert.DoesNotContain("Mirabel", text);
        Assert.Contains("Players: Player 1, Player 2; active: Player 2", text);
        Assert.Contains("Player 2's image is missing", text);
        Assert.Contains("Player 1 broke it", text);
    }

    [Fact]
    public void Report_PlayerNamesThatThrow_StillWritesTheCrash_WithTheNamesSeenBefore()
    {
        var names = new Func<IReadOnlyList<string>>(() => ["Zoltan", "Mirabel"]);
        var reporter = new CrashReporter(new CrashLog(_dir)) { Context = () => "active: Mirabel", PlayerNames = () => names() };
        Assert.Contains("active: Player 2", File.ReadAllText(reporter.Report(Thrown(), fatal: false)!));

        // Back on the start menu the provider has no names (or fails), but a message can still carry one.
        names = () => throw new InvalidOperationException("no names");
        var text = File.ReadAllText(reporter.Report(Thrown(), fatal: false)!);
        Assert.Contains("boom", text);
        Assert.Contains("active: Player 2", text);

        // A later game with another table: the numbers already given stay with their players.
        names = () => ["Quentin", "zoltan"];
        reporter.Context = () => "active: Quentin, Zoltan, Mirabel";
        Assert.Contains("active: Player 3, Player 1, Player 2", File.ReadAllText(reporter.Report(Thrown(), fatal: false)!));
    }

    [Fact]
    public void Report_NeverThrows_WhenTheAppLogCantBeWritten()
    {
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, "not-a-folder");
        File.WriteAllText(file, "x");
        var reporter = new CrashReporter(new CrashLog(_dir)) { AppLog = new AppLog(Path.Combine(file, "logs")) };
        Assert.NotNull(reporter.Report(Thrown(), fatal: false));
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
        var reporter = new CrashReporter(new CrashLog(_dir)) { Time = new ManualTime() }; // three at once, whatever the machine's speed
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
    public void Raise_GivesTheNoticeTheFingerprint_TheReportCarries()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var reporter = new CrashReporter(new CrashLog(_dir));
        using var watch = reporter.WatchUiThread(main, () => { });
        var ex = Thrown("engine boom");

        Assert.True(reporter.Raise(ErrorCards.MajorLogic, ex, "what happened"));

        Assert.Equal(ErrorFingerprint.Of(ex), main.Notice!.Fingerprint);
        Assert.Equal($"Error code {ErrorFingerprint.Of(ex)}", main.Notice.FingerprintText);
        Assert.Equal(main.Notice.Fingerprint, CrashLog.ReadFingerprint(main.Notice.LogPath));
    }

    [AvaloniaFact]
    public void Raise_TheReportCantBeWritten_StillShowsTheCardWithItsCode()
    {
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, "not-a-folder");
        File.WriteAllText(file, "x");
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var reporter = new CrashReporter(new CrashLog(Path.Combine(file, "logs")));
        using var watch = reporter.WatchUiThread(main, () => { });

        Assert.True(reporter.Raise(ErrorCards.MajorLogic, Thrown(), "what happened"));

        Assert.Null(main.Notice!.LogPath);
        Assert.NotNull(main.Notice.Fingerprint);
        Assert.True(main.Notice.HasReportInfo);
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
        var reporter = new CrashReporter(new CrashLog(_dir)) { Time = new ManualTime() }; // three at once, whatever the machine's speed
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
        var reporter = new CrashReporter(new CrashLog(_dir)) { Time = new ManualTime() }; // three at once, whatever the machine's speed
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

    /// <summary>A monotonic clock the test moves by hand.</summary>
    private sealed class ManualTime : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _ticks;
        public void Advance(TimeSpan by) => _ticks += by.Ticks;
    }

    [AvaloniaFact]
    public void Raise_WhileACardIsUp_LaterErrorsAreCountedOnIt_AndTheFirstStaysOnScreen()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var time = new ManualTime();
        var reporter = new CrashReporter(new CrashLog(_dir)) { Time = time };
        using var watch = reporter.WatchUiThread(main, () => { });

        Assert.True(reporter.Raise(ErrorCards.MajorLogic, Thrown("first"), "first"));
        var first = main.Notice!;
        Assert.False(first.HasMore);
        Assert.Equal("", first.MoreText);
        var changed = new List<string?>();
        first.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        // Slowly: bad luck, not a loop.
        time.Advance(TimeSpan.FromSeconds(10));
        Assert.True(reporter.Raise(ErrorCards.Unhandled, Thrown("second"), "second"));
        time.Advance(TimeSpan.FromSeconds(10));
        Assert.True(reporter.Raise(ErrorCards.MinorLogic, Thrown("third"), "third"));

        Assert.Same(first, main.Notice);
        Assert.Equal("first", first.Details);
        Assert.Equal(2, first.MoreErrors);
        Assert.True(first.HasMore);
        Assert.StartsWith("+2 more errors since this one (latest: Minor Universal Correction, error code ", first.MoreText);
        Assert.EndsWith("Their reports are in the log folder.", first.MoreText);
        Assert.Contains(nameof(ErrorNoticeViewModel.MoreText), changed);
        Assert.Contains(nameof(ErrorNoticeViewModel.HasMore), changed);
        Assert.Equal(3, Directory.GetFiles(_dir, "crash-*.txt").Length);
        Assert.Empty(Directory.GetFiles(_dir, "crash-*-fatal.txt"));
    }

    [AvaloniaFact]
    public void Raise_WhileACardIsUp_OnlySoManyLaterErrorsGetAReport_SoTheFirstReportIsNotPushedOut()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var time = new ManualTime();
        var reporter = new CrashReporter(new CrashLog(_dir)) { Time = time };
        using var watch = reporter.WatchUiThread(main, () => { });
        Assert.True(reporter.Raise(ErrorCards.MajorLogic, Thrown("first"), null));
        var firstReport = main.Notice!.LogPath!;

        var later = CrashReporter.MaxErrorsOnOneCard - 1; // as many as one card takes
        for (var i = 0; i < later; i++)
        {
            time.Advance(TimeSpan.FromSeconds(10));
            Assert.True(reporter.Raise(ErrorCards.MajorLogic, Thrown("later " + i), null));
        }

        Assert.True(later > CrashReporter.MaxFollowUpReports);
        Assert.Equal(later, main.Notice!.MoreErrors);
        Assert.Equal(1 + CrashReporter.MaxFollowUpReports, Directory.GetFiles(_dir, "crash-*.txt").Length);
        Assert.True(File.Exists(firstReport));
    }

    [AvaloniaFact]
    public void Raise_WhileACardIsUp_AWorseErrorTakesItsPlace_WithQuit_AndSaysWhatCameBefore()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var time = new ManualTime();
        var reporter = new CrashReporter(new CrashLog(_dir)) { Time = time };
        using var watch = reporter.WatchUiThread(main, () => { });
        Assert.True(reporter.Raise(ErrorCards.MinorLogic, Thrown("small"), "small"));
        Assert.False(main.Notice!.CanQuit);
        time.Advance(TimeSpan.FromSeconds(10));
        Assert.True(reporter.Raise(ErrorCards.MinorLogic, Thrown("small again"), "small again"));
        Assert.Equal(1, main.Notice.MoreErrors);

        time.Advance(TimeSpan.FromSeconds(10));
        Assert.True(reporter.Raise(ErrorCards.MajorLogic, Thrown("big"), "big"));

        Assert.Equal(ErrorCards.MajorLogic, main.Notice!.Card.Id);
        Assert.Equal("big", main.Notice.Details);
        Assert.True(main.Notice.CanQuit);
        Assert.Equal(2, main.Notice.EarlierErrors);
        Assert.Equal(0, main.Notice.MoreErrors);
        Assert.Equal("2 less serious errors came before this one. Their reports are in the log folder.", main.Notice.MoreText);

        // An equally severe one after that is counted on the worse card.
        time.Advance(TimeSpan.FromSeconds(10));
        Assert.True(reporter.Raise(ErrorCards.Unhandled, Thrown("same"), "same"));
        Assert.Equal(ErrorCards.MajorLogic, main.Notice.Card.Id);
        Assert.StartsWith("2 less serious errors came before this one; +1 more error since this one (latest: Something Has Gone Wrong", main.Notice.MoreText);
    }

    [AvaloniaTheory]
    [InlineData(0.0, false)]  // three at once: a loop
    [InlineData(0.9, false)]  // three inside the window
    [InlineData(1.0, false)]  // exactly the window
    [InlineData(1.1, true)]   // just outside it: counted, not fatal
    [InlineData(1.5, true)]
    public void Raise_LoopGuard_IsAboutHowFastErrorsCome_NotHowMany(double secondsBetween, bool thirdIsHandled)
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var time = new ManualTime();
        var reporter = new CrashReporter(new CrashLog(_dir)) { Time = time };
        using var watch = reporter.WatchUiThread(main, () => { });

        Assert.True(reporter.Raise(ErrorCards.Unhandled, Thrown("1"), null));
        time.Advance(TimeSpan.FromSeconds(secondsBetween));
        Assert.True(reporter.Raise(ErrorCards.Unhandled, Thrown("2"), null));
        time.Advance(TimeSpan.FromSeconds(secondsBetween));
        Assert.Equal(thirdIsHandled, reporter.Raise(ErrorCards.Unhandled, Thrown("3"), null));

        Assert.Equal(thirdIsHandled ? 0 : 1, Directory.GetFiles(_dir, "crash-*-fatal.txt").Length);
    }

    [AvaloniaFact]
    public void Raise_AfterTheCardIsDismissed_TheNextErrorGetsItsOwnCard_AndTheCountsStartAgain()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var time = new ManualTime();
        var reporter = new CrashReporter(new CrashLog(_dir)) { Time = time };
        using var watch = reporter.WatchUiThread(main, () => { });
        Assert.True(reporter.Raise(ErrorCards.Unhandled, Thrown("1"), "one"));
        Assert.True(reporter.Raise(ErrorCards.Unhandled, Thrown("2"), "two"));
        main.Notice!.DismissCommand.Execute(null);

        // At once, but with no card up: not a loop.
        Assert.True(reporter.Raise(ErrorCards.Unhandled, Thrown("3"), "three"));

        Assert.Equal("three", main.Notice!.Details);
        Assert.False(main.Notice.HasMore);
    }

    [Fact]
    public void PreviousSessionText_SaysItMayNotHaveClosed_WithoutClaimingAFault_OrThatNothingWasWritten()
    {
        var started = new DateTime(2026, 12, 24, 20, 0, 0, DateTimeKind.Utc);

        var text = EternitiesMap.App.App.PreviousSessionText(new PreviousSession(1, started, "v"));

        Assert.StartsWith("Eternities Map may not have closed properly last time (the session started " +
            started.ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) + ").", text);
        // Reports of errors the app survived may well be in the folder: only "no crash was recorded" is true.
        Assert.Contains("The app did not record a crash", text);
        Assert.DoesNotContain("No crash report was written", text);
        Assert.Contains("Nothing needs doing", text);
        Assert.Contains("app.log in the log folder", text);
        Assert.DoesNotContain("(the session started", EternitiesMap.App.App.PreviousSessionText(new PreviousSession(1, null, null)));
    }

    [AvaloniaFact]
    public async Task StartupNotice_OnlyAMarker_IsTheMildCard_WithAButtonForTheLogFolder_AndNothingToCopy()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var reporter = new CrashReporter(new CrashLog(_dir));

        EternitiesMap.App.App.ShowStartupNotice(main, reporter, new PreviousSession(7, null, null));

        Assert.Equal(ErrorCards.ExpectedException, main.Notice?.Card.Id);
        Assert.StartsWith("Eternities Map may not have closed properly last time.", main.Notice!.Details);
        Assert.False(main.Notice.HasLog);
        Assert.False(main.Notice.CanQuit);
        Assert.True(main.Notice.HasLogFolder);
        await main.Notice.OpenLogFolderCommand.ExecuteAsync(null);
        Assert.Equal([_dir], _f.Links.OpenedFolders);
    }

    [AvaloniaFact]
    public void StartupNotice_AFatalReport_TakesPrecedenceOverTheMarker_AndNothingMeansNoNotice()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var reporter = new CrashReporter(new CrashLog(_dir));

        EternitiesMap.App.App.ShowStartupNotice(main, reporter, null);
        Assert.Null(main.Notice);

        var fatal = reporter.Report(Thrown("it died"), fatal: true)!;
        EternitiesMap.App.App.ShowStartupNotice(main, reporter, new PreviousSession(7, null, null));

        Assert.Equal(ErrorCards.CriticalLogic, main.Notice?.Card.Id);
        Assert.Equal("Eternities Map closed unexpectedly last time.", main.Notice!.Details);
        Assert.Contains("it died", File.ReadAllText(main.Notice.LogPath!));
        Assert.NotEqual(fatal, main.Notice.LogPath); // marked as seen
        Assert.NotNull(main.Notice.Fingerprint);
    }

    /// <summary>An exception whose stack says it came out of Avalonia's layout pass.</summary>
    private sealed class FromLayout(string trace) : Exception("layout bug")
    {
        public override string? StackTrace => trace;
    }

    [Theory]
    [InlineData("   at Avalonia.Layout.LayoutManager.ExecuteLayoutPass()", true)]
    [InlineData("   at EternitiesMap.App.Controls.DiamondPanel.MeasureOverride(Size availableSize)", true)]
    [InlineData("   at EternitiesMap.App.Controls.DiamondPanel.ArrangeOverride(Size finalSize)", true)]
    [InlineData("   at Avalonia.Rendering.Composition.Compositor.Commit()", true)]
    [InlineData("   at Avalonia.Media.DrawingContext.DrawText(FormattedText text, Point origin)", true)]
    [InlineData("   at EternitiesMap.Core.Game.RollChaos()\n   at EternitiesMap.App.ViewModels.BoardViewModel.Run(Func`1 action)", false)]
    [InlineData("   at Avalonia.Threading.Dispatcher.Invoke()", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void LayoutOrRenderFailure_IsToldFromTheStack(string? trace, bool expected) =>
        Assert.Equal(expected, ErrorFingerprint.IsLayoutOrRenderTrace(trace));

    [AvaloniaFact]
    public void Raise_FailureFromLayoutOrDrawing_IsNotHandled_BecauseTheWindowWouldNeverShowTheCard()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var reporter = new CrashReporter(new CrashLog(_dir));
        using var watch = reporter.WatchUiThread(main, () => { });

        var handled = reporter.Raise(ErrorCards.Unhandled, new FromLayout("   at Avalonia.Layout.LayoutManager.ExecuteLayoutPass()"), "x");

        Assert.False(handled);
        Assert.Null(main.Notice);
        Assert.Single(Directory.GetFiles(_dir, "crash-*-fatal.txt")); // so the next start explains it
        // Wrapped, it is still told.
        Assert.True(ErrorFingerprint.IsLayoutOrRenderFailure(new InvalidOperationException("outer", new FromLayout("   at X.MeasureOverride(Size s)"))));
        Assert.False(ErrorFingerprint.IsLayoutOrRenderFailure(Thrown()));
        Assert.False(ErrorFingerprint.IsLayoutOrRenderFailure(null));
    }

    [AvaloniaFact]
    public void Raise_TooManyErrorsOnOneCard_HoweverSlowly_EndsIt()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var time = new ManualTime();
        var reporter = new CrashReporter(new CrashLog(_dir)) { Time = time };
        using var watch = reporter.WatchUiThread(main, () => { });

        // The card and then errors a minute apart: never fast, but nobody dismisses the card through all of them.
        for (var i = 1; i <= CrashReporter.MaxErrorsOnOneCard; i++)
        {
            Assert.True(reporter.Raise(ErrorCards.MajorLogic, Thrown("slow " + i), null), "error " + i);
            time.Advance(TimeSpan.FromMinutes(1));
        }
        Assert.Equal(CrashReporter.MaxErrorsOnOneCard - 1, main.Notice!.MoreErrors);

        Assert.False(reporter.Raise(ErrorCards.MajorLogic, Thrown("one too many"), null));
        Assert.Contains("one too many", File.ReadAllText(Assert.Single(Directory.GetFiles(_dir, "crash-*-fatal.txt"))));
    }

    [AvaloniaFact]
    public void Raise_CountsStartAgainForEachNewCard_ReportsAndBackstopAlike()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var time = new ManualTime();
        var reporter = new CrashReporter(new CrashLog(_dir)) { Time = time };
        using var watch = reporter.WatchUiThread(main, () => { });

        for (var round = 0; round < 3; round++)
        {
            for (var i = 0; i < CrashReporter.MaxErrorsOnOneCard; i++)
            {
                Assert.True(reporter.Raise(ErrorCards.MajorLogic, Thrown($"{round}.{i}"), null));
                time.Advance(TimeSpan.FromMinutes(1));
            }
            main.Notice!.DismissCommand.Execute(null);
        }
        // Each card: its own report and five more.
        Assert.Equal(Math.Min(CrashLog.KeepReports + 1, 3 * (1 + CrashReporter.MaxFollowUpReports)), Directory.GetFiles(_dir, "crash-*.txt").Length);
        Assert.Empty(Directory.GetFiles(_dir, "crash-*-fatal.txt"));
    }

    [AvaloniaFact]
    public void Raise_PastTheReportLimit_TheCardSaysNotAllHaveReports_AndTheAppLogStillNamesThem()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var time = new ManualTime();
        var reporter = new CrashReporter(new CrashLog(_dir)) { Time = time };
        using var watch = reporter.WatchUiThread(main, () => { });
        Assert.True(reporter.Raise(ErrorCards.MajorLogic, Thrown("first"), null));
        for (var i = 0; i < CrashReporter.MaxFollowUpReports; i++)
        {
            time.Advance(TimeSpan.FromMinutes(1));
            reporter.Raise(ErrorCards.MajorLogic, Thrown("later " + i), null);
        }
        Assert.EndsWith("Their reports are in the log folder.", main.Notice!.MoreText);

        time.Advance(TimeSpan.FromMinutes(1));
        reporter.Raise(ErrorCards.MajorLogic, Thrown("no report"), null);

        Assert.EndsWith("Not all of them have a report; those that do are in the log folder.", main.Notice.MoreText);
        Assert.Contains(reporter.AppLog.Tail(5), l => l.Contains("Error with no report of its own") && l.Contains("card major-logic; fingerprint "));
    }

    [AvaloniaFact]
    public void Raise_AWorseErrorTwice_CarriesTheCountOfEverythingBeforeIt()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var time = new ManualTime();
        var reporter = new CrashReporter(new CrashLog(_dir)) { Time = time };
        using var watch = reporter.WatchUiThread(main, () => { });
        Exception Card(string behaviour) => Thrown(behaviour);

        reporter.Raise(ErrorCards.MinorLogic, Card("recovered"), null);       // recovered
        time.Advance(TimeSpan.FromMinutes(1));
        reporter.Raise(ErrorCards.MajorLogic, Card("degraded"), null);        // degraded: replaces, 1 before
        time.Advance(TimeSpan.FromMinutes(1));
        reporter.Raise(ErrorCards.Unhandled, Card("degraded too"), null);     // counted: +1
        time.Advance(TimeSpan.FromMinutes(1));
        reporter.Raise(ErrorCards.CriticalPlanar, Card("fatal"), null);       // fatal: replaces, 3 before

        Assert.Equal(ErrorCards.CriticalPlanar, main.Notice!.Card.Id);
        Assert.Equal(3, main.Notice.EarlierErrors);
    }

    [AvaloniaFact]
    public void TheReportOnScreen_IsNotTidiedAway_ByLaterReports()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var reporter = new CrashReporter(new CrashLog(_dir));
        using var watch = reporter.WatchUiThread(main, () => { });
        Assert.True(reporter.Raise(ErrorCards.MajorLogic, Thrown("on screen"), null));
        var onScreen = main.Notice!.LogPath!;

        // Reports from elsewhere (background tasks, toasts): far more than the folder keeps.
        for (var i = 0; i < CrashLog.KeepReports * 2; i++) Assert.NotNull(reporter.Report(Thrown("elsewhere " + i), fatal: false));

        Assert.True(File.Exists(onScreen));
        Assert.Equal(CrashLog.KeepReports + 1, Directory.GetFiles(_dir, "crash-*.txt").Length); // the kept ones, and the pinned one
    }

    [Fact]
    public void UnobservedTask_WhoseErrorsWereAllReportedAlready_IsNotReportedAgain_AndANewOneIs()
    {
        var reporter = new CrashReporter(new CrashLog(_dir));
        var seen = Thrown("seen");
        var seenToo = Thrown("seen too");
        reporter.Report(seen, fatal: false);
        reporter.Report(seenToo, fatal: false);
        Assert.Equal(2, Directory.GetFiles(_dir, "crash-*.txt").Length);

        // A dispatcher job's exception comes back as its task's: singly, nested, or several at once.
        reporter.OnUnobservedTask(new AggregateException(seen));
        reporter.OnUnobservedTask(new AggregateException(new AggregateException(seen), seenToo));
        Assert.Equal(2, Directory.GetFiles(_dir, "crash-*.txt").Length);

        reporter.OnUnobservedTask(new AggregateException(seen, Thrown("never seen")));
        reporter.OnUnobservedTask(new AggregateException());
        Assert.Equal(4, Directory.GetFiles(_dir, "crash-*.txt").Length);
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
