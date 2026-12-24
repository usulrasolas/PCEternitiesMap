using Avalonia.Headless.XUnit;
using EternitiesMap.App.Presentation;
using EternitiesMap.App.Services;
using EternitiesMap.App.Tests.TestSupport;
using EternitiesMap.App.ViewModels;
using EternitiesMap.Core;
using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Core.Settings;
using EternitiesMap.Core.Events;
using static EternitiesMap.App.Tests.TestSupport.TestCards;

namespace EternitiesMap.App.Tests.ViewModels;

/// <summary>Which errors become a plain message and which become a crash report.</summary>
[Collection(CrashReporterCollection.Name)]
public sealed class ErrorRoutingTests : IDisposable
{
    private readonly string _logs = Path.Combine(Path.GetTempPath(), "emap-routing-" + Guid.NewGuid().ToString("N"));
    private readonly StartMenuFixture _f = new();
    private readonly CrashReporter? _previous = CrashReporter.Current;

    public void Dispose()
    {
        CrashReporter.Current = _previous;
        _f.Dispose();
        if (Directory.Exists(_logs)) Directory.Delete(_logs, true);
    }

    private StartMenuViewModel MenuWithAPlayablePack()
    {
        _f.WritePack(_f.BuiltIn, "one", StartMenuFixture.Pack("one"));
        return _f.Menu();
    }

    private string[] Reports() => Directory.Exists(_logs) ? Directory.GetFiles(_logs, "crash-*.txt") : [];

    [Fact]
    public void NewGame_SetupProblem_IsABanner_NotACrash()
    {
        CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        var vm = MenuWithAPlayablePack();
        vm.CreateGame = _ => throw new GameSetupException("Duplicate card id \"x\".");

        vm.NewGameCommand.Execute(null);

        Assert.Equal("Couldn't start the game: Duplicate card id \"x\".", vm.Banner);
        Assert.Empty(_f.Started);
        Assert.Empty(Reports());
        Assert.True(vm.NewGameCommand.CanExecute(null));
    }

    /// <summary>ArgumentOutOfRangeException is an ArgumentException: the old catch showed such a bug as a setup banner.</summary>
    [Theory]
    [InlineData(typeof(ArgumentOutOfRangeException))]
    [InlineData(typeof(ArgumentNullException))]
    [InlineData(typeof(ArgumentException))]
    [InlineData(typeof(InvalidOperationException))]
    public void NewGame_Bug_IsNotShownAsASetupProblem_WithoutAReporterItPropagates(Type bug)
    {
        CrashReporter.Current = null;
        var vm = MenuWithAPlayablePack();
        var banner = vm.Banner;
        vm.CreateGame = _ => throw (Exception)Activator.CreateInstance(bug)!;

        Assert.Throws(bug, () => vm.NewGameCommand.Execute(null));

        Assert.Equal(banner, vm.Banner);
        Assert.Empty(_f.Started);
        Assert.True(vm.NewGameCommand.CanExecute(null));
    }

    [Fact]
    public void NewGame_Bug_WithAReporter_ShowsTheErrorCardAndWritesAReport()
    {
        var reporter = CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        var vm = MenuWithAPlayablePack();
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        main.ShowMenu(vm);
        using var watch = reporter.WatchUiThread(main, () => { });
        var banner = vm.Banner;
        vm.CreateGame = _ => throw new ArgumentOutOfRangeException("index", "engine bug");

        vm.NewGameCommand.Execute(null);

        // Nothing was started and the menu is intact: not "you probably shouldn't continue this game".
        Assert.Equal(ErrorCards.MajorLogic, main.Notice?.Card.Id);
        Assert.Contains("the game couldn't be started", main.Notice!.Details);
        Assert.Contains("ArgumentOutOfRangeException", File.ReadAllText(Assert.Single(Reports())));
        Assert.Equal(banner, vm.Banner);
        Assert.True(vm.NewGameCommand.CanExecute(null));
    }

    /// <summary>A card whose chaos ability has a bug.</summary>
    private sealed class BrokenChaos : IBehaviour
    {
        public void OnChaos(IBehaviourContext ctx, CardDef self)
        {
            ctx.AddCounters(self, 3); // changes the game, then fails: the change must not survive
            throw new InvalidOperationException("behaviour bug");
        }
    }

    /// <summary>A card whose upkeep has a bug (hit by the tracker's Next turn) and whose arrival has one too when asked.</summary>
    private sealed class BrokenHooks(bool onEnter) : IBehaviour
    {
        /// <summary>The upkeep bug only bites once this is set, so a game can be started first.</summary>
        public static bool UpkeepArmed { get; set; }

        public void OnUpkeep(IBehaviourContext ctx, CardDef self)
        {
            if (onEnter || !UpkeepArmed) return;
            ctx.AddCounters(self, 2);
            throw new InvalidOperationException("upkeep bug");
        }

        public void OnEnterActive(IBehaviourContext ctx, CardDef self)
        {
            if (onEnter) throw new InvalidOperationException("enter bug");
        }
    }

    /// <summary>A card whose chaos ability emits an event the app has no text for.</summary>
    private sealed class OddChaos : IBehaviour
    {
        public void OnChaos(IBehaviourContext ctx, CardDef self) => ctx.Emit(new UnmappedEvent());
    }

    private static Game NewGame(string behaviour, IReadOnlyList<string>? players = null)
    {
        var registry = BehaviourRegistry.CreateDefault();
        registry.Register("brokenChaos", _ => new BrokenChaos());
        registry.Register("brokenUpkeep", _ => new BrokenHooks(onEnter: false));
        registry.Register("brokenEnter", _ => new BrokenHooks(onEnter: true));
        registry.Register("oddChaos", _ => new OddChaos());
        return new Game([Plane("P0", "charge", B(behaviour)), .. Planes(8, from: 1)],
            new GameSettings { PhenomenonMode = PhenomenonMode.Off }, new StableRandom(), registry, new NoPackSettings(), players);
    }

    private static Game GameWithABrokenChaosCard()
    {
        var game = NewGame("brokenChaos");
        Assert.True(game.Start().Ok);
        return game;
    }

    [Fact]
    public void NewGame_StartThrowsInsideTheEngine_IsMajorLogicOnTheMenu_AndNewGameWorksAgain()
    {
        var reporter = CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        var vm = MenuWithAPlayablePack();
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        main.ShowMenu(vm);
        using var watch = reporter.WatchUiThread(main, () => { });
        vm.CreateGame = _ => NewGame("brokenEnter");

        vm.NewGameCommand.Execute(null);

        Assert.Equal(ErrorCards.MajorLogic, main.Notice?.Card.Id);
        Assert.StartsWith("enter bug — the game couldn't be started", main.Notice!.Details);
        Assert.Same(vm, main.Current);
        Assert.Empty(_f.Started);
        Assert.Single(Reports());
        Assert.True(vm.NewGameCommand.CanExecute(null));
    }

    [Fact]
    public void Tracker_ActionThrowsInsideTheEngine_IsMajorLogic_AndTheTurnDidNotAdvance()
    {
        var reporter = CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        var game = NewGame("brokenUpkeep", ["Ann", "Bob"]);
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        using var watch = reporter.WatchUiThread(main, () => { });
        Assert.True(game.Start().Ok);
        var started = game;
        using var board = new BoardViewModel(started, new FakeImages(), new FakeClock(), _f.Links, () => { });
        var active = started.State.Turns!.Active;

        BrokenHooks.UpkeepArmed = true;
        try { board.Tracker!.NextTurnCommand.Execute(null); }
        finally { BrokenHooks.UpkeepArmed = false; }

        Assert.Equal(ErrorCards.MajorLogic, main.Notice?.Card.Id);
        Assert.StartsWith("upkeep bug — the action was cancelled", main.Notice!.Details);
        Assert.Equal(active, started.State.Turns.Active);
        Assert.Equal(0, started.State.GetCounters(started.State.Active[0]));
    }

    [AvaloniaFact]
    public void Board_ShowingTheCardThrows_OnTheDispatcher_OneCard_TheRightOne_AndNoSecondRaise()
    {
        var reporter = CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        var game = GameWithABrokenChaosCard();
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        using var watch = reporter.WatchUiThread(main, () => { });
        using var board = new BoardViewModel(game, new FakeImages(), new FakeClock(), _f.Links, () => { });
        var thrown = 0;
        main.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.Notice) && main.Notice is not null && thrown++ == 0)
                throw new InvalidOperationException("the view threw while showing the card");
        };

        Avalonia.Threading.Dispatcher.UIThread.Post(() => board.ChaosCommand.Execute(null));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        // The rolled-back action keeps its own card; the dispatcher never sees the exception a second time.
        Assert.Equal(ErrorCards.MajorLogic, main.Notice?.Card.Id);
        var reports = Reports().Select(File.ReadAllText).ToList();
        Assert.Equal(2, reports.Count); // the engine error, and the failure to show its card
        Assert.Single(reports, r => r.Contains("behaviour bug"));
        Assert.Single(reports, r => r.Contains("the view threw while showing the card"));
        Assert.All(reports, r => Assert.DoesNotContain("unhandled-exception", r));
        Assert.Equal(0, game.State.GetCounters(game.State.Active[0]));
    }

    [Fact]
    public async Task Board_ReportSavedMidGame_TellsTheLogItsButtonIsNeeded_AndAThrowingOpenerIsAToast()
    {
        CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        var game = NewGame("oddChaos");
        Assert.True(game.Start().Ok);
        var links = new ThrowingLinks();
        using var board = new BoardViewModel(game, new FakeImages(), new FakeClock(), links, () => { });
        var changed = new List<string?>();
        board.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.False(board.HasReports);

        board.ChaosCommand.Execute(null); // through Run, with the drawer's binding already listening

        Assert.True(board.HasReports);
        Assert.Contains(nameof(BoardViewModel.HasReports), changed);
        Assert.StartsWith("Minor Universal Correction: ", board.Toasts.Log[0].Text);

        await board.OpenReportsCommand.ExecuteAsync(null);
        Assert.Equal("Couldn't open the crash report folder", board.Toasts.Log[0].Text);
    }

    private sealed class ThrowingLinks : ILinkOpener
    {
        public Task<bool> OpenAsync(Uri uri) => throw new InvalidOperationException("no browser");
        public Task<bool> OpenFolderAsync(string path) => throw new InvalidOperationException("no file manager");
    }

    [Fact]
    public void Board_EngineActionThrows_ShowsMajorLogic_TheGameIsAsBefore_AndPlayGoesOn()
    {
        var reporter = CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        var game = GameWithABrokenChaosCard();
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        using var watch = reporter.WatchUiThread(main, () => { });
        using var board = new BoardViewModel(game, new FakeImages(), new FakeClock(), _f.Links, () => { });
        var before = board.Describe(); // map, deck, pending step, undo

        board.ChaosCommand.Execute(null);

        Assert.Equal(ErrorCards.MajorLogic, main.Notice?.Card.Id);
        Assert.StartsWith("behaviour bug — the action was cancelled", main.Notice!.Details); // the error leads: it titles a bug report
        Assert.True(main.Notice.CanQuit);
        var text = File.ReadAllText(Assert.Single(Reports()));
        Assert.Contains("Error card (shown, or only named): major-logic", text);
        Assert.Contains("behaviour bug", text);
        // Rolled back: same state, and the failed action left nothing to undo.
        Assert.Equal(before, board.Describe());
        Assert.Equal(0, game.State.GetCounters(game.State.Active[0]));
        Assert.Equal("Nothing to undo", game.UndoBlockedReason);
        Assert.Empty(board.Toasts.Log);

        // The board still works once the card is dismissed.
        main.Notice.DismissCommand.Execute(null);
        board.PlaneswalkCommand.Execute(null);
        Assert.IsType<EternitiesMap.Core.State.ChoosingWalkTarget>(game.State.Pending);
    }

    /// <summary>Images that start failing on demand: drawing the board after an action then throws.</summary>
    private sealed class FailingImages : IImageSource
    {
        private readonly FakeImages _inner = new();
        public bool Fail { get; set; }
        public event Action<string>? ImageChanged { add { } remove { } }
        public object Get(CardDef card) => Fail ? throw new InvalidOperationException("drawing bug") : _inner.Get(card);
        public bool IsPlaceholder(object image) => _inner.IsPlaceholder(image);
    }

    [Fact]
    public void Board_FailureAfterTheEngineActed_IsSomethingHasGoneWrong_NotMajorLogic_AndIsReportedOnce()
    {
        var reporter = CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        var game = TestGames.Create(Planes(9), start: true);
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        using var watch = reporter.WatchUiThread(main, () => { });
        var images = new FailingImages();
        using var board = new BoardViewModel(game, images, new FakeClock(), _f.Links, () => { });

        images.Fail = true;
        board.PlaneswalkCommand.Execute(null);

        // The action itself happened; only showing it failed.
        Assert.IsType<EternitiesMap.Core.State.ChoosingWalkTarget>(game.State.Pending);
        Assert.Equal(ErrorCards.Unhandled, main.Notice?.Card.Id);
        Assert.Contains("Error card (shown, or only named): unhandled-exception", File.ReadAllText(Assert.Single(Reports())));
    }

    [Fact]
    public void Board_EngineActionThrows_WithAReporterButNoWindow_IsReportedOnce_AndPropagates()
    {
        CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        using var board = new BoardViewModel(GameWithABrokenChaosCard(), new FakeImages(), new FakeClock(), _f.Links, () => { });
        Assert.Throws<InvalidOperationException>(() => board.ChaosCommand.Execute(null));
        Assert.Contains("Error card (shown, or only named): major-logic", File.ReadAllText(Assert.Single(Reports())));
    }

    [Fact]
    public void Board_EngineActionThrows_WithoutAReporter_Propagates()
    {
        CrashReporter.Current = null;
        using var board = new BoardViewModel(GameWithABrokenChaosCard(), new FakeImages(), new FakeClock(), _f.Links, () => { });
        Assert.Throws<InvalidOperationException>(() => board.ChaosCommand.Execute(null));
    }

    [Fact]
    public async Task Board_SavedReportForAToastError_CanBeOpenedFromTheLog()
    {
        CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        using var board = new BoardViewModel(TestGames.Create(Planes(9), start: true), new FakeImages(), new FakeClock(),
            _f.Links, () => { });
        Assert.False(board.HasReports);
        await board.OpenReportsCommand.ExecuteAsync(null);
        Assert.Empty(_f.Links.OpenedFolders);

        using var withError = new BoardViewModel(TestGames.Create(Planes(9), start: true), new FakeImages(), new FakeClock(),
            _f.Links, () => { }, [new UnmappedEvent()]);
        Assert.True(withError.HasReports);
        await withError.OpenReportsCommand.ExecuteAsync(null);
        Assert.Equal([_logs], _f.Links.OpenedFolders);

        _f.Links.Succeeds = false;
        await withError.OpenReportsCommand.ExecuteAsync(null);
        Assert.Equal("Couldn't open the crash report folder", withError.Toasts.Log[0].Text);
    }

    private sealed record UnmappedEvent : GameEvent;
    private sealed record OtherUnmappedEvent : GameEvent;

    [Fact]
    public void Board_UndescribableEvents_OneReportPerEventType_AndTheToastSaysSo()
    {
        CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        var source = Plane("P0");
        var game = TestGames.Create([source, .. Planes(8, from: 1)], start: true);

        using var board = new BoardViewModel(game, new FakeImages(), new FakeClock(), _f.Links, () => { },
            [new UnmappedEvent(), new UnmappedEvent(), new OtherUnmappedEvent(), new Reminder(source, "Must be seen", true)]);

        var reports = Reports();
        Assert.Equal(2, reports.Length);
        Assert.All(reports, r =>
        {
            Assert.DoesNotContain("-fatal", Path.GetFileName(r));
            Assert.Contains("Unmapped GameEvent type", File.ReadAllText(r));
        });
        var texts = board.Toasts.Log.Select(m => m.Text).Reverse().ToList(); // oldest first
        Assert.Equal(4, texts.Count);
        Assert.Contains("report was saved; the Log has a button", texts[0]);
        Assert.StartsWith("Minor Universal Correction: ", texts[0]);
        Assert.All(reports, r => Assert.Contains("Error card (shown, or only named): minor-logic", File.ReadAllText(r)));
        Assert.DoesNotContain("report was saved", texts[1]); // same type again: no second report
        Assert.Contains("report was saved", texts[2]);
        Assert.Equal("Must be seen", texts[3]);
        // The reminder after the bad events still blocks the board until acknowledged.
        Assert.Equal(new PlayerMessage("Must be seen", MessageKind.MustAcknowledge), board.Modal);
        Assert.Equal(3, board.Toasts.Log.Count(m => m.IsWarning));
    }
}
