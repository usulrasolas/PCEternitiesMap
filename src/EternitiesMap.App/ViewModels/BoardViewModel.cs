using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EternitiesMap.App.Presentation;
using EternitiesMap.App.Services;
using EternitiesMap.Core;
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
/// </summary>
public sealed partial class BoardViewModel : ViewModelBase
{
    public const string AcknowledgeFirst = "Acknowledge the message first";
    public const string LeaveQuestion = "Leave this game? It can't be resumed.";

    private readonly Game _game;
    private readonly IImageSource _images;
    private readonly ILinkOpener _links;
    private readonly Queue<PlayerMessage> _modals = new();
    private readonly IRelayCommand _leaveCommand;
    private readonly IRelayCommand _stayCommand;
    private readonly IRelayCommand _closeZoomCommand;

    /// <summary>Ids of the zoomed cards; null when nothing is zoomed.</summary>
    private IReadOnlyList<string>? _zoomed;
    private bool _confirmingLeave;

    public BoardViewModel(Game game, IImageSource images, IClock clock, ILinkOpener links, Action backToMenu)
    {
        _game = game;
        _images = images;
        _links = links;
        Toasts = new ToastsViewModel(clock);
        Cells = Coord.Visible.Select(c => new CellViewModel(c)).ToList();

        PlaneswalkCommand = new RelayCommand(Planeswalk, () => PlaneswalkDisabledReason is null);
        ChaosCommand = new RelayCommand(() => Run(game.RollChaos), () => ChaosDisabledReason is null);
        UndoCommand = new RelayCommand(() => Run(game.Undo), () => UndoDisabledReason is null);
        MenuCommand = new RelayCommand(AskLeave, NoModal);
        CellCommand = new RelayCommand<Coord>(TapCell, _ => NoModal());
        ChooseCommand = new RelayCommand<string>(id => Run(() => game.Choose(id ?? "")), _ => NoModal());
        AcknowledgeModalCommand = new RelayCommand(Acknowledge, () => Modal is not null);
        _leaveCommand = new RelayCommand(backToMenu);
        _stayCommand = new RelayCommand(() => SetConfirming(false));
        _closeZoomCommand = new RelayCommand(() => Zoom(null));

        if (game.State.Turns is not null) Tracker = new TrackerViewModel(game, Run, () => ModalReason);
        Refresh();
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

    [ObservableProperty] private IReadOnlyList<CardDef> _persistentPhenomena = [];

    /// <summary>One item per active card (two when planes are merged).</summary>
    [ObservableProperty] private IReadOnlyList<CounterPanelItem> _activeCounters = [];

    /// <summary>"Planeswalk", or "Cancel" while a planeswalk target is being chosen.</summary>
    [ObservableProperty] private string _planeswalkLabel = "Planeswalk";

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

    private string? ModalReason => Modal is null ? null : AcknowledgeFirst;
    private bool NoModal() => Modal is null;

    /// <summary>Runs a game action and shows its outcome; refused while a message waits to be acknowledged.</summary>
    private void Run(Func<ActionResult> action)
    {
        if (Modal is not null)
        {
            Toasts.Add(new PlayerMessage(AcknowledgeFirst, MessageKind.Warning));
            return;
        }
        var result = action();
        if (!result.Ok) Toasts.Add(new PlayerMessage(result.Reason ?? "That can't be done right now", MessageKind.Warning));

        var toRead = new List<string>();
        foreach (var e in result.Events)
        {
            // A chaos ability the engine can't automate: zoom the card so the players can read it.
            if (e is ChaosRolled { Automated: false } chaos) toRead.Add(chaos.Card.Id);
            if (EventText.For(e) is not { } message) continue;
            Toasts.Add(message);
            if (message.Kind == MessageKind.MustAcknowledge) _modals.Enqueue(message);
        }
        if (toRead.Count > 0) _zoomed = toRead;
        Refresh();
    }

    private void Planeswalk() =>
        Run(_game.State.Pending is ChoosingWalkTarget ? _game.CancelWalk : _game.BeginWalk);

    /// <summary>Choosing a walk target: walk (a non-target shows the refusal). Idle: zoom. Otherwise ignored.</summary>
    private void TapCell(Coord at)
    {
        if (Modal is not null || _confirmingLeave) return;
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
        if (Modal is null) SetConfirming(true);
    }

    private void SetConfirming(bool value)
    {
        _confirmingLeave = value;
        Refresh();
    }

    private void Acknowledge()
    {
        if (_modals.Count > 0) _modals.Dequeue();
        Refresh();
    }

    /// <summary>Re-reads everything shown from <c>Game.State</c>.</summary>
    private void Refresh()
    {
        var state = _game.State;
        Modal = _modals.Count > 0 ? _modals.Peek() : null;

        var map = state.Map;
        var walk = state.Pending as ChoosingWalkTarget;
        foreach (var cell in Cells)
        {
            var cards = map.TryGetValue(cell.Coord, out var onCell) ? onCell : [];
            cell.Cards = cards;
            cell.Images = cards.Select(_images.Get).ToList();
            cell.IsActive = cell.Coord == Coord.Origin && cards.Count > 0;
            cell.IsTarget = walk?.Targets.Contains(cell.Coord) ?? false;
            cell.IsHellrideTarget = walk?.HellrideTargets.Contains(cell.Coord) ?? false;
            cell.IsPhenomenon = cards.Any(c => c.Kind == CardKind.Phenomenon);
            cell.Badge = Badge(state, cards);
        }

        Status = StatusText.For(state);
        PersistentPhenomena = state.PersistentPhenomena.ToList();
        ActiveCounters = state.Active.Select(c => CounterItem(state, c)).ToList();

        PlaneswalkLabel = walk is null ? "Planeswalk" : "Cancel";
        PlaneswalkDisabledReason = ModalReason ?? (walk is null ? _game.WalkBlockedReason : null);
        ChaosDisabledReason = ModalReason ?? _game.ChaosBlockedReason;
        UndoDisabledReason = ModalReason ?? _game.UndoBlockedReason;

        Overlay = BuildOverlay(state);
        Tracker?.Refresh(state);

        foreach (var command in new IRelayCommand[]
                 { PlaneswalkCommand, ChaosCommand, UndoCommand, MenuCommand, CellCommand, ChooseCommand, AcknowledgeModalCommand })
            command.NotifyCanExecuteChanged();
    }

    private static string? Badge(GameState state, IReadOnlyList<CardDef> cards)
    {
        var parts = cards.Where(c => state.GetCounters(c) != 0)
            .Select(c => $"{state.GetCounters(c)} {c.CounterName ?? "counters"}").ToList();
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    private CounterPanelItem CounterItem(GameState state, CardDef card) => new(
        card.Name, card.CounterName ?? "counters", state.GetCounters(card),
        new RelayCommand(() => Run(() => _game.AdjustCounter(card.Id, 1)), CanAdjust),
        new RelayCommand(() => Run(() => _game.AdjustCounter(card.Id, -1)), CanAdjust));

    private bool CanAdjust() => Modal is null && _game.State.Pending is null;

    /// <summary>The leave confirmation first, then the pending choice, then a zoom (only when nothing is pending).</summary>
    private OverlayViewModel? BuildOverlay(GameState state)
    {
        if (_confirmingLeave)
            return new ConfirmOverlay(LeaveQuestion, [new("Leave", _leaveCommand), new("Stay", _stayCommand)]);
        if (state.Pending is not null) _zoomed = null;

        return state.Pending switch
        {
            null => ZoomOverlay(state),
            ChoosingWalkTarget => null,
            AcknowledgePhenomenon a => new AcknowledgeOverlay(Status, Shown([a.Phenomenon, .. a.Revealed]), [Choice("Continue", "continue")]),
            PickOne p => new PickOverlay(Status, p.Options.Select(c => new OverlayCard(c, _images.Get(c), ChooseCommand, c.Id)).ToList()),
            RevealResolve r => new RevealOverlay(Status, Shown(r.Cards), [Choice("Done", "done")]),
            ScryTop s => new ScryOverlay(Status, Shown([s.Card]), [Choice("Keep on top", "top"), Choice("Put on bottom", "bottom")]),
            _ => throw new ArgumentOutOfRangeException(nameof(state), state.Pending, "Unmapped Pending type"),
        };
    }

    private List<OverlayCard> Shown(IEnumerable<CardDef> cards) => cards.Select(c => new OverlayCard(c, _images.Get(c))).ToList();

    private OverlayButton Choice(string label, string id) => new(label, ChooseCommand, id);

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
        var items = cards.Select(c => new ZoomCard(c, _images.Get(c), CounterItem(state, c),
            c.ScryfallId is null ? null : new RelayCommand(() => _links.Open(ScryfallSearch(c))))).ToList();
        return new ZoomOverlay(string.Join(" and ", cards.Select(c => c.Name)), items, [new("Close", _closeZoomCommand)]);
    }

    /// <summary>Scryfall's exact-name search for the card (issue #6).</summary>
    internal static Uri ScryfallSearch(CardDef card) =>
        new("https://scryfall.com/search?q=" + Uri.EscapeDataString("!\"" + card.Name + "\""));
}
