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

    [AvaloniaFact]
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
    [AvaloniaTheory]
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

    [AvaloniaFact]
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
        // P0 starts at the centre and P1 next to it; both carry the behaviour, so a game can lose two cards.
        return new Game([Plane("P0", "charge", B(behaviour)), Plane("P1", "charge", B(behaviour)), .. Planes(11, from: 2)],
            new GameSettings { PhenomenonMode = PhenomenonMode.Off }, new StableRandom(), registry, new NoPackSettings(), players);
    }

    private static Game GameWithABrokenChaosCard()
    {
        var game = NewGame("brokenChaos");
        Assert.True(game.Start().Ok);
        return game;
    }

    [AvaloniaFact]
    public void NewGame_ACardFailsWhileStarting_TheGameStartsWithItsStandIn_AndSaysSo()
    {
        var reporter = CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        var vm = MenuWithAPlayablePack();
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        main.ShowMenu(vm);
        using var watch = reporter.WatchUiThread(main, () => { });
        // Only P0 (the starting plane) has the bug.
        var registry = BehaviourRegistry.CreateDefault();
        registry.Register("brokenEnter", _ => new BrokenHooks(onEnter: true));
        vm.CreateGame = _ => new Game([Plane("P0", null, B("brokenEnter")), .. Planes(12, from: 1)],
            new GameSettings { PhenomenonMode = PhenomenonMode.Off }, new StableRandom(), registry, new NoPackSettings());

        vm.NewGameCommand.Execute(null);

        var game = Assert.Single(_f.Started);
        Assert.Equal("t:P0", game.State.Active[0].Id);
        Assert.Equal(["t:P0"], game.Quarantined.Select(c => c.Id));
        Assert.Equal(ErrorCards.InvalidPlane, main.Notice?.Card.Id);
        Assert.StartsWith("P0 failed (OnEnterActive): enter bug — the game was started again without its abilities", main.Notice!.Details);
        Assert.DoesNotContain("Also switched off", main.Notice.Details);
        Assert.Contains("Error card (shown, or only named): invalid-plane", File.ReadAllText(Assert.Single(Reports())));
    }

    [AvaloniaFact]
    public void NewGame_CardAfterCardFailsWhileStarting_GivesUp_AsMajorLogicOnTheMenu_AndNewGameWorksAgain()
    {
        var reporter = CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        var vm = MenuWithAPlayablePack();
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        main.ShowMenu(vm);
        using var watch = reporter.WatchUiThread(main, () => { });
        // Every plane has the bug. A random source that really shuffles, so each new start meets another of them.
        var registry = BehaviourRegistry.CreateDefault();
        registry.Register("brokenEnter", _ => new BrokenHooks(onEnter: true));
        vm.CreateGame = _ => new Game([.. Enumerable.Range(0, 30).Select(i => Plane("P" + i, null, B("brokenEnter")))],
            new GameSettings { PhenomenonMode = PhenomenonMode.Off }, new SystemRandom(7), registry, new NoPackSettings());

        vm.NewGameCommand.Execute(null);

        Assert.Equal(ErrorCards.MajorLogic, main.Notice?.Card.Id);
        Assert.Contains("the game couldn't be started", main.Notice!.Details);
        Assert.Same(vm, main.Current);
        Assert.Empty(_f.Started);
        // One report per card that was switched off on the way, the last of them with the card that was shown.
        Assert.Equal(StartMenuViewModel.MaxFailedCardsAtStart + 1, Reports().Length);
        Assert.True(vm.NewGameCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public void Tracker_CardBehaviourThrows_ShowsItsStandIn_AndTheTurnDidNotAdvance()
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

        Assert.Equal(ErrorCards.InvalidPlane, main.Notice?.Card.Id);
        Assert.StartsWith("P0 failed (OnUpkeep): upkeep bug — the action was cancelled", main.Notice!.Details);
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
        Assert.Equal(ErrorCards.InvalidPlane, main.Notice?.Card.Id);
        var reports = Reports().Select(File.ReadAllText).ToList();
        Assert.Equal(2, reports.Count); // the engine error, and the failure to show its card
        Assert.Single(reports, r => r.Contains("behaviour bug"));
        Assert.Single(reports, r => r.Contains("the view threw while showing the card"));
        Assert.All(reports, r => Assert.DoesNotContain("unhandled-exception", r));
        Assert.Equal(0, game.State.GetCounters(game.State.Active[0]));
    }

    [AvaloniaFact]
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

    [AvaloniaFact]
    public void Board_CardBehaviourThrows_ShowsItsStandIn_TheGameIsAsBefore_AndTheCardIsSwitchedOff()
    {
        var reporter = CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        var game = GameWithABrokenChaosCard();
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        using var watch = reporter.WatchUiThread(main, () => { });
        using var board = new BoardViewModel(game, new FakeImages(), new FakeClock(), _f.Links, () => { });
        reporter.Context = board.Describe;
        var p0 = game.State.Active[0];
        var centre = board.Cells.Single(c => c.Coord == EternitiesMap.Core.Geometry.Coord.Origin);
        Assert.Null(centre.Tiles[0].StandIn);

        board.ChaosCommand.Execute(null);

        // The first card to fail in a game gets the "invalid plane" card, and the notice says what happened to it.
        Assert.Equal(ErrorCards.InvalidPlane, main.Notice?.Card.Id);
        Assert.StartsWith("P0 failed (OnChaos): behaviour bug — the action was cancelled", main.Notice!.Details); // the error leads: it titles a bug report
        Assert.Contains("“Betwixt The Aether Itself”", main.Notice.Details);
        Assert.Contains("You can keep playing", main.Notice.Details);
        Assert.True(main.Notice.CanQuit);
        var text = File.ReadAllText(Assert.Single(Reports()));
        Assert.Contains("Error card (shown, or only named): invalid-plane", text);
        Assert.Contains("behaviour bug", text);
        Assert.Contains("Switched off after failing: P0 [t:P0]", text);
        // Rolled back: the counter the failing action added is gone, and the failed action left nothing to undo.
        Assert.Equal(0, game.State.GetCounters(p0));
        Assert.Equal("Nothing to undo", game.UndoBlockedReason);
        Assert.Empty(board.Toasts.Log);
        // The card is still on the map, drawn and announced as its stand-in.
        Assert.Equal([p0], centre.Cards);
        Assert.Equal(ErrorCards.InvalidPlane, centre.Tiles[0].StandIn?.Id);
        Assert.True(centre.Tiles[0].IsStandIn);
        Assert.False(centre.Tiles[0].ShowsImage);
        Assert.StartsWith("Betwixt The Aether Itself, error card replacing P0", centre.AccessibleName);

        // The same action now goes through: the card has no abilities, so the players are shown it to resolve by hand.
        main.Notice.DismissCommand.Execute(null);
        board.ChaosCommand.Execute(null);
        Assert.Null(main.Notice);
        Assert.Single(Reports());
        var zoom = Assert.IsType<ZoomOverlay>(board.Overlay);
        Assert.Equal("Betwixt The Aether Itself (in place of P0)", zoom.Title);
        Assert.Equal(ErrorCards.InvalidPlane, zoom.Items[0].StandIn?.Id);
        Assert.Equal("Chaos on Betwixt The Aether Itself (in place of P0) — it has no chaos ability of its own; read the card",
            board.Toasts.Log[0].Text);
    }

    [AvaloniaTheory]
    [InlineData(CardKind.Plane, 0, ErrorCards.InvalidPlane)]
    [InlineData(CardKind.Plane, 1, ErrorCards.CriticalPlanar)]
    [InlineData(CardKind.Plane, 5, ErrorCards.CriticalPlanar)]
    [InlineData(CardKind.Phenomenon, 0, ErrorCards.InvalidPhenomenon)]
    [InlineData(CardKind.Phenomenon, 1, ErrorCards.CriticalPhenomenon)]
    [InlineData(CardKind.Phenomenon, 5, ErrorCards.CriticalPhenomenon)]
    public void StandIn_ByKindAndOrderOfFailure(CardKind kind, int order, string cardId) =>
        Assert.Equal(cardId, StandIns.CardId(kind, order));

    [AvaloniaFact]
    public void StandIn_Tile_NeverDrawsThePlaceholderNameOverTheErrorCard()
    {
        var card = Plane("P0");
        var plain = new CardTile(card, "img", IsPlaceholder: true);
        Assert.True(plain.ShowsName && plain.ShowsImage && !plain.IsStandIn);
        var standIn = plain with { StandIn = ErrorCards.Get(ErrorCards.InvalidPlane) };
        Assert.True(standIn.IsStandIn);
        Assert.False(standIn.ShowsName);
        Assert.False(standIn.ShowsImage);
        var overlay = new OverlayCard(card, "img") { IsPlaceholder = true, StandIn = ErrorCards.Get(ErrorCards.InvalidPlane) };
        Assert.False(overlay.ShowsName);
        Assert.False(overlay.ShowsImage);
        Assert.Equal("Betwixt The Aether Itself, error card replacing P0", overlay.SpokenName);
    }

    /// <summary>A phenomenon whose own behaviour has a bug.</summary>
    private sealed class BrokenPhenomenon : IBehaviour
    {
        public bool OnEncounteredAsPhenomenon(IBehaviourContext ctx, CardDef self) => throw new InvalidOperationException("phenomenon bug");
    }

    [AvaloniaFact]
    public void Board_PhenomenonBehaviourThrows_ItsStandInIsWhatThePlayersAreShownToResolve()
    {
        var reporter = CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        var registry = BehaviourRegistry.CreateDefault();
        registry.Register("brokenPhenomenon", _ => new BrokenPhenomenon());
        // Classic phenomena at 100%: the next planeswalk meets X. In this mode a phenomenon never sits in a map
        // cell, so the overlay is the only place the players see it.
        var game = new Game([.. Planes(9), Phen("X", B("brokenPhenomenon"))],
            new GameSettings { PhenomenonMode = PhenomenonMode.Classic, PhenomenonWalkChance = 100 }, new StableRandom(),
            registry, new NoPackSettings());
        Assert.True(game.Start().Ok);
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        using var watch = reporter.WatchUiThread(main, () => { });
        using var board = new BoardViewModel(game, new FakeImages(), new FakeClock(), _f.Links, () => { });
        var target = game.State.Map.Keys.First(k => k != EternitiesMap.Core.Geometry.Coord.Origin);
        board.PlaneswalkCommand.Execute(null);

        board.CellCommand.Execute(target);

        Assert.Equal(ErrorCards.InvalidPhenomenon, main.Notice?.Card.Id);
        Assert.StartsWith("X failed (OnEncounteredAsPhenomenon): phenomenon bug — the action was cancelled", main.Notice!.Details);
        Assert.Equal(["t:X"], game.Quarantined.Select(c => c.Id));

        // The same walk again meets X again, now as its stand-in.
        main.Notice.DismissCommand.Execute(null);
        board.CellCommand.Execute(target);
        Assert.Null(main.Notice);
        var overlay = Assert.IsType<AcknowledgeOverlay>(board.Overlay);
        Assert.Equal("A Tree Falls, and Leaves No Trace (in place of X) — read it, then tap Continue", overlay.Title);
        Assert.Equal(ErrorCards.InvalidPhenomenon, overlay.Cards[0].StandIn?.Id);
        Assert.Equal("A Tree Falls, and Leaves No Trace, error card replacing X", overlay.Cards[0].SpokenName);
        Assert.False(overlay.Cards[0].ShowsImage);

        board.ChooseCommand.Execute("continue");
        Assert.Null(game.State.Pending);
    }

    [AvaloniaFact]
    public void Board_SecondCardToFail_GetsTheCriticalCard_WhichSaysToEndTheGame()
    {
        var reporter = CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        var game = GameWithABrokenChaosCard();
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        using var watch = reporter.WatchUiThread(main, () => { });
        using var board = new BoardViewModel(game, new FakeImages(), new FakeClock(), _f.Links, () => { });
        board.ChaosCommand.Execute(null);
        main.Notice!.DismissCommand.Execute(null);
        var p1At = game.State.Map.Single(kv => kv.Value.Any(c => c.Id == "t:P1")).Key;
        board.PlaneswalkCommand.Execute(null);
        board.CellCommand.Execute(p1At);
        Assert.Equal("t:P1", game.State.Active[0].Id);

        board.ChaosCommand.Execute(null);

        Assert.Equal(ErrorCards.CriticalPlanar, main.Notice?.Card.Id);
        Assert.Equal(ErrorSeverity.Fatal, main.Notice!.Card.Severity);
        Assert.StartsWith("P1 failed (OnChaos): behaviour bug", main.Notice.Details);
        Assert.Contains("please end the game", main.Notice.Details);
        Assert.Equal(["t:P0", "t:P1"], game.Quarantined.Select(c => c.Id));
        // Each card keeps the stand-in it was given: the first is not promoted when a second one fails.
        var tiles = board.Cells.SelectMany(c => c.Tiles).Where(t => t.IsStandIn).ToDictionary(t => t.Card.Id, t => t.StandIn!.Id);
        Assert.Equal(ErrorCards.InvalidPlane, tiles["t:P0"]);
        Assert.Equal(ErrorCards.CriticalPlanar, tiles["t:P1"]);
    }

    /// <summary>Shuffles keep their order (like <see cref="StableRandom"/>) until armed; then every call throws.</summary>
    private sealed class BreakableRandom : IRandom
    {
        public bool Broken { get; set; }
        public int NextInt(int maxExclusive) => Broken ? throw new InvalidOperationException("engine bug") : maxExclusive - 1;
    }

    [AvaloniaFact]
    public void Board_EngineItselfThrows_NoCardToBlame_IsMajorLogic_AndNothingIsSwitchedOff()
    {
        var reporter = CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        var random = new BreakableRandom();
        // Classic phenomena: every planeswalk asks the random source whether a phenomenon turns up.
        var game = new Game([.. Planes(9), Phen("X")],
            new GameSettings { PhenomenonMode = PhenomenonMode.Classic, PhenomenonWalkChance = 100 }, random,
            BehaviourRegistry.CreateDefault(), new NoPackSettings());
        Assert.True(game.Start().Ok);
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        using var watch = reporter.WatchUiThread(main, () => { });
        using var board = new BoardViewModel(game, new FakeImages(), new FakeClock(), _f.Links, () => { });
        var target = game.State.Map.Keys.First(k => k != EternitiesMap.Core.Geometry.Coord.Origin);
        var active = game.State.Active[0];
        board.PlaneswalkCommand.Execute(null);

        random.Broken = true;
        board.CellCommand.Execute(target);

        Assert.Equal(ErrorCards.MajorLogic, main.Notice?.Card.Id);
        Assert.StartsWith("engine bug — the action was cancelled", main.Notice!.Details);
        Assert.Empty(game.Quarantined);
        Assert.Equal(active, game.State.Active[0]);
        Assert.IsType<EternitiesMap.Core.State.ChoosingWalkTarget>(game.State.Pending); // back to choosing a target
        Assert.DoesNotContain(board.Cells.SelectMany(c => c.Tiles), t => t.IsStandIn);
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

    [AvaloniaFact]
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

    [AvaloniaFact]
    public void Board_EngineActionThrows_WithAReporterButNoWindow_IsReportedOnce_AndPropagates()
    {
        CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        using var board = new BoardViewModel(GameWithABrokenChaosCard(), new FakeImages(), new FakeClock(), _f.Links, () => { });
        Assert.Throws<BehaviourFailedException>(() => board.ChaosCommand.Execute(null));
        Assert.Contains("Error card (shown, or only named): invalid-plane", File.ReadAllText(Assert.Single(Reports())));
    }

    [AvaloniaFact]
    public void Board_EngineActionThrows_WithoutAReporter_Propagates()
    {
        CrashReporter.Current = null;
        var game = GameWithABrokenChaosCard();
        using var board = new BoardViewModel(game, new FakeImages(), new FakeClock(), _f.Links, () => { });
        Assert.Throws<BehaviourFailedException>(() => board.ChaosCommand.Execute(null));
        Assert.Equal(["t:P0"], game.Quarantined.Select(c => c.Id)); // the engine switches the card off whoever is listening
    }

    [AvaloniaFact]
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

    [AvaloniaFact]
    public void ReloadingCardSets_WritesItsWarningsToTheAppLog()
    {
        var reporter = CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        _f.WritePack(_f.BuiltIn, "one", StartMenuFixture.Pack("one"));
        var vm = _f.Menu();
        Assert.DoesNotContain(reporter.AppLog.Tail(50), l => l.Contains("reload", StringComparison.OrdinalIgnoreCase));

        _f.WritePack(_f.BuiltIn, "broken", "{ not json");
        vm.ReloadPacksCommand.Execute(null);

        var lines = reporter.AppLog.Tail(50);
        Assert.Contains(lines, l => l.EndsWith("Card sets reloaded: 1 warning(s)"));
        Assert.Contains(lines, l => l.Contains("Reload warning: ") && l.Contains("broken"));

        // A clean reload says so too.
        Directory.Delete(Path.Combine(_f.BuiltIn, "broken"), true);
        vm.ReloadPacksCommand.Execute(null);
        Assert.Contains(reporter.AppLog.Tail(50), l => l.EndsWith("Card sets reloaded: 0 warning(s)"));
    }

    private sealed record UnmappedEvent : GameEvent;
    private sealed record OtherUnmappedEvent : GameEvent;

    [AvaloniaFact]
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
