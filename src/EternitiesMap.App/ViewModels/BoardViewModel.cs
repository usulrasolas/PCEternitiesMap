using System.Globalization;
using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EternitiesMap.App.Presentation;
using EternitiesMap.App.Services;
using EternitiesMap.Core;
using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Geometry;
using EternitiesMap.Core.State;

namespace EternitiesMap.App.ViewModels;

/// <summary>
/// The game board (spec §7, §12). Every change goes through a <see cref="Game"/> action in <see cref="Run"/>:
/// a refusal becomes a Warning toast, events become toasts (must-acknowledge ones queue as <see cref="Modal"/>),
/// then everything shown is re-read from <c>Game.State</c> — never assume Pending is null after an action
/// (merged planes queue their chaos abilities, so a Choose may set the next Pending at once).
/// While a must-acknowledge message or the leave confirmation is open (<see cref="BlockReason"/>), every other
/// command is disabled and refuses with that reason.
/// </summary>
public sealed partial class BoardViewModel : ViewModelBase, IDisposable
{
    public static string AcknowledgeFirst => Strings.Board_AcknowledgeFirst;
    public static string AnswerFirst => Strings.Board_AnswerFirst;
    public static string LeaveQuestion => Strings.Board_LeaveQuestion;

    private static readonly TimeSpan AcknowledgeGuard = TimeSpan.FromMilliseconds(300);

    private readonly Game _game;
    private readonly IImageSource _images;
    private readonly IClock _clock;
    private readonly ILinkOpener _links;
    private readonly Queue<PlayerMessage> _modals = new();
    private readonly IRelayCommand _leaveCommand;
    private readonly IRelayCommand _stayCommand;
    private readonly IRelayCommand _closeZoomCommand;
    private TimeSpan? _lastAckMonotonic;

    /// <summary>Ids of the zoomed cards; null when nothing is zoomed.</summary>
    private IReadOnlyList<string>? _zoomed;

    /// <summary>Manual chaos cards waiting for an open pending choice to resolve before they are zoomed.</summary>
    private readonly List<string> _deferredZoom = [];
    private bool _confirmingLeave;
    private bool _disposed;
    private readonly HashSet<string> _undescribed = [];

    /// <param name="initialEvents">The events of <c>Game.Start()</c>, shown like an action's events.</param>
    /// <param name="movingStars">The sky drifts with pan, zoom and planeswalks.</param>
    /// <param name="twinklingStars">Stars twinkle; ignored while <paramref name="movingStars"/> is off (then nothing in the sky moves).</param>
    public BoardViewModel(Game game, IImageSource images, IClock clock, ILinkOpener links, Action backToMenu,
        IReadOnlyList<GameEvent>? initialEvents = null, bool movingStars = true, bool twinklingStars = false)
    {
        MovingStars = movingStars;
        TwinklingStars = movingStars && twinklingStars;
        _game = game;
        _images = images;
        _clock = clock;
        _links = links;
        Toasts = new ToastsViewModel(clock);
        Cells = Coord.Visible.Select(c => new CellViewModel(c)).ToList();

        PlaneswalkCommand = new RelayCommand(Planeswalk, () => PlaneswalkDisabledReason is null);
        ChaosCommand = new RelayCommand(() => Run(game.RollChaos), () => ChaosDisabledReason is null);
        UndoCommand = new RelayCommand(() => Run(game.Undo), () => UndoDisabledReason is null);
        MenuCommand = new RelayCommand(AskLeave, NotBlocked);
        CellCommand = new RelayCommand<Coord>(TapCell, _ => NotBlocked());
        ChooseCommand = new RelayCommand<string>(id => Run(() => game.Choose(id ?? "")), _ => NotBlocked());
        AcknowledgeModalCommand = new RelayCommand(Acknowledge, () => Modal is not null);
        ToggleLogCommand = new RelayCommand(() => IsLogOpen = !IsLogOpen);
        EscapeCommand = new RelayCommand(Escape);
        _leaveCommand = new RelayCommand(() => { if (NoModal()) backToMenu(); }, NoModal);
        _stayCommand = new RelayCommand(() => { if (NoModal()) SetConfirming(false); }, NoModal);
        _closeZoomCommand = new RelayCommand(() => { if (NotBlocked()) Zoom(null); }, NotBlocked);

        if (game.State.Turns is not null) Tracker = new TrackerViewModel(game, action => Run(action, "a turn action"), () => BlockReason);
        if (initialEvents is not null) Show(initialEvents);
        Refresh();
        _images.ImageChanged += OnImageChanged;
    }

    public bool MovingStars { get; }
    public bool TwinklingStars { get; }

    /// <summary>Raised for each completed planeswalk with the step taken (not for undo).</summary>
    public event Action<Coord>? Walked;

    /// <summary>Stops listening for image changes and cancels the toast timers (the image source outlives the board).</summary>
    public void Dispose()
    {
        _disposed = true;
        _images.ImageChanged -= OnImageChanged;
        Toasts.Dispose();
    }

    /// <summary>A card's image changed (e.g. its Scryfall image arrived): only the cells and overlay showing it are rebuilt.</summary>
    private void OnImageChanged(string cardId)
    {
        foreach (var cell in Cells)
            if (cell.Cards.Any(c => c.Id == cardId)) SetImages(cell);

        if (Overlay is { } overlay
            && (overlay.Cards.Any(c => c.Card.Id == cardId) || overlay.Items.Any(i => i.Card.Id == cardId)))
            Overlay = BuildOverlay(_game.State);
    }

    private void SetImages(CellViewModel cell)
    {
        var images = cell.Cards.Select(_images.Get).ToList();
        cell.Images = images;
        cell.Tiles = cell.Cards.Select((c, i) =>
            new CardTile(c, images[i], _images.IsPlaceholder(images[i])) { StandIn = StandIns.For(_game, c) }).ToList();
    }

    /// <summary>The 25 visible cells in <see cref="Coord.Visible"/> order; updated in place after each action.</summary>
    public IReadOnlyList<CellViewModel> Cells { get; }

    public ToastsViewModel Toasts { get; }

    /// <summary>Null when the game is played without turn tracking.</summary>
    public TrackerViewModel? Tracker { get; }

    [ObservableProperty] private string _status = "";

    /// <summary>A pending choice, a zoomed card or the leave confirmation; null when the board is free.</summary>
    [ObservableProperty] private OverlayViewModel? _overlay;

    /// <summary>The front of the must-acknowledge queue; while set, every other command is disabled.</summary>
    [ObservableProperty] private PlayerMessage? _modal;

    /// <summary>
    /// "+2" while two more reminders wait behind <see cref="Modal"/>, else null. Without it, acknowledging one of two
    /// identical reminders changes nothing on screen. Digits only, so there is nothing to translate.
    /// </summary>
    [ObservableProperty] private string? _modalsWaiting;

    [ObservableProperty] private IReadOnlyList<CardDef> _persistentPhenomena = [];

    /// <summary>The latest events and refusals, newest first, in the report's own words (never translated).</summary>
    // Replaced whole, never changed in place: a crash on another thread may be reading it for its report.
    private string[] _recent = [];

    private void Record(string line) => _recent = [line, .. _recent.Take(29)];

    /// <summary>The game's state for a crash report: planes, map, deck, pending step, players and the latest events.</summary>
    public string Describe()
    {
        var state = _game.State;
        static string Names(IEnumerable<CardDef> cards) => string.Join(", ", cards.Select(c => $"{c.Name} [{c.Id}]"));
        var lines = new List<string>
        {
            $"Active: {Names(state.Active)}",
            $"Map: {state.Map.Count} cells: " + string.Join("; ", state.Map.OrderBy(kv => kv.Key.Y).ThenBy(kv => kv.Key.X)
                .Select(kv => $"({kv.Key.X},{kv.Key.Y}) {string.Join(" + ", kv.Value.Select(c => c.Id))}")),
            $"Deck: {state.Deck.Count} cards; phenomenon pool: {state.PhenomenonPool.Count}; persistent phenomena: {Names(state.PersistentPhenomena)}",
            $"Pending: {state.Pending?.GetType().Name ?? "none"}; overlay: {Overlay?.GetType().Name ?? "none"}; undo: {(_game.UndoBlockedReason is null ? "available" : "none")}",
        };
        if (_game.Quarantined.Count > 0) lines.Add($"Switched off after failing: {Names(_game.Quarantined)}");
        if (state.Turns is { } turns) lines.Add($"Players: {string.Join(", ", turns.Players)}; active: {turns.Active}");
        lines.Add("Recent events (newest first):");
        lines.AddRange(_recent.Select(line => "  " + line));
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>Cards still in the planar deck ("Deck: 12 cards" / "Deck: empty").</summary>
    [ObservableProperty] private string _cardsLeft = "";

    /// <summary>One item per active card (two when planes are merged).</summary>
    [ObservableProperty] private IReadOnlyList<CounterPanelItem> _activeCounters = [];

    /// <summary>"Planeswalk", or "Cancel" while a planeswalk target is being chosen.</summary>
    [ObservableProperty] private string _planeswalkLabel = Strings.Board_Planeswalk;

    [ObservableProperty] private string? _planeswalkDisabledReason;
    [ObservableProperty] private string? _chaosDisabledReason;
    [ObservableProperty] private string? _undoDisabledReason;

    public IRelayCommand PlaneswalkCommand { get; }
    public IRelayCommand ChaosCommand { get; }
    public IRelayCommand UndoCommand { get; }
    public IRelayCommand MenuCommand { get; }
    public IRelayCommand<Coord> CellCommand { get; }
    public IRelayCommand<string> ChooseCommand { get; }
    public IRelayCommand AcknowledgeModalCommand { get; }

    /// <summary>Opens/closes the log drawer (viewing the log is never blocked).</summary>
    public IRelayCommand ToggleLogCommand { get; }

    /// <summary>Esc: closes a zoom, cancels choosing a walk target, or answers "Stay"; otherwise nothing.</summary>
    public IRelayCommand EscapeCommand { get; }

    /// <summary>True while a planeswalk target is being chosen (status line shows Cancel; non-targets dim).</summary>
    [ObservableProperty] private bool _isChoosingWalkTarget;

    /// <summary>The walk target highlighted for keyboard/remote use; null until an arrow key selects one.</summary>
    [ObservableProperty] private Coord? _keyboardTarget;

    /// <summary>Selects the next legal walk target in the pressed direction (falling back to cycling all).</summary>
    public void SelectKeyboardTarget(int dx, int dy)
    {
        if (_game.State.Pending is not ChoosingWalkTarget walk) return;
        var all = walk.Targets.Concat(walk.HellrideTargets).ToList();
        if (all.Count == 0) return;
        var directional = all.Where(c => dx * c.X + dy * c.Y > 0)
            .OrderByDescending(c => dx * c.X + dy * c.Y).ThenBy(c => c.Distance).ThenBy(c => c.X).ThenBy(c => c.Y).ToList();
        var pool = directional.Count > 0 ? directional : all;
        var index = KeyboardTarget is { } current ? pool.IndexOf(current) : -1;
        KeyboardTarget = pool[(index + 1) % pool.Count];
        Refresh();
    }

    /// <summary>Walks to the arrow-key selected target (no-op until one is selected).</summary>
    public void WalkKeyboardTarget()
    {
        if (KeyboardTarget is { } target && _game.State.Pending is ChoosingWalkTarget) Run(() => _game.WalkTo(target));
    }

    [ObservableProperty] private bool _isLogOpen;

    /// <summary>Shows why a control is disabled (a tap on a disabled control on a touch screen).</summary>
    public void ShowReason(string reason)
    {
        if (_disposed) return;
        Toasts.Add(new PlayerMessage(reason, MessageKind.Warning));
    }

    /// <summary>Why every board action is disabled right now (a message to acknowledge, or the leave question); null when free.</summary>
    private string? BlockReason => Modal is not null ? AcknowledgeFirst : _confirmingLeave ? AnswerFirst : null;
    private bool NoModal() => Modal is null;
    private bool NotBlocked() => BlockReason is null;

    /// <summary>Runs a game action and shows its outcome; refused while <see cref="BlockReason"/> is set.</summary>
    /// <param name="what">The call's source text, filled in by the compiler: names a refused action in the report.</param>
    private void Run(Func<ActionResult> action, [CallerArgumentExpression(nameof(action))] string what = "")
    {
        if (BlockReason is { } blocked)
        {
            ShowReason(blocked);
            return;
        }
        // Until the engine returns, a throw means the action never happened (the engine puts its state back): that is
        // "Multiverse Degradation Detected", and the game is intact. After that the engine has already changed, so a
        // throw while announcing or drawing it is "Something Has Gone Wrong".
        var acted = false;
        try
        {
            var result = action();
            acted = true;
            if (!result.Ok) Record($"refused: {what}");
            if (!result.Ok) ShowReason(result.Reason ?? Strings.Board_CantDoThat);
            // The engine has already changed: whatever happens while announcing it, the board must show the new state.
            try { Show(result.Events); }
            finally { Refresh(); }
        }
        // Input-driven commands are not always dispatched through Dispatcher jobs, so the UI-thread handler the
        // crash reporter relies on may never see them; hand the exception over here. Without a reporter (tests,
        // other hosts) or once it gives up, the exception propagates as before. One filter, so one exception is
        // reported once.
        catch (Exception ex) when (Raise(ex, acted))
        {
            // When the engine never acted its state, and so the board, is as it was — except that a card whose
            // behaviour failed is now switched off and has to be drawn as its stand-in.
            if (ex is BehaviourFailedException) RefreshAfterFailure();
        }
    }

    /// <summary>Redraws after an error that is already on screen: a failure here is reported and must not replace it.</summary>
    private void RefreshAfterFailure()
    {
        try { Refresh(); }
        catch (Exception ex) { CrashReporter.Current?.Report(ex, fatal: false); }
    }

    private bool Raise(Exception ex, bool acted)
    {
        if (CrashReporter.Current is not { } reporter) return false;
        // A card's own behaviour threw: the engine switched the card off, and its stand-in error card says so.
        if (!acted && ex is BehaviourFailedException failure && StandIns.For(_game, failure.Card) is { } standIn)
            return reporter.Raise(standIn.Id, ex, StandIns.Details(failure, standIn));
        return acted
            ? reporter.HandleUiException(ex)
            // The error first: it becomes the title of a bug report.
            : reporter.Raise(ErrorCards.MajorLogic, ex,
                $"{ex.Message} — the action was cancelled and the game was put back as it was before it. You can keep playing; if the same action fails again, please report it.");
    }

    /// <summary>Turns events into toasts and queued modals; zooms cards whose chaos the players must resolve.</summary>
    private void Show(IEnumerable<GameEvent> events)
    {
        foreach (var e in events)
        {
            Record(EventReport.Line(e));
            if (e is UndoPerformed)
            {
                _deferredZoom.Clear();
                _zoomed = null;
            }
            // A chaos ability the engine can't automate: zoom the card so the players can read it. While a Pending
            // is open the zoom waits in the queue until it resolves with nothing pending.
            if (e is ChaosRolled { Automated: false } chaos) _deferredZoom.Add(chaos.Card.Id);
            if (e is Planeswalked { Step: var step } && step != Coord.Origin) Walked?.Invoke(step);
            if (Describe(e) is not { } message) continue;
            Toasts.Add(message);
            if (message.Kind == MessageKind.MustAcknowledge) _modals.Enqueue(message);
        }
    }

    /// <summary>
    /// The message for one event. An event that can't be put into words (an unmapped type, or its text throwing) is
    /// a bug, but the action it belongs to has already happened: it gets a plain warning and a crash report (one per
    /// event type per board) and the events after it — must-acknowledge reminders included — are still announced.
    /// </summary>
    private PlayerMessage? Describe(GameEvent e)
    {
        // Chaos on a card the engine switched off: there is no ability of the card's own left to resolve.
        if (e is ChaosRolled { Automated: false } chaos && StandIns.For(_game, chaos.Card) is { } standIn)
            return new PlayerMessage(string.Format(Strings.Board_ChaosStandIn, standIn.Name, chaos.Card.Name), MessageKind.Info);
        try { return EventText.For(e); }
        catch (Exception ex)
        {
            var name = e.GetType().Name;
            var card = ErrorCards.Get(ErrorCards.MinorLogic);
            var report = _undescribed.Add(name) ? CrashReporter.Current?.Report(ex, fatal: false, card) : null;
            if (report is not null && Path.GetDirectoryName(report) is { Length: > 0 } folder) ReportFolder = folder;
            var text = report is null
                ? Strings.Board_Undescribed
                : HasReports
                    ? Strings.Board_UndescribedWithButton
                    : Strings.Board_UndescribedSaved;
            return new PlayerMessage(string.Format(text, card.Name, name),
                MessageKind.Warning);
        }
    }

    /// <summary>Where this game's saved crash reports are; null until one is saved for an error that showed no card.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReports))]
    private string? _reportFolder;

    public bool HasReports => ReportFolder is not null;

    /// <summary>Opens the crash report folder from the Log; says so when the file manager couldn't be launched.</summary>
    [RelayCommand]
    private async Task OpenReports()
    {
        if (ReportFolder is not { } folder) return;
        bool opened;
        try { opened = await _links.OpenFolderAsync(folder); }
        catch (Exception) { opened = false; } // a link opener that throws must not fault the command silently
        if (!opened) ShowReason(Strings.Board_CantOpenReports);
    }

    private void Planeswalk() =>
        Run(_game.State.Pending is ChoosingWalkTarget ? _game.CancelWalk : _game.BeginWalk);

    /// <summary>Choosing a walk target: walk (a non-target shows the refusal). Idle: zoom. Otherwise ignored.</summary>
    private void TapCell(Coord at)
    {
        if (!NotBlocked()) return;
        switch (_game.State.Pending)
        {
            case ChoosingWalkTarget:
                Run(() => _game.WalkTo(at));
                break;
            case null when Overlay is null && _game.State.Map.TryGetValue(at, out var cards):
                Zoom([.. cards.Select(c => c.Id)]);
                break;
        }
    }

    private void Zoom(IReadOnlyList<string>? cardIds)
    {
        _zoomed = cardIds;
        Refresh();
    }

    private void AskLeave()
    {
        if (NotBlocked()) SetConfirming(true);
    }

    private void Escape()
    {
        if (Modal is not null) return;
        if (_confirmingLeave) SetConfirming(false);
        else if (Overlay is ZoomOverlay) Zoom(null);
        else if (_game.State.Pending is ChoosingWalkTarget) Run(_game.CancelWalk);
        else if (IsLogOpen) IsLogOpen = false;
    }

    private void SetConfirming(bool value)
    {
        _confirmingLeave = value;
        Refresh();
    }

    private void Acknowledge()
    {
        // Ignore a fast double-click (or held key repeat) while a modal is open: it must not pop the next queued
        // must-acknowledge reminder before the player has seen it. Use monotonic time so wall-clock changes can't
        // disable or skip the guard.
        if (Modal is not null)
        {
            var now = _clock.MonotonicNow;
            if (_lastAckMonotonic is { } last && now >= last && now - last < AcknowledgeGuard) return;
            _lastAckMonotonic = now;
        }
        if (_modals.Count > 0) _modals.Dequeue();
        // The queue is empty: the next modal is fresh and must be acknowledgeable at once even within 300 ms.
        if (_modals.Count == 0) _lastAckMonotonic = null;
        Refresh();
    }

    /// <summary>Re-reads everything shown from <c>Game.State</c>.</summary>
    private void Refresh()
    {
        var state = _game.State;
        Modal = _modals.Count > 0 ? _modals.Peek() : null;
        ModalsWaiting = _modals.Count > 1 ? string.Create(CultureInfo.InvariantCulture, $"+{_modals.Count - 1}") : null;

        var map = state.Map;
        var walk = state.Pending as ChoosingWalkTarget;
        // Validate the keyboard target before assigning cell flags so no cell keeps a stale highlight.
        if (KeyboardTarget is { } selected && (walk is null || !(walk.Targets.Contains(selected) || walk.HellrideTargets.Contains(selected))))
            KeyboardTarget = null;
        foreach (var cell in Cells)
        {
            var cards = map.TryGetValue(cell.Coord, out var onCell) ? onCell : [];
            cell.Cards = cards;
            SetImages(cell);
            cell.IsActive = cell.Coord == Coord.Origin && cards.Count > 0;
            cell.IsTarget = walk?.Targets.Contains(cell.Coord) ?? false;
            cell.IsHellrideTarget = walk?.HellrideTargets.Contains(cell.Coord) ?? false;
            cell.IsKeyboardTarget = KeyboardTarget == cell.Coord;
            cell.IsDimmed = walk is not null && !cell.IsTarget && !cell.IsHellrideTarget;
            cell.IsPhenomenon = cards.Any(c => c.Kind == CardKind.Phenomenon);
            cell.Badge = Badge(state, cards);
        }

        Status = StatusText.For(state);
        PersistentPhenomena = state.PersistentPhenomena.ToList();
        // Cards a pending reveal or pick holds out go back to the deck, so they still count (as the engine counts them).
        var heldOut = state.Pending switch
        {
            RevealResolve reveal => reveal.Cards.Count,
            PickOne pick => pick.Options.Count,
            _ => 0,
        };
        CardsLeft = DeckPreview.CardsLeft(state.Deck.Count + heldOut);
        ActiveCounters = state.Active.Where(c => ShowsCounters(state, c)).Select(c => CounterItem(state, c)).ToList();

        IsChoosingWalkTarget = walk is not null;
        PlaneswalkLabel = walk is null ? Strings.Board_Planeswalk : Strings.Common_Cancel;
        PlaneswalkDisabledReason = BlockReason ?? (walk is null ? _game.WalkBlockedReason : null);
        ChaosDisabledReason = BlockReason ?? _game.ChaosBlockedReason;
        UndoDisabledReason = BlockReason ?? _game.UndoBlockedReason;

        Overlay = BuildOverlay(state);
        Tracker?.Refresh(state);
        ReleaseUnusedImages();

        foreach (var command in new IRelayCommand[]
                 { PlaneswalkCommand, ChaosCommand, UndoCommand, MenuCommand, CellCommand, ChooseCommand, AcknowledgeModalCommand,
                   _leaveCommand, _stayCommand, _closeZoomCommand })
            command.NotifyCanExecuteChanged();
    }

    /// <summary>Keeps only images for the cards the board cells and the current overlay still display.</summary>
    private void ReleaseUnusedImages()
    {
        var keep = new HashSet<string>(StringComparer.Ordinal);
        foreach (var cell in Cells)
            foreach (var card in cell.Cards) keep.Add(card.Id);
        if (Overlay is { } overlay)
        {
            foreach (var card in overlay.Cards) keep.Add(card.Card.Id);
            foreach (var item in overlay.Items) keep.Add(item.Card.Id);
        }
        _images.ReleaseUnused(keep);
    }

    private static string CounterName(CardDef card) => card.HasNamedCounter ? card.CounterName! : Strings.Common_Counters;

    private static string? Badge(GameState state, IReadOnlyList<CardDef> cards)
    {
        var parts = cards.Where(c => state.GetCounters(c) != 0)
            .Select(c => string.Format(Strings.Board_Badge, state.GetCounters(c), CounterName(c))).ToList();
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    /// <summary>Counter controls appear only for cards that use counters, or that somehow already hold counters.</summary>
    private static bool ShowsCounters(GameState state, CardDef card) => card.UsesCounters || state.GetCounters(card) != 0;

    private CounterPanelItem CounterItem(GameState state, CardDef card) => new(
        card.Name, CounterName(card), card.HasNamedCounter, state.GetCounters(card),
        new RelayCommand(() => Run(() => _game.AdjustCounter(card.Id, 1)), CanAdjust),
        new RelayCommand(() => Run(() => _game.AdjustCounter(card.Id, -1)), CanAdjust),
        AdjustBlockedReason);

    /// <summary>Same wording as the engine's refusal of a counter change during a pending step.</summary>
    private static string FinishStepFirst => Strings.Board_FinishStepFirst;

    private string? AdjustBlockedReason => BlockReason ?? (_game.State.Pending is null ? null : FinishStepFirst);
    private bool CanAdjust() => AdjustBlockedReason is null;

    /// <summary>The leave confirmation first, then the pending choice, then a zoom (only when nothing is pending).</summary>
    private OverlayViewModel? BuildOverlay(GameState state)
    {
        if (_confirmingLeave)
            return new ConfirmOverlay(LeaveQuestion, [new("leave", Strings.Board_Leave, _leaveCommand), new("stay", Strings.Board_Stay, _stayCommand)]);
        if (state.Pending is not null)
        {
            _zoomed = null;
        }
        else if (_deferredZoom.Count > 0)
        {
            // The pending choice that was open has resolved: show the cards that needed manual chaos resolution.
            _zoomed = [.. _deferredZoom];
            _deferredZoom.Clear();
        }

        return state.Pending switch
        {
            null => ZoomOverlay(state),
            ChoosingWalkTarget => null,
            // A phenomenon the engine switched off does nothing: the players read its stand-in and go on.
            AcknowledgePhenomenon a => new AcknowledgeOverlay(
                StandIns.For(_game, a.Phenomenon) is { } standIn
                    ? string.Format(Strings.Board_ReadStandIn, standIn.Name, a.Phenomenon.Name)
                    : Status,
                Shown([a.Phenomenon, .. a.Revealed]), [Choice(Strings.Board_Continue, "continue"), UndoButton]),
            PickOne p => new PickOverlay(Status, p.Options.Select(c => Shown(c) with { Command = ChooseCommand, Parameter = c.Id }).ToList(), [UndoButton]),
            RevealResolve r => new RevealOverlay(Status, Shown(r.Cards), [Choice(Strings.Board_Done, "done"), UndoButton]),
            ScryTop s => new ScryOverlay(Status, Shown([s.Card]), [Choice(Strings.Board_KeepOnTop, "top"), Choice(Strings.Board_PutOnBottom, "bottom"), UndoButton]),
            _ => throw new ArgumentOutOfRangeException(nameof(state), state.Pending, "Unmapped Pending type"),
        };
    }

    private List<OverlayCard> Shown(IEnumerable<CardDef> cards) => cards.Select(Shown).ToList();

    private OverlayCard Shown(CardDef card)
    {
        var image = _images.Get(card);
        return new OverlayCard(card, image) { IsPlaceholder = _images.IsPlaceholder(image), StandIn = StandIns.For(_game, card) };
    }

    private OverlayButton Choice(string label, string id) => new(id, label, ChooseCommand, id);

    /// <summary>Pending choices cover the side panel, so they carry their own Undo (back to before the action that asked).</summary>
    private OverlayButton UndoButton => new("undo", Strings.Common_Undo, UndoCommand);

    /// <summary>The zoomed cards that are still on the map (undo may have removed them); null when none.</summary>
    private ZoomOverlay? ZoomOverlay(GameState state)
    {
        if (_zoomed is null) return null;
        var cards = state.Map.Values.SelectMany(l => l).Where(c => _zoomed.Contains(c.Id)).ToList();
        if (cards.Count == 0)
        {
            _zoomed = null;
            return null;
        }
        var items = cards.Select(c =>
        {
            var image = _images.Get(c);
            var details = c.ScryfallId is null ? null : new RelayCommand(() => { if (NoModal()) _ = OpenDetailsAsync(c); }, NoModal);
            var counter = ShowsCounters(state, c) ? CounterItem(state, c) : null;
            return new ZoomCard(c, image, counter, details) { IsPlaceholder = _images.IsPlaceholder(image), StandIn = StandIns.For(_game, c) };
        }).ToList();
        var title = Lists.And(items.Select(i => i.StandIn is { } s ? string.Format(Strings.Common_InPlaceOf, s.Name, i.Card.Name) : i.Card.Name));
        return new ZoomOverlay(title, items, [new("close", Strings.Common_Close, _closeZoomCommand)]);
    }

    /// <summary>Opens the card on Scryfall; says so when the browser couldn't be launched.</summary>
    private async Task OpenDetailsAsync(CardDef card)
    {
        bool opened;
        try
        {
            opened = await _links.OpenAsync(ScryfallSearch(card));
        }
        catch (Exception)
        {
            opened = false;
        }
        if (_disposed) return;
        if (!opened) ShowReason(string.Format(Strings.Board_CantOpenScryfall, card.Name));
    }

    /// <summary>Scryfall's exact-name search for the card (issue #6).</summary>
    internal static Uri ScryfallSearch(CardDef card) =>
        new("https://scryfall.com/search?q=" + Uri.EscapeDataString("!\"" + card.Name + "\""));
}
