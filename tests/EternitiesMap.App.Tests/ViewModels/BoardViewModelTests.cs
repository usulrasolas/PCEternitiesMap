using EternitiesMap.App.Presentation;
using EternitiesMap.App.Services;
using EternitiesMap.App.Tests.TestSupport;
using EternitiesMap.App.ViewModels;
using EternitiesMap.Core;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Geometry;
using EternitiesMap.Core.State;
using static EternitiesMap.App.Tests.TestSupport.TestCards;

namespace EternitiesMap.App.Tests.ViewModels;

public class BoardViewModelTests
{
    private static readonly Coord East = new(1, 0);
    private readonly FakeClock _clock = new();
    private readonly StartMenuFixture.FakeLinks _links = new();
    private int _backToMenu;

    private BoardViewModel Board(Game game) => new(game, new FakeImages(), _clock, _links, () => _backToMenu++);

    /// <summary>A started game: <paramref name="origin"/> at the centre, P1–P4 around it, then P5… in the deck.</summary>
    private static Game Started(CardDef origin, IReadOnlyList<string>? players = null, int deck = 8) =>
        TestGames.Create([origin, .. Planes(4 + deck, from: 1)], players: players, start: true);

    private static Game Started() => Started(Plane("P0"));

    private static CellViewModel Cell(BoardViewModel board, Coord at) => board.Cells.Single(c => c.Coord == at);

    private static IEnumerable<string> ToastTexts(BoardViewModel board) => board.Toasts.Visible.Select(m => m.Text);

    private static BehaviourDef Reveal(int n) => B("chaosRevealResolve", ("count", n.ToString()));
    private static readonly BehaviourDef Scry = B("chaosScryTop", ("count", "1"));

    [Fact]
    public void BoardVm_Start_ShowsActiveAndNeighbours()
    {
        var board = Board(Started());

        Assert.Equal(Coord.Visible, board.Cells.Select(c => c.Coord));
        Assert.Equal(5, board.Cells.Count(c => c.Cards.Count > 0));
        var centre = Cell(board, Coord.Origin);
        Assert.True(centre.IsActive);
        Assert.Equal("P0", Assert.Single(centre.Cards).Name);
        Assert.Equal(["img:t:P0"], centre.Images);
        Assert.Single(board.Cells, c => c.IsActive);
        Assert.Equal(["P1", "P2", "P3", "P4"], Coord.Orthogonals.Select(c => Assert.Single(Cell(board, c).Cards).Name));
        Assert.Equal("Planeswalk or roll Chaos (tap a card to see it larger)", board.Status);
        Assert.Null(board.Overlay);
        Assert.Null(board.Modal);
        Assert.Null(board.Tracker);
        Assert.Equal("Nothing to undo", board.UndoDisabledReason);
        Assert.False(board.UndoCommand.CanExecute(null));
        Assert.True(board.PlaneswalkCommand.CanExecute(null));
        Assert.True(board.ChaosCommand.CanExecute(null));
    }

    [Fact]
    public void BoardVm_CardsLeft_CountsDown_AndWarnsOnceWhenEmpty()
    {
        // Persistent map: nothing returns to the deck. 13 cards: 5 on the map at the start, 8 left; each walk east reveals 3.
        var game = TestGames.Create([Plane("P0"), .. Planes(12, from: 1)], start: true,
            settings: new GameSettings { CullDistantPlanes = false });
        var board = Board(game);
        Assert.Equal("Deck: 8 cards", board.CardsLeft);

        const string empty = "The planar deck is empty — no new planes will appear";
        for (var step = 1; step <= 3; step++)
        {
            board.PlaneswalkCommand.Execute(null);
            board.CellCommand.Execute(East);
        }
        Assert.Equal("Deck: empty", board.CardsLeft);
        Assert.True(board.Toasts.Visible.Single(m => m.Text == empty).IsWarning);

        board.PlaneswalkCommand.Execute(null);
        board.CellCommand.Execute(new Coord(-1, 0)); // back west: still possible
        Assert.Equal("Deck: empty", board.CardsLeft);
        Assert.Single(board.Toasts.Log, m => m.Text == empty); // said once, not again while it stays empty

        // Undo the walk back, its "begin planeswalk", then the walk that emptied the deck: the cards come back.
        for (var i = 0; i < 3; i++) board.UndoCommand.Execute(null);
        Assert.Equal("Deck: 2 cards", board.CardsLeft);
    }

    [Fact]
    public void BoardVm_Planeswalk_HighlightsTargets_ThenWalks()
    {
        var board = Board(Started());

        board.PlaneswalkCommand.Execute(null);

        Assert.Equal(Coord.Orthogonals.OrderBy(c => c.X).ThenBy(c => c.Y),
            board.Cells.Where(c => c.IsTarget).Select(c => c.Coord).OrderBy(c => c.X).ThenBy(c => c.Y));
        Assert.Equal(Coord.Diagonals.OrderBy(c => c.X).ThenBy(c => c.Y),
            board.Cells.Where(c => c.IsHellrideTarget).Select(c => c.Coord).OrderBy(c => c.X).ThenBy(c => c.Y));
        Assert.Equal("Cancel", board.PlaneswalkLabel);
        Assert.Equal("Planeswalk: tap a glowing plane (diagonals = hellride)", board.Status);

        board.CellCommand.Execute(East);

        Assert.Equal("P3", Assert.Single(Cell(board, Coord.Origin).Cards).Name);
        Assert.DoesNotContain(board.Cells, c => c.IsTarget || c.IsHellrideTarget);
        Assert.Contains("Planeswalked to P3", ToastTexts(board));
        Assert.Equal("Planeswalk", board.PlaneswalkLabel);
        Assert.Null(board.Overlay);
    }

    [Fact]
    public void BoardVm_PlaneswalkTwice_Cancels()
    {
        var game = Started();
        var board = Board(game);

        board.PlaneswalkCommand.Execute(null);
        board.PlaneswalkCommand.Execute(null);

        Assert.Null(game.State.Pending);
        Assert.Contains("Planeswalk cancelled", ToastTexts(board));
        Assert.DoesNotContain(board.Cells, c => c.IsTarget);
    }

    [Fact]
    public void BoardVm_CellClickDuringPending_Ignored()
    {
        var game = Started(Plane("Pools", null, Reveal(2)));
        var board = Board(game);
        board.ChaosCommand.Execute(null);
        var overlay = Assert.IsType<RevealOverlay>(board.Overlay);
        var pending = game.State.Pending;
        var toasts = board.Toasts.Log.Count;

        board.CellCommand.Execute(Coord.Origin);
        board.CellCommand.Execute(East);

        Assert.Same(overlay, board.Overlay);
        Assert.Same(pending, game.State.Pending);
        Assert.Equal(toasts, board.Toasts.Log.Count);
    }

    [Fact]
    public void BoardVm_Walked_FiresOncePerPlaneswalk_NotForUndo()
    {
        var board = Board(Started());
        var steps = new List<Coord>();
        board.Walked += steps.Add;

        board.PlaneswalkCommand.Execute(null);
        Assert.Empty(steps); // only choosing a target
        board.CellCommand.Execute(East);
        Assert.Equal([East], steps);

        board.UndoCommand.Execute(null);
        Assert.Equal([East], steps);

        board.CellCommand.Execute(new Coord(1, 1));
        Assert.Equal([East, new Coord(1, 1)], steps);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void BoardVm_StarsTwinkleOnlyWhileTheyMove(bool moving, bool twinkling, bool twinkles)
    {
        var board = new BoardViewModel(Started(), new FakeImages(), _clock, _links, () => { },
            movingStars: moving, twinklingStars: twinkling);
        Assert.Equal(moving, board.MovingStars);
        Assert.Equal(twinkles, board.TwinklingStars);
    }

    [Fact]
    public void BoardVm_ByDefault_StarsMoveAndDoNotTwinkle()
    {
        var board = Board(Started());
        Assert.True(board.MovingStars);
        Assert.False(board.TwinklingStars);
    }

    [Fact]
    public void BoardVm_RefusedAction_ShowsReasonToast()
    {
        var game = Started();
        var board = Board(game);

        board.UndoCommand.Execute(null);
        Assert.Equal(new PlayerMessage("Nothing to undo", MessageKind.Warning), board.Toasts.Visible.Last());

        board.PlaneswalkCommand.Execute(null);
        Assert.Equal("Finish the current step first", board.ChaosDisabledReason);
        Assert.False(board.ChaosCommand.CanExecute(null));
        board.ChaosCommand.Execute(null);
        Assert.Equal(new PlayerMessage("Finish the current step first", MessageKind.Warning), board.Toasts.Visible.Last());

        // A non-target cell while choosing: the walk refusal is shown, nothing is zoomed.
        board.CellCommand.Execute(new Coord(2, 0));
        Assert.Equal(new PlayerMessage("That plane can't be reached from here", MessageKind.Warning),
            board.Toasts.Visible.Last());
        Assert.Null(board.Overlay);
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
    }

    [Fact]
    public void BoardVm_UndoDuringPending_RestoresAndClearsOverlay()
    {
        var game = Started(Plane("Pools", null, Reveal(2)));
        var board = Board(game);
        var deck = game.State.Deck.Count;
        board.ChaosCommand.Execute(null);
        Assert.IsType<RevealOverlay>(board.Overlay);
        Assert.True(board.UndoCommand.CanExecute(null));

        board.UndoCommand.Execute(null);

        Assert.Null(board.Overlay);
        Assert.Null(game.State.Pending);
        Assert.Equal(deck, game.State.Deck.Count);
        Assert.Contains("Undid: Chaos", ToastTexts(board));
        Assert.Equal("Planeswalk or roll Chaos (tap a card to see it larger)", board.Status);
    }

    [Fact]
    public void BoardVm_ChaosReveal_ShowsOverlay_DoneReturnsCards()
    {
        var game = Started(Plane("Pools", null, Reveal(2)));
        var board = Board(game);

        board.ChaosCommand.Execute(null);

        var overlay = Assert.IsType<RevealOverlay>(board.Overlay);
        Assert.Equal(["P5", "P6"], overlay.Cards.Select(c => c.Name));
        Assert.Equal(["img:t:P5", "img:t:P6"], overlay.Cards.Select(c => c.Image));
        Assert.Equal("Pools: resolve all 2 chaos abilities in any order, then tap Done", overlay.Title);
        Assert.Equal(board.Status, overlay.Title);
        Assert.Equal(["Done", "Undo"], overlay.Buttons.Select(b => b.Label));
        var done = overlay.Buttons[0];
        Assert.Equal(("Done", "done"), (done.Label, done.Parameter));

        done.Command.Execute(done.Parameter);

        Assert.Null(board.Overlay);
        Assert.Equal(["P5", "P6"], game.State.Deck.Cards.TakeLast(2).Select(c => c.Name));
    }

    [Fact]
    public void BoardVm_ScryTop_ButtonsTopBottom()
    {
        var game = Started(Plane("Stairs", null, Scry));
        var board = Board(game);

        board.ChaosCommand.Execute(null);

        var overlay = Assert.IsType<ScryOverlay>(board.Overlay);
        Assert.Equal("P5", Assert.Single(overlay.Cards).Name);
        Assert.Equal([("Keep on top", "top"), ("Put on bottom", "bottom"), ("Undo", null)],
            overlay.Buttons.Select(b => (b.Label, b.Parameter)));

        overlay.Buttons[1].Command.Execute(overlay.Buttons[1].Parameter);

        Assert.Null(board.Overlay);
        Assert.Equal("P5", game.State.Deck.Cards[^1].Name);
        Assert.Contains("P5 put on bottom of the planar deck", ToastTexts(board));
    }

    /// <summary>Classic mode, walk chance 100%: walking east meets the merge phenomenon, revealing A and B.</summary>
    private static Game MergeGame(CardDef a, CardDef b)
    {
        var merge = Phen("Merge", B("phenomenonMergePlanes"));
        var settings = new GameSettings { PhenomenonMode = PhenomenonMode.Classic, PhenomenonWalkChance = 100, PhenomenonHellrideChance = 0 };
        return TestGames.Create([.. Planes(5), a, b, .. Planes(6, from: 7), merge], settings, start: true);
    }

    [Fact]
    public void BoardVm_MergedPlanes_MixedCards_OnlyCounterCardHasItem()
    {
        var game = MergeGame(Plane("A", "scroll"), Plane("B"));
        var board = Board(game);
        board.PlaneswalkCommand.Execute(null);
        board.CellCommand.Execute(East);

        var ack = Assert.IsType<AcknowledgeOverlay>(board.Overlay);
        Assert.Equal(["Merge", "A", "B"], ack.Cards.Select(c => c.Name));
        Assert.Equal(["Continue", "Undo"], ack.Buttons.Select(b => b.Label));
        var go = ack.Buttons[0];
        Assert.Equal(("Continue", "continue"), (go.Label, go.Parameter));
        go.Command.Execute(go.Parameter);

        Assert.Null(board.Overlay);
        var centre = Cell(board, Coord.Origin);
        Assert.Equal(["A", "B"], centre.Cards.Select(c => c.Name));
        Assert.Equal(["img:t:A", "img:t:B"], centre.Images);
        Assert.Equal([("A", "scroll", 0)],
            board.ActiveCounters.Select(c => (c.Name, c.CounterName, c.Value)));

        board.ActiveCounters[0].Plus.Execute(null);
        Assert.Equal(1, board.ActiveCounters[0].Value);
        Assert.Equal("1 scroll", centre.Badge);

        board.CellCommand.Execute(Coord.Origin);
        var zoom = Assert.IsType<ZoomOverlay>(board.Overlay);
        Assert.Equal(["A", "B"], zoom.Items.Select(i => i.Name));
        Assert.Equal(("A", "scroll", 1), (zoom.Items[0].Counter!.Name, zoom.Items[0].Counter!.CounterName, zoom.Items[0].Counter!.Value));
        Assert.Null(zoom.Items[1].Counter);
        Assert.False(zoom.Items[1].HasCounter);
    }

    [Fact]
    public void BoardVm_CardWithCounterName_ShowsCounterControls()
    {
        var board = Board(Started(Plane("Scrolls", "scroll")));

        var item = Assert.Single(board.ActiveCounters);
        Assert.Equal(("Scrolls", "scroll", 0), (item.Name, item.CounterName, item.Value));

        board.CellCommand.Execute(Coord.Origin);
        var zoomItem = Assert.Single(Assert.IsType<ZoomOverlay>(board.Overlay).Items);
        var counter = Assert.IsType<CounterPanelItem>(zoomItem.Counter);
        Assert.Equal(("Scrolls", "scroll", 0), (counter.Name, counter.CounterName, counter.Value));
    }

    [Fact]
    public void BoardVm_CardWithCounterBehaviour_ShowsCounterControls()
    {
        var board = Board(Started(Plane("Flicker", null, B("counterOnChaos", ("amount", "1")))));

        Assert.Equal(("Flicker", "counters", 0),
            (Assert.Single(board.ActiveCounters).Name, board.ActiveCounters[0].CounterName, board.ActiveCounters[0].Value));
        board.ChaosCommand.Execute(null);
        Assert.Equal(1, Assert.Single(board.ActiveCounters).Value);

        board.CellCommand.Execute(Coord.Origin);
        var zoomItem = Assert.Single(Assert.IsType<ZoomOverlay>(board.Overlay).Items);
        var counter = Assert.IsType<CounterPanelItem>(zoomItem.Counter);
        Assert.Equal(("Flicker", "counters", 1), (counter.Name, counter.CounterName, counter.Value));
    }

    [Fact]
    public void BoardVm_NonCounterCard_HasNoCounterControls()
    {
        var board = Board(Started());

        Assert.Empty(board.ActiveCounters);

        board.CellCommand.Execute(Coord.Origin);
        var zoomItem = Assert.Single(Assert.IsType<ZoomOverlay>(board.Overlay).Items);
        Assert.Null(zoomItem.Counter);
        Assert.False(zoomItem.HasCounter);
    }

    [Fact]
    public void BoardVm_NonCounterCardWithCounters_StaysVisibleAndEditable()
    {
        var card = Plane("Plain");
        var game = Started(card);
        Assert.True(game.AdjustCounter(card.Id, 2).Ok);
        var board = Board(game);

        var item = Assert.Single(board.ActiveCounters);
        Assert.Equal(("Plain", "counters", 2), (item.Name, item.CounterName, item.Value));
        item.Plus.Execute(null);
        Assert.Equal(3, Assert.Single(board.ActiveCounters).Value);

        board.CellCommand.Execute(Coord.Origin);
        var zoomItem = Assert.Single(Assert.IsType<ZoomOverlay>(board.Overlay).Items);
        var counter = Assert.IsType<CounterPanelItem>(zoomItem.Counter);
        Assert.Equal(3, counter.Value);
        Assert.True(zoomItem.HasCounter);
    }

    [Fact]
    public void BoardVm_MergedChaos_NextQueuedChoiceShownAfterChoose()
    {
        var game = MergeGame(Plane("A", null, Reveal(1)), Plane("B", null, Scry));
        var board = Board(game);
        board.PlaneswalkCommand.Execute(null);
        board.CellCommand.Execute(East);
        board.ChooseCommand.Execute("continue");

        board.ChaosCommand.Execute(null);
        Assert.IsType<RevealOverlay>(board.Overlay);
        board.ChooseCommand.Execute("done");

        var scry = Assert.IsType<ScryOverlay>(board.Overlay);
        Assert.Equal(board.Status, scry.Title);
        board.ChooseCommand.Execute("top");
        Assert.Null(board.Overlay);
    }

    [Fact]
    public void BoardVm_CounterBadge_UsesCounterName()
    {
        var game = Started(Plane("Scrolls", "scroll", B("counterOnEnter", ("amount", "3"))));
        var board = Board(game);

        var centre = Cell(board, Coord.Origin);
        Assert.Equal("3 scroll", centre.Badge);
        Assert.Null(Cell(board, East).Badge);
        var item = Assert.Single(board.ActiveCounters);
        Assert.Equal(("Scrolls", "scroll", 3), (item.Name, item.CounterName, item.Value));

        item.Minus.Execute(null);
        Assert.Equal("2 scroll", centre.Badge);
        Assert.Equal(2, board.ActiveCounters[0].Value);
        Assert.Contains("Scrolls: 2 scroll", ToastTexts(board));
    }

    [Fact]
    public void BoardVm_ChaosWithoutAutomation_ZoomsCard()
    {
        var board = Board(Started());

        board.ChaosCommand.Execute(null);

        var zoom = Assert.IsType<ZoomOverlay>(board.Overlay);
        Assert.Equal("P0", Assert.Single(zoom.Items).Name);
        Assert.Contains("Chaos on P0 — resolve its chaos ability", ToastTexts(board));
    }

    [Fact]
    public void Reminders_MustAcknowledge_QueueInOrder()
    {
        BehaviourDef Leave(string text) =>
            B("onLeaveReminder", ("message", text), ("onlyIfCounters", "false"), ("resetAfter", "false"));
        var planes = Planes(12, from: 1).Select(p => p with { CounterName = "scroll" }).ToList();
        var game = TestGames.Create([Plane("Mount", null, Leave("First"), Leave("Second")), .. planes],
            players: ["Ann", "Bob"], start: true);
        var board = Board(game);
        board.PlaneswalkCommand.Execute(null);
        board.CellCommand.Execute(East);
        var tracker = board.Tracker!;

        Assert.Equal(new PlayerMessage("First", MessageKind.MustAcknowledge), board.Modal);
        Assert.DoesNotContain("First", ToastTexts(board));
        var log = board.Toasts.Log.Select(m => m.Text).ToList();
        Assert.True(log.IndexOf("Second") < log.IndexOf("First"), "log is newest first");
        foreach (var command in new[] { board.PlaneswalkCommand, board.ChaosCommand, board.UndoCommand, board.MenuCommand })
            Assert.False(command.CanExecute(null));
        Assert.False(board.CellCommand.CanExecute(East));
        Assert.False(board.ChooseCommand.CanExecute("done"));
        Assert.Equal(BoardViewModel.AcknowledgeFirst, board.PlaneswalkDisabledReason);
        Assert.Equal(BoardViewModel.AcknowledgeFirst, board.ChaosDisabledReason);
        Assert.Equal(BoardViewModel.AcknowledgeFirst, board.UndoDisabledReason);
        Assert.True(board.AcknowledgeModalCommand.CanExecute(null));
        var counter = Assert.Single(board.ActiveCounters);
        Assert.False(counter.Plus.CanExecute(null));
        Assert.False(counter.Minus.CanExecute(null));
        Assert.Equal(BoardViewModel.AcknowledgeFirst, tracker.TurnDisabledReason);
        Assert.False(tracker.NextTurnCommand.CanExecute(null));
        Assert.False(tracker.ExtraTurnCommand.CanExecute(null));
        Assert.False(tracker.SetActiveCommand.CanExecute("Bob"));
        Assert.False(tracker.RemoveCommand.CanExecute("Bob"));
        counter.Plus.Execute(null);
        Assert.Equal(0, Assert.Single(board.ActiveCounters).Value);

        var deck = game.State.Deck.Count;
        board.ChaosCommand.Execute(null);
        Assert.Equal(deck, game.State.Deck.Count);
        Assert.Equal(new PlayerMessage(BoardViewModel.AcknowledgeFirst, MessageKind.Warning), board.Toasts.Visible.Last());

        board.AcknowledgeModalCommand.Execute(null);
        Assert.Equal("Second", board.Modal?.Text);
        Assert.False(board.ChaosCommand.CanExecute(null));

        _clock.Advance(TimeSpan.FromMilliseconds(300));
        board.AcknowledgeModalCommand.Execute(null);
        Assert.Null(board.Modal);
        Assert.True(board.ChaosCommand.CanExecute(null));
        Assert.True(board.UndoCommand.CanExecute(null));
        Assert.Null(board.ChaosDisabledReason);
        Assert.True(Assert.Single(board.ActiveCounters).Plus.CanExecute(null));
        Assert.True(tracker.NextTurnCommand.CanExecute(null));
    }

    [Fact]
    public void Reminders_IdenticalInARow_ShowHowManyAreStillWaiting()
    {
        BehaviourDef Leave() =>
            B("onLeaveReminder", ("message", "Same"), ("onlyIfCounters", "false"), ("resetAfter", "false"));
        var planes = Planes(12, from: 1).Select(p => p with { CounterName = "scroll" }).ToList();
        var game = TestGames.Create([Plane("Mount", null, Leave(), Leave()), .. planes], start: true);
        var board = Board(game);
        board.PlaneswalkCommand.Execute(null);
        board.CellCommand.Execute(East);

        Assert.Equal("Same", board.Modal?.Text);
        Assert.Equal("+1", board.ModalsWaiting);

        board.AcknowledgeModalCommand.Execute(null);
        Assert.Equal("Same", board.Modal?.Text);
        Assert.Null(board.ModalsWaiting);
    }

    [Fact]
    public void Reminders_DoubleAcknowledgeWithinGuard_IsIgnored()
    {
        BehaviourDef Leave(string text) =>
            B("onLeaveReminder", ("message", text), ("onlyIfCounters", "false"), ("resetAfter", "false"));
        var planes = Planes(12, from: 1).Select(p => p with { CounterName = "scroll" }).ToList();
        var game = TestGames.Create([Plane("Mount", null, Leave("First"), Leave("Second")), .. planes],
            players: ["Ann", "Bob"], start: true);
        var board = Board(game);
        board.PlaneswalkCommand.Execute(null);
        board.CellCommand.Execute(East);
        Assert.Equal("First", board.Modal?.Text);

        board.AcknowledgeModalCommand.Execute(null);
        Assert.Equal("Second", board.Modal?.Text);

        // A second acknowledgement inside the 300 ms guard is ignored: a double-click must not pop the next modal.
        board.AcknowledgeModalCommand.Execute(null);
        Assert.Equal("Second", board.Modal?.Text);

        _clock.Advance(TimeSpan.FromMilliseconds(299));
        board.AcknowledgeModalCommand.Execute(null);
        Assert.Equal("Second", board.Modal?.Text);

        _clock.Advance(TimeSpan.FromMilliseconds(1));
        board.AcknowledgeModalCommand.Execute(null);
        Assert.Null(board.Modal);
    }

    [Fact]
    public void Tracker_NextTurn_UpdatesActive_AndToasts()
    {
        var game = Started(Plane("P0"), players: ["Ann", "Bob"]);
        var board = Board(game);
        var tracker = board.Tracker!;
        Assert.Equal([new TrackerPlayer("Ann", true, false), new TrackerPlayer("Bob", false, false)], tracker.Players);
        Assert.Null(tracker.TurnDisabledReason);

        tracker.NextTurnCommand.Execute(null);
        Assert.Equal("Bob", tracker.Players.Single(p => p.IsActive).Name);
        Assert.Contains("Bob's turn", ToastTexts(board));
        Assert.Equal("Bob's turn — Planeswalk, roll Chaos, or Next turn (tap a card to see it larger)", board.Status);

        tracker.ExtraTurnCommand.Execute("Bob");
        Assert.True(tracker.Players.Single(p => p.Name == "Bob").TakesNextTurn);
        Assert.Contains("Bob will take an extra turn next", ToastTexts(board));
        tracker.NextTurnCommand.Execute(null);
        Assert.Equal("Bob", tracker.Players.Single(p => p.IsActive).Name);
        Assert.Contains("Bob takes an extra turn", ToastTexts(board));

        tracker.SetActiveCommand.Execute("Ann");
        Assert.Equal("Ann", tracker.Players.Single(p => p.IsActive).Name);
        tracker.RemoveCommand.Execute("Bob");
        Assert.Equal(["Ann"], tracker.Players.Select(p => p.Name));

        // Undo replaces State.Turns; the strip re-reads it.
        board.UndoCommand.Execute(null);
        Assert.Equal(["Ann", "Bob"], tracker.Players.Select(p => p.Name));

        board.PlaneswalkCommand.Execute(null);
        Assert.Equal("Finish the current step first", tracker.TurnDisabledReason);
        Assert.False(tracker.NextTurnCommand.CanExecute(null));
        tracker.NextTurnCommand.Execute(null);
        Assert.Equal(new PlayerMessage("Finish the current step first", MessageKind.Warning), board.Toasts.Visible.Last());
    }

    [Fact]
    public void Tracker_Off_TrackerNull() => Assert.Null(Board(Started()).Tracker);

    [Fact]
    public void Zoom_CardDetails_OpensScryfallSearch()
    {
        var game = Started(Plane("Big Plane", "scroll") with { ScryfallId = "abc" });
        var board = Board(game);

        board.CellCommand.Execute(Coord.Origin);

        var zoom = Assert.IsType<ZoomOverlay>(board.Overlay);
        var item = Assert.Single(zoom.Items);
        Assert.Equal("img:t:Big Plane", item.Image);
        Assert.True(item.HasCardDetails);
        item.CardDetailsCommand!.Execute(null);
        Assert.Equal("https://scryfall.com/search?q=%21%22Big%20Plane%22", Assert.Single(_links.Opened).OriginalString);

        // Counters are editable from the zoom; it stays open with the new value.
        Assert.IsType<CounterPanelItem>(item.Counter).Plus.Execute(null);
        zoom = Assert.IsType<ZoomOverlay>(board.Overlay);
        Assert.Equal(1, zoom.Items[0].Counter!.Value);
        Assert.Equal("1 scroll", Cell(board, Coord.Origin).Badge);

        var close = Assert.Single(zoom.Buttons);
        Assert.Equal("Close", close.Label);
        close.Command.Execute(close.Parameter);
        Assert.Null(board.Overlay);
    }

    [Fact]
    public void Zoom_NoScryfallId_NoDetailsButton()
    {
        var game = Started();
        var board = Board(game);

        board.CellCommand.Execute(East);

        var item = Assert.Single(Assert.IsType<ZoomOverlay>(board.Overlay).Items);
        Assert.Equal("P3", item.Name);
        Assert.False(item.HasCardDetails);
        Assert.Null(item.CardDetailsCommand);
        Assert.Null(item.Counter);
        Assert.False(item.HasCounter);
        Assert.Equal(0, game.State.GetCounters(Cell(board, East).Cards[0]));

        board.CellCommand.Execute(new Coord(3, 0)); // empty cell while zoomed: nothing changes
        Assert.IsType<ZoomOverlay>(board.Overlay);
    }

    [Fact]
    public void Menu_AsksConfirmation_ThenGoesBack()
    {
        var board = Board(Started());

        board.MenuCommand.Execute(null);
        var confirm = Assert.IsType<ConfirmOverlay>(board.Overlay);
        Assert.Equal("Leave this game? It can't be resumed.", confirm.Title);
        Assert.Equal(["Leave", "Stay"], confirm.Buttons.Select(b => b.Label));

        confirm.Buttons[1].Command.Execute(confirm.Buttons[1].Parameter);
        Assert.Null(board.Overlay);
        Assert.Equal(0, _backToMenu);

        board.MenuCommand.Execute(null);
        confirm = Assert.IsType<ConfirmOverlay>(board.Overlay);
        confirm.Buttons[0].Command.Execute(confirm.Buttons[0].Parameter);
        Assert.Equal(1, _backToMenu);
    }

    [Fact]
    public void Menu_DuringPendingChoice_StayRestoresChoice()
    {
        var board = Board(Started(Plane("Pools", null, Reveal(1))));
        board.ChaosCommand.Execute(null);

        board.MenuCommand.Execute(null);
        Assert.IsType<ConfirmOverlay>(board.Overlay);
        board.Overlay!.Buttons[1].Command.Execute(null);

        Assert.IsType<RevealOverlay>(board.Overlay);
    }

    [Fact]
    public void BoardVm_PersistentPhenomena_FromState()
    {
        var fog = Phen("Fog", B("persistUntilPlaneswalk"));
        var settings = new GameSettings { PhenomenonMode = PhenomenonMode.Classic, PhenomenonWalkChance = 100, PhenomenonHellrideChance = 0 };
        var board = Board(TestGames.Create([.. Planes(12), fog], settings, start: true));
        Assert.Empty(board.PersistentPhenomena);

        board.PlaneswalkCommand.Execute(null);
        board.CellCommand.Execute(East);
        var ack = Assert.IsType<AcknowledgeOverlay>(board.Overlay);
        Assert.Equal("Phenomenon: Fog — resolve it, then tap Continue", ack.Title);
        board.ChooseCommand.Execute("continue");

        Assert.Equal("Fog", Assert.Single(board.PersistentPhenomena).Name);
    }

    [Fact]
    public void BoardVm_PendingOverlays_OfferUndo_ConfirmAndZoomDoNot()
    {
        static OverlayButton? UndoOn(OverlayViewModel? o) => o!.Buttons.SingleOrDefault(b => b.Label == "Undo");

        var fog = Phen("Fog", B("persistUntilPlaneswalk"));
        var settings = new GameSettings { PhenomenonMode = PhenomenonMode.Classic, PhenomenonWalkChance = 100, PhenomenonHellrideChance = 0 };
        var game = TestGames.Create([.. Planes(12), fog], settings, start: true);
        var board = Board(game);
        board.PlaneswalkCommand.Execute(null);
        board.CellCommand.Execute(East);
        var undo = UndoOn(Assert.IsType<AcknowledgeOverlay>(board.Overlay));
        Assert.Same(board.UndoCommand, undo!.Command);
        undo.Command.Execute(undo.Parameter);
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending); // back to before the walk: choosing its target
        Assert.Null(board.Overlay);
        Assert.Equal("P0", Assert.Single(game.State.Map[Coord.Origin]).Name);

        var reveal = Board(Started(Plane("Pools", null, Reveal(1))));
        reveal.ChaosCommand.Execute(null);
        Assert.Same(reveal.UndoCommand, UndoOn(Assert.IsType<RevealOverlay>(reveal.Overlay))!.Command);

        var scry = Board(Started(Plane("Lens", null, Scry)));
        scry.ChaosCommand.Execute(null);
        Assert.Same(scry.UndoCommand, UndoOn(Assert.IsType<ScryOverlay>(scry.Overlay))!.Command);

        var plain = Board(Started());
        plain.CellCommand.Execute(East);
        Assert.Null(UndoOn(Assert.IsType<ZoomOverlay>(plain.Overlay)));
        plain.EscapeCommand.Execute(null);
        plain.MenuCommand.Execute(null);
        Assert.Null(UndoOn(Assert.IsType<ConfirmOverlay>(plain.Overlay)));
    }

    [Fact]
    public void BoardVm_CardDetails_LaunchFails_ShowsWarningToast()
    {
        var board = Board(Started(Plane("Big Plane") with { ScryfallId = "abc" }));
        board.CellCommand.Execute(Coord.Origin);
        _links.Succeeds = false;

        Assert.Single(Assert.IsType<ZoomOverlay>(board.Overlay).Items).CardDetailsCommand!.Execute(null);

        Assert.Single(_links.Opened);
        Assert.Equal(new PlayerMessage("Couldn't open Big Plane on Scryfall", MessageKind.Warning), board.Toasts.Visible.Last());
    }

    [Fact]
    public void BoardVm_UndoAfterChoice_RestoresPendingOverlay()
    {
        var game = Started(Plane("Pools", null, Reveal(2)));
        var board = Board(game);
        board.ChaosCommand.Execute(null);
        board.ChooseCommand.Execute("done");
        Assert.Null(board.Overlay);

        board.UndoCommand.Execute(null);

        Assert.IsType<RevealResolve>(game.State.Pending);
        var overlay = Assert.IsType<RevealOverlay>(board.Overlay);
        Assert.Equal(["P5", "P6"], overlay.Cards.Select(c => c.Name));
        Assert.Equal(board.Status, overlay.Title);
        Assert.Contains("Undid: Choice", ToastTexts(board));
    }

    [Fact]
    public void BoardVm_InitialEvents_ShownLikeActionEvents()
    {
        var game = TestGames.Create([Plane("Scrolls", "scroll", B("counterOnEnter", ("amount", "3"))), .. Planes(8, from: 1)]);
        var start = game.Start();
        var mustRead = new Core.Events.Reminder(Plane("Scrolls"), "Read this first", true);

        var board = new BoardViewModel(game, new FakeImages(), _clock, _links, () => _backToMenu++, [.. start.Events, mustRead]);

        Assert.Contains("Scrolls: 3 scroll", board.Toasts.Log.Select(m => m.Text));
        Assert.Contains("P4 revealed", ToastTexts(board)); // the newest Start events are on screen
        Assert.Equal(new PlayerMessage("Read this first", MessageKind.MustAcknowledge), board.Modal);
        Assert.False(board.ChaosCommand.CanExecute(null));
        board.AcknowledgeModalCommand.Execute(null);
        Assert.Null(board.Modal);
        Assert.True(board.ChaosCommand.CanExecute(null));
    }

    [Fact]
    public void BoardVm_ModalGatesZoomCommands()
    {
        var game = TestGames.Create([Plane("Big") with { ScryfallId = "abc" }, .. Planes(8, from: 1)]);
        var start = game.Start();
        var origin = game.State.Map[Coord.Origin][0];
        var board = new BoardViewModel(game, new FakeImages(), _clock, _links, () => _backToMenu++,
            [.. start.Events, new Core.Events.ChaosRolled(origin, false), new Core.Events.Reminder(origin, "Wait", true)]);

        var zoom = Assert.IsType<ZoomOverlay>(board.Overlay);
        var close = Assert.Single(zoom.Buttons);
        var item = Assert.Single(zoom.Items);
        Assert.False(close.Command.CanExecute(close.Parameter));
        Assert.False(item.CardDetailsCommand!.CanExecute(null));
        close.Command.Execute(close.Parameter);
        item.CardDetailsCommand.Execute(null);
        Assert.IsType<ZoomOverlay>(board.Overlay);
        Assert.Empty(_links.Opened);

        board.AcknowledgeModalCommand.Execute(null);
        zoom = Assert.IsType<ZoomOverlay>(board.Overlay);
        Assert.True(zoom.Buttons[0].Command.CanExecute(null));
        Assert.True(zoom.Items[0].CardDetailsCommand!.CanExecute(null));
    }

    [Fact]
    public void BoardVm_LeaveConfirmation_DisablesEverythingButLeaveAndStay()
    {
        var game = Started(Plane("P0", "scroll"), players: ["Ann", "Bob"]);
        var board = Board(game);
        board.PlaneswalkCommand.Execute(null); // something to undo: choosing a walk target
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
        board.PlaneswalkCommand.Execute(null); // cancel it
        Assert.Null(game.State.Pending);
        var deck = game.State.Deck.Count;

        board.MenuCommand.Execute(null);

        var confirm = Assert.IsType<ConfirmOverlay>(board.Overlay);
        foreach (var command in new[] { board.PlaneswalkCommand, board.ChaosCommand, board.UndoCommand, board.MenuCommand })
            Assert.False(command.CanExecute(null));
        Assert.False(board.CellCommand.CanExecute(East));
        Assert.False(board.ChooseCommand.CanExecute("done"));
        Assert.Equal(BoardViewModel.AnswerFirst, board.PlaneswalkDisabledReason);
        Assert.Equal(BoardViewModel.AnswerFirst, board.ChaosDisabledReason);
        Assert.Equal(BoardViewModel.AnswerFirst, board.UndoDisabledReason);
        Assert.False(board.ActiveCounters[0].Plus.CanExecute(null));
        Assert.Equal(BoardViewModel.AnswerFirst, board.Tracker!.TurnDisabledReason);
        Assert.False(board.Tracker.NextTurnCommand.CanExecute(null));
        Assert.All(confirm.Buttons, b => Assert.True(b.Command.CanExecute(b.Parameter)));

        board.ChaosCommand.Execute(null);
        board.ActiveCounters[0].Plus.Execute(null);
        Assert.Equal(deck, game.State.Deck.Count);
        Assert.Equal(0, game.State.GetCounters(Cell(board, Coord.Origin).Cards[0]));
        Assert.Equal(new PlayerMessage(BoardViewModel.AnswerFirst, MessageKind.Warning), board.Toasts.Visible.Last());
        Assert.Same(confirm, board.Overlay);

        confirm.Buttons[1].Command.Execute(null);
        Assert.Null(board.Overlay);
        Assert.True(board.ChaosCommand.CanExecute(null));
        Assert.True(board.UndoCommand.CanExecute(null));
        Assert.True(board.Tracker.NextTurnCommand.CanExecute(null));
        Assert.Null(board.PlaneswalkDisabledReason);
    }

    [Fact]
    public void BoardVm_Escape_ClosesZoom_CancelsWalk_Stays()
    {
        var game = Started();
        var board = Board(game);

        board.CellCommand.Execute(East);
        Assert.IsType<ZoomOverlay>(board.Overlay);
        board.EscapeCommand.Execute(null);
        Assert.Null(board.Overlay);

        board.PlaneswalkCommand.Execute(null);
        Assert.True(board.IsChoosingWalkTarget);
        board.EscapeCommand.Execute(null);
        Assert.Null(game.State.Pending);
        Assert.False(board.IsChoosingWalkTarget);

        board.MenuCommand.Execute(null);
        board.EscapeCommand.Execute(null);
        Assert.Null(board.Overlay);
        Assert.Equal(0, _backToMenu);

        board.EscapeCommand.Execute(null); // nothing open: no-op
        Assert.Null(board.Overlay);
    }

    [Fact]
    public void BoardVm_ChoosingWalk_DimsNonTargets()
    {
        var board = Board(Started());
        Assert.DoesNotContain(board.Cells, c => c.IsDimmed);

        board.PlaneswalkCommand.Execute(null);

        Assert.All(board.Cells, c => Assert.Equal(!(c.IsTarget || c.IsHellrideTarget), c.IsDimmed));
        Assert.True(Cell(board, Coord.Origin).IsDimmed);

        board.PlaneswalkCommand.Execute(null);
        Assert.DoesNotContain(board.Cells, c => c.IsDimmed);
    }

    [Fact]
    public void BoardVm_Tiles_CarryNameAndPlaceholderFlag()
    {
        var game = Started(Plane("Pools", null, Reveal(1)));
        var board = new BoardViewModel(game, new FakeImages("t:P3"), _clock, _links, () => _backToMenu++);

        var east = Assert.Single(Cell(board, East).Tiles);
        Assert.Equal(("P3", "img:t:P3", true), (east.Name, east.Image, east.IsPlaceholder));
        var centre = Assert.Single(Cell(board, Coord.Origin).Tiles);
        Assert.False(centre.IsPlaceholder);
        Assert.Empty(Cell(board, new Coord(3, 0)).Tiles);

        board.CellCommand.Execute(East);
        Assert.True(Assert.Single(Assert.IsType<ZoomOverlay>(board.Overlay).Items).IsPlaceholder);
    }

    [Fact]
    public void BoardVm_MergedPlanes_ManualChaosZoomsAfterPendingChoiceResolves()
    {
        var game = MergeGame(Plane("A"), Plane("B", null, Scry));
        var board = Board(game);
        board.PlaneswalkCommand.Execute(null);
        board.CellCommand.Execute(East);
        Assert.IsType<AcknowledgeOverlay>(board.Overlay);
        board.ChooseCommand.Execute("continue");

        board.ChaosCommand.Execute(null);

        Assert.IsType<ScryOverlay>(board.Overlay);
        board.ChooseCommand.Execute("top");

        var zoom = Assert.IsType<ZoomOverlay>(board.Overlay);
        Assert.Equal(["A"], zoom.Items.Select(i => i.Name));

        board.EscapeCommand.Execute(null);
        Assert.Null(board.Overlay);
    }

    [Fact]
    public async Task BoardVm_CardDetailsCompletesAfterDispose_DoesNotToastOrScheduleTimer()
    {
        var links = new DeferredLinks();
        var game = Started(Plane("Big Plane") with { ScryfallId = "abc" });
        var board = new BoardViewModel(game, new FakeImages(), _clock, links, () => _backToMenu++);
        board.CellCommand.Execute(Coord.Origin);
        var details = Assert.Single(Assert.IsType<ZoomOverlay>(board.Overlay).Items).CardDetailsCommand!;
        details.Execute(null);
        var logCount = board.Toasts.Log.Count;

        board.Dispose();
        links.Complete(false);
        await Task.Yield();

        Assert.Equal(logCount, board.Toasts.Log.Count);
        Assert.Empty(board.Toasts.Visible);
        Assert.Equal(0, _clock.PendingCount);

        board.ShowReason("late warning");
        Assert.Equal(logCount, board.Toasts.Log.Count);
        Assert.Equal(0, _clock.PendingCount);
    }

    [Fact]
    public void BoardVm_KeyboardTarget_ClearedAfterWalk()
    {
        var game = Started();
        var board = Board(game);
        board.PlaneswalkCommand.Execute(null);
        board.SelectKeyboardTarget(1, 0);
        var selected = Assert.IsType<Coord>(board.KeyboardTarget);
        Assert.True(Cell(board, selected).IsKeyboardTarget);
        Assert.Single(board.Cells, c => c.IsKeyboardTarget);

        board.WalkKeyboardTarget();

        Assert.Null(game.State.Pending);
        Assert.Null(board.KeyboardTarget);
        Assert.DoesNotContain(board.Cells, c => c.IsKeyboardTarget);
    }

    [Fact]
    public void BoardVm_KeyboardTarget_ClearedAfterCancel()
    {
        var game = Started();
        var board = Board(game);
        board.PlaneswalkCommand.Execute(null);
        board.SelectKeyboardTarget(0, 1);
        Assert.Contains(board.Cells, c => c.IsKeyboardTarget);

        board.PlaneswalkCommand.Execute(null); // cancel choosing

        Assert.Null(game.State.Pending);
        Assert.Null(board.KeyboardTarget);
        Assert.DoesNotContain(board.Cells, c => c.IsKeyboardTarget);
    }

    [Fact]
    public void BoardVm_KeyboardTarget_ClearedAfterUndoWhileChoosing()
    {
        var game = Started();
        var board = Board(game);
        board.PlaneswalkCommand.Execute(null);
        board.SelectKeyboardTarget(1, 0);
        Assert.Contains(board.Cells, c => c.IsKeyboardTarget);

        board.UndoCommand.Execute(null); // undo BeginWalk while choosing a target

        Assert.Null(game.State.Pending);
        Assert.Null(board.KeyboardTarget);
        Assert.DoesNotContain(board.Cells, c => c.IsKeyboardTarget);
    }

    [Fact]
    public void Reminders_FreshModalWithinGuard_AfterQueueEmpties_IsAcknowledged()
    {
        BehaviourDef Leave(string text) =>
            B("onLeaveReminder", ("message", text), ("onlyIfCounters", "false"), ("resetAfter", "false"));
        var planes = Planes(12, from: 1).Select(p => p with { CounterName = "scroll" }).ToList();
        var game = TestGames.Create([Plane("Mount", null, Leave("Fresh")), .. planes],
            players: ["Ann", "Bob"], start: true);
        var board = new BoardViewModel(game, new FakeImages(), _clock, _links, () => _backToMenu++,
            [new Core.Events.Reminder(Plane("Mount"), "Initial", true)]);
        Assert.Equal("Initial", board.Modal?.Text);

        board.AcknowledgeModalCommand.Execute(null);
        Assert.Null(board.Modal);
        _clock.Advance(TimeSpan.FromMilliseconds(50));

        board.PlaneswalkCommand.Execute(null);
        board.CellCommand.Execute(East);
        Assert.Equal("Fresh", board.Modal?.Text);

        // Fresh modal within 300 ms of the previous acknowledgement: the guard was reset when the queue emptied.
        board.AcknowledgeModalCommand.Execute(null);
        Assert.Null(board.Modal);
    }

    [Fact]
    public void Reminders_AfterWallClockMovesBackwards_MonotonicGuardStillExpires()
    {
        BehaviourDef Leave(string text) =>
            B("onLeaveReminder", ("message", text), ("onlyIfCounters", "false"), ("resetAfter", "false"));
        var planes = Planes(12, from: 1).Select(p => p with { CounterName = "scroll" }).ToList();
        var game = TestGames.Create([Plane("Mount", null, Leave("First"), Leave("Second")), .. planes],
            players: ["Ann", "Bob"], start: true);
        var board = Board(game);
        board.PlaneswalkCommand.Execute(null);
        board.CellCommand.Execute(East);
        Assert.Equal("First", board.Modal?.Text);

        board.AcknowledgeModalCommand.Execute(null);
        Assert.Equal("Second", board.Modal?.Text);

        _clock.JumpWall(TimeSpan.FromHours(-1)); // wall clock goes backwards; monotonic time keeps going
        _clock.Advance(TimeSpan.FromMilliseconds(299));
        board.AcknowledgeModalCommand.Execute(null);
        Assert.Equal("Second", board.Modal?.Text);

        _clock.Advance(TimeSpan.FromMilliseconds(1));
        board.AcknowledgeModalCommand.Execute(null);
        Assert.Null(board.Modal);
    }

    [Fact]
    public void Reminders_AfterMonotonicClockRollsBack_GuardDoesNotStick()
    {
        BehaviourDef Leave(string text) =>
            B("onLeaveReminder", ("message", text), ("onlyIfCounters", "false"), ("resetAfter", "false"));
        var planes = Planes(12, from: 1).Select(p => p with { CounterName = "scroll" }).ToList();
        var game = TestGames.Create([Plane("Mount", null, Leave("First"), Leave("Second")), .. planes],
            players: ["Ann", "Bob"], start: true);
        var board = Board(game);
        board.PlaneswalkCommand.Execute(null);
        board.CellCommand.Execute(East);
        board.AcknowledgeModalCommand.Execute(null);
        Assert.Equal("Second", board.Modal?.Text);

        _clock.Advance(TimeSpan.FromMilliseconds(-500));

        board.AcknowledgeModalCommand.Execute(null);
        Assert.Null(board.Modal);
    }

    [Fact]
    public void BoardVm_CardDetails_Throws_ShowsWarningToast()
    {
        var links = new ThrowingLinks();
        var game = Started(Plane("Big Plane") with { ScryfallId = "abc" });
        var board = new BoardViewModel(game, new FakeImages(), _clock, links, () => _backToMenu++);
        board.CellCommand.Execute(Coord.Origin);
        var details = Assert.Single(Assert.IsType<ZoomOverlay>(board.Overlay).Items).CardDetailsCommand!;

        details.Execute(null);

        Assert.Single(links.Calls);
        Assert.Equal(new PlayerMessage("Couldn't open Big Plane on Scryfall", MessageKind.Warning), board.Toasts.Visible.Last());
    }

    [Fact]
    public void BoardVm_WhitespaceCounterName_UsesDefaultCountersLabel()
    {
        var card = Plane("Whitespace", "   ");
        var game = Started(card);
        Assert.True(game.AdjustCounter(card.Id, 2).Ok);
        var board = Board(game);

        var item = Assert.Single(board.ActiveCounters);

        Assert.Equal(("Whitespace", "counters", 2), (item.Name, item.CounterName, item.Value));
        Assert.Equal("2 counters", Cell(board, Coord.Origin).Badge);
        board.CellCommand.Execute(Coord.Origin);
        var zoomCounter = Assert.IsType<ZoomOverlay>(board.Overlay).Items.Single().Counter!;
        Assert.Equal("counters", zoomCounter.CounterName);
    }

    [Fact]
    public void BoardVm_ReleaseUnusedImages_KeepsVisibleAndOverlayCards_ThenReleasesClosedOverlay()
    {
        var images = new FakeImages();
        var game = Started(Plane("Pools", null, Reveal(2)));
        var board = new BoardViewModel(game, images, _clock, _links, () => _backToMenu++);

        Assert.True(images.LastKeepSet!.SetEquals(["t:Pools", "t:P1", "t:P2", "t:P3", "t:P4"]));

        board.ChaosCommand.Execute(null);
        Assert.IsType<RevealOverlay>(board.Overlay);
        var withOverlay = images.LastKeepSet!;
        Assert.Contains("t:Pools", withOverlay);
        Assert.Contains("t:P5", withOverlay); // overlay cards are kept too
        Assert.Contains("t:P6", withOverlay);
        Assert.All(game.State.Map.Values.SelectMany(l => l), c => Assert.Contains(c.Id, withOverlay));

        board.ChooseCommand.Execute("done");
        Assert.Null(board.Overlay);
        Assert.DoesNotContain("t:P5", images.LastKeepSet!);
        Assert.DoesNotContain("t:P6", images.LastKeepSet!);
        Assert.Contains("t:Pools", images.LastKeepSet!);

        board.CellCommand.Execute(Coord.Origin);
        Assert.IsType<ZoomOverlay>(board.Overlay);
        Assert.Contains("t:Pools", images.LastKeepSet!);
    }

    [Fact]
    public void BoardVm_ToggleLog_AndShowReason()
    {
        var board = Board(Started());
        Assert.False(board.IsLogOpen);
        board.ToggleLogCommand.Execute(null);
        Assert.True(board.IsLogOpen);
        board.ToggleLogCommand.Execute(null);
        Assert.False(board.IsLogOpen);

        board.ShowReason("Nothing to undo");
        Assert.Equal(new PlayerMessage("Nothing to undo", MessageKind.Warning), board.Toasts.Visible.Last());
    }

    private sealed class DeferredLinks : ILinkOpener
    {
        private readonly TaskCompletionSource<bool> _open = new();

        public Task<bool> OpenAsync(Uri uri) => _open.Task;
        public Task<bool> OpenFolderAsync(string path) => Task.FromResult(true);
        public void Complete(bool opened) => _open.TrySetResult(opened);
    }

    private sealed class ThrowingLinks : ILinkOpener
    {
        public List<Uri> Calls { get; } = [];

        public Task<bool> OpenAsync(Uri uri)
        {
            Calls.Add(uri);
            throw new InvalidOperationException("browser unavailable");
        }

        public Task<bool> OpenFolderAsync(string path) => Task.FromResult(true);
    }
}
