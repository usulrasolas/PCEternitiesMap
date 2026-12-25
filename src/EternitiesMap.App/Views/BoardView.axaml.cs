using System.ComponentModel;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EternitiesMap.App.Controls;
using EternitiesMap.App.Layout;
using EternitiesMap.App.ViewModels;
using EternitiesMap.Core.Geometry;

namespace EternitiesMap.App.Views;

/// <summary>
/// The board screen. Adds one <see cref="CardView"/> per cell, keeps the size resources in step with the
/// window (UI ∝ height / 1080, card text ∝ cell height), maps the keyboard (TV/remote use) and shows the reason
/// when a disabled button is tapped.
/// </summary>
public partial class BoardView : UserControl
{
    private const double ReferenceHeight = 1080;
    private readonly List<CardView> _cells = [];
    private readonly HashSet<Key> _keysDown = [];
    private readonly HashSet<Key> _consumeKeyUp = [];
    private BoardViewModel? _vm;

    /// <summary>The game whose walks and view move the sky; null while detached or with moving stars off.</summary>
    private BoardViewModel? _skyVm;

    /// <summary>The window's view model, whose error card pauses the twinkling; null while the stars don't twinkle.</summary>
    private MainWindowViewModel? _twinkleMain;
    private TopLevel? _topLevel;
    private WindowState _windowStateBeforeFullScreen = WindowState.Normal;

    public BoardView()
    {
        InitializeComponent();
        TitleFonts.Apply(this);
        Focusable = true;
        Diamond.LayoutChanged += ApplyScale;
        AddHandler(PointerPressedEvent, ExplainDisabled, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <summary>
    /// Rebuilds the scaled shadows from the Theme.axaml tokens (a BoxShadow can't be scaled by a binding):
    /// Radius.Card, Shadow.Card and the Glow.Walk / Glow.Hellride / Glow.Active glows (each glow keeps the card's drop shadow).
    /// </summary>
    private void ApplyGlowTokens(double ui)
    {
        var drop = new BoxShadow
        {
            OffsetY = Token<double>("Shadow.Card.OffsetY") * ui, Blur = Token<double>("Shadow.Card.Blur") * ui,
            Color = Token<Color>("Shadow.Card.Color"),
        };
        Resources["Radius.Card"] = new CornerRadius(Token<CornerRadius>("Radius.Card").TopLeft * ui);
        Resources["Shadow.Card"] = new BoxShadows(drop);
        foreach (var name in new[] { "Walk", "Hellride", "Active" })
        {
            var glow = new BoxShadow
            {
                Blur = Token<double>($"Glow.{name}.Blur") * ui, Spread = Token<double>($"Glow.{name}.Spread") * ui,
                Color = Token<Color>($"Glow.{name}.Color"),
            };
            Resources[$"Glow.{name}"] = new BoxShadows(glow, [drop]);
        }
    }

    /// <summary>A theme token at its 1080p value (the theme's, never one this view overrides).</summary>
    private static T Token<T>(string key) =>
        Application.Current!.TryGetResource(key, Application.Current.ActualThemeVariant, out var value) && value is T t
            ? t : throw new InvalidOperationException($"Theme token {key} ({typeof(T).Name}) is missing");

    private BoardViewModel? Vm => DataContext as BoardViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null) _vm.PropertyChanged -= OnBoardVmPropertyChanged;
        _vm = null;
        MoveSkyWith(null);
        _keysDown.Clear();
        _consumeKeyUp.Clear();
        BoardViewport.ResetView(); // a new game/board starts fit to the window
        foreach (var cell in _cells) BoardViewport.Surface.Children.Remove(cell);
        _cells.Clear();
        if (Vm is not { } vm) return;
        _vm = vm;
        _vm.PropertyChanged += OnBoardVmPropertyChanged;
        Backdrop.NewSky(); // every game has its own stars
        if (_topLevel is not null) MoveSkyWith(vm);
        foreach (var cellVm in vm.Cells)
        {
            var card = new CardView { DataContext = cellVm, Command = vm.CellCommand };
            DiamondPanel.SetRegion(card, DiamondRegion.Cell);
            DiamondPanel.SetCell(card, cellVm.Coord);
            _cells.Add(card);
        }
        BoardViewport.Surface.Children.AddRange(_cells); // under the panels, log drawer and overlays (later siblings of the Diamond)
        if (vm.Modal is not null) FocusModal();
    }

    /// <summary>Lets the sky follow the board view and <paramref name="vm"/>'s planeswalks, instead of any earlier game's.</summary>
    private void MoveSkyWith(BoardViewModel? vm)
    {
        if (_skyVm is not null)
        {
            _skyVm.Walked -= GlideSky;
            BoardViewport.ViewChanged -= ShiftSky;
            StopTwinkling(_skyVm);
        }
        _skyVm = vm is { MovingStars: true } ? vm : null;
        if (_skyVm is null) return;
        _skyVm.Walked += GlideSky;
        BoardViewport.ViewChanged += ShiftSky;
        ShiftSky();
        if (_skyVm.TwinklingStars) StartTwinkling(_skyVm);
    }

    /// <summary>Lets the stars twinkle except while something covers the board or the window is minimised.</summary>
    private void StartTwinkling(BoardViewModel vm)
    {
        vm.PropertyChanged += OnTwinkleConditionChanged;
        if (_topLevel is not null) _topLevel.PropertyChanged += OnTopLevelPropertyChanged;
        _twinkleMain = _topLevel?.DataContext as MainWindowViewModel;
        if (_twinkleMain is not null) _twinkleMain.PropertyChanged += OnTwinkleConditionChanged;
        UpdateTwinkling(vm);
    }

    private void StopTwinkling(BoardViewModel vm)
    {
        vm.PropertyChanged -= OnTwinkleConditionChanged;
        if (_topLevel is not null) _topLevel.PropertyChanged -= OnTopLevelPropertyChanged;
        if (_twinkleMain is not null) _twinkleMain.PropertyChanged -= OnTwinkleConditionChanged;
        _twinkleMain = null;
        Backdrop.IsTwinkling = false;
    }

    private void OnTwinkleConditionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(BoardViewModel.Modal) or nameof(BoardViewModel.Overlay) or nameof(MainWindowViewModel.Notice)
            && _skyVm is { } vm) UpdateTwinkling(vm);
    }

    private void OnTopLevelPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty && _skyVm is { } vm) UpdateTwinkling(vm);
    }

    // Without focus the stars go on: the board may be on a TV while someone uses another window.
    private void UpdateTwinkling(BoardViewModel vm) =>
        Backdrop.IsTwinkling = vm.Modal is null && vm.Overlay is null && _twinkleMain?.Notice is null
            && _topLevel is not Window { WindowState: WindowState.Minimized };

    private void ShiftSky() => Backdrop.SetView(BoardViewport.SkyShift);

    /// <summary>The cards move by minus the step (map y points up, screen y down); the sky glides the same way.</summary>
    private void GlideSky(Coord step)
    {
        if (BoardViewport.Layout is not { } layout) return;
        CellRect Cell(int x, int y) => layout.Cells.Single(c => c.Cell == new Coord(x, y));
        var origin = Cell(0, 0);
        var pitchX = Cell(1, 0).X - origin.X;
        var pitchY = origin.Y - Cell(0, 1).Y;
        Backdrop.Glide(new Vector(-step.X * pitchX, step.Y * pitchY));
    }

    /// <summary>Keeps the modal OK button focused when a queued modal replaces the current one, and restores focus afterwards.</summary>
    private void OnBoardVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (Vm is not { } vm) return;
        if (e.PropertyName == nameof(BoardViewModel.Overlay))
        {
            // Closing an overlay removes the focused control; without this, focus is left on nothing.
            if (vm.Overlay is null) RestoreFocusAfterModal();
            return;
        }
        if (e.PropertyName != nameof(BoardViewModel.Modal)) return;
        if (vm.Modal is not null) FocusModal();
        else RestoreFocusAfterModal();
    }

    private void RestoreFocusAfterModal() => Dispatcher.UIThread.Post(() =>
    {
        if (Vm is not { } vm || vm.Modal is not null) return;
        RestoreFocus();
    });

    /// <summary>
    /// Focus the current overlay's safe/default button when one is open, else the board itself (so Space = Planeswalk).
    /// Posted callers use this after a covering layer has become disabled/enabled or invisible.
    /// </summary>
    internal void RestoreFocus()
    {
        if (Vm is not { } vm) return;
        if (vm.Overlay is not null)
        {
            var overlay = this.GetVisualDescendants().OfType<OverlayView>().FirstOrDefault();
            if (overlay is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true })
            {
                overlay.FocusDefault();
                return;
            }
        }
        Focus();
    }

    internal const double MinTouchTarget = 40;
    private const double KeyboardZoomStep = 1.25;
    private const double KeyboardPanFraction = 0.15;

    /// <summary>Zooms about the centre of the board area (keyboard + / −).</summary>
    private void ZoomByKey(double factor) =>
        BoardViewport.ZoomAt(new Point(BoardViewport.Bounds.Width / 2, BoardViewport.Bounds.Height / 2), factor);

    /// <summary>Pans by a fraction of the board area (arrow keys while zoomed in); the viewport clamps it.</summary>
    private void PanByKey(int dx, int dy) =>
        BoardViewport.PanBy(new Vector(dx * BoardViewport.Bounds.Width * KeyboardPanFraction, dy * BoardViewport.Bounds.Height * KeyboardPanFraction));

    private void ApplyScale(ScreenLayout layout, Size size)
    {
        var ui = size.Height / ReferenceHeight;
        Resources["UiFontSize"] = Math.Max(12, 20 * ui);
        Resources["StatusFontSize"] = Math.Max(13, 26 * ui);
        Resources["CardFontSize"] = Math.Max(9, 16 * layout.FontScale);
        // 48 px at 1080p; never below MinTouchTarget, so buttons stay tappable on small touch laptops.
        Resources["TouchTarget"] = Math.Max(MinTouchTarget, 48 * ui);
        Resources["Size.Symbol"] = Math.Max(16, 30 * ui);
        ApplyGlowTokens(ui);
        var inset = DiamondPanel.ScaledInset(Diamond.Inset, size.Height);
        BoardViewport.Layout = layout;
        Resources["Margin.Outer"] = new Thickness(inset); // full-height layers (the log drawer) float like the panels
        Resources["DrawerWidth"] = Math.Max(0, Math.Min(size.Width - 2 * inset, Math.Max(320, 0.3 * size.Width)));
        // Toasts live in the board area (DiamondRegion.Board); 30% of the long side, so portrait toasts aren't a narrow column.
        var board = layout.Board;
        ToastLayer.Margin = new Thickness(board.Left, board.Top, Math.Max(0, size.Width - board.Right), Math.Max(0, size.Height - board.Bottom));
        Resources["ToastMaxWidth"] = Math.Max(0, Math.Min(layout.Board.Width - 32, Math.Max(300, 0.3 * Math.Max(size.Width, size.Height))));
        Resources["SideItemWidth"] = SideItemWidth(layout, ui);
        Classes.Set("portrait", layout.SidePanelsAtBottom);
    }

    /// <summary>Full panel width beside the board; three items per row in the portrait bottom bar (in the right panel's share when the left panel shows).</summary>
    private double SideItemWidth(ScreenLayout layout, double ui)
    {
        const double chrome = 24; // panel padding, item margins and a scroll bar
        if (!layout.SidePanelsAtBottom) return Math.Max(0, layout.RightPanel.Width - chrome);
        var leftShown = Diamond.Children.Any(c => DiamondPanel.GetRegion(c) == DiamondRegion.LeftPanel && c.IsVisible);
        var rightWidth = layout.BottomBar.Width * (leftShown ? 1 - DiamondPanel.PortraitLeftShare : 1);
        // Never narrower than one touch target, never wider than a third of the share: three items per row, so the
        // portrait bottom bar stays short enough for all buttons and counters without vertical overflow.
        return Math.Max(48 * ui, (rightWidth - 3 * chrome) / 3);
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (ModalLayer.IsVisible) FocusModal(); // a message from the game's start
    }

    /// <summary>Posted: the layer may become visible before its button is laid out and focusable.</summary>
    private void FocusModal() => Dispatcher.UIThread.Post(() => ModalOkButton.Focus(NavigationMethod.Tab)); // Tab: shows the keyboard focus glow

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        _topLevel?.AddHandler(KeyUpEvent, OnKeyUp, RoutingStrategies.Tunnel);
        if (_topLevel is Window window) window.Deactivated += OnTopLevelDeactivated;
        MoveSkyWith(Vm);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        MoveSkyWith(null);
        _topLevel?.RemoveHandler(KeyDownEvent, OnKeyDown);
        _topLevel?.RemoveHandler(KeyUpEvent, OnKeyUp);
        if (_topLevel is Window window) window.Deactivated -= OnTopLevelDeactivated;
        _topLevel = null;
        _keysDown.Clear();
        _consumeKeyUp.Clear();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnTopLevelDeactivated(object? sender, EventArgs e)
    {
        // Key-ups are lost while another window has focus: don't treat the next press as a held repeat.
        _keysDown.Clear();
        _consumeKeyUp.Clear();
    }

    /// <summary>Keys whose auto-repeat is ignored while held (KeyEventArgs has no repeat flag).</summary>
    private static bool IsRepeatGuarded(Key key) =>
        key is Key.Space or Key.Enter or Key.C or Key.N or Key.L or Key.M or Key.R or Key.F11;

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (!IsRepeatGuarded(e.Key)) return;
        _keysDown.Remove(e.Key);
        if (_consumeKeyUp.Remove(e.Key)) e.Handled = true;
    }

    /// <summary>
    /// While a modal is open, Space/Enter = OK and every other shortcut is blocked. While an overlay is open, Esc =
    /// close/cancel and every other key goes to its focused button. Otherwise: Space = Planeswalk/Cancel (unless a
    /// button or menu item has the focus), C = Chaos, N = Next turn, Ctrl+Z = Undo, R = reset board zoom/pan,
    /// + / − = zoom the board, arrows = pan while zoomed in, L = log, M = menu, Esc = close zoom/cancel walk/close
    /// the log, F11 = full screen.
    /// Held Space/Enter auto-repeat is ignored until the key is released, so holding OK cannot pop queued modals;
    /// the single-letter action keys and F11 are guarded the same way, so a key held down (or a remote resting on
    /// it) cannot advance several turns or re-roll chaos. Ctrl+Z, Esc and the arrows still repeat.
    /// </summary>
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (IsRepeatGuarded(e.Key) && !_keysDown.Add(e.Key))
        {
            if (e.Key is Key.Space or Key.Enter) _consumeKeyUp.Add(e.Key);
            e.Handled = true;
            return;
        }
        if (Vm is not { } vm) return;
        // The error card over the whole window is modal: no board shortcut may fire behind it.
        if (TopLevel.GetTopLevel(this)?.DataContext is MainWindowViewModel { Notice: not null }) return;
        if (vm.Modal is not null)
        {
            if (e.Key is Key.Space or Key.Enter)
            {
                _consumeKeyUp.Add(e.Key); // the key-up must not also press the modal/overlay button newly focused underneath
                vm.AcknowledgeModalCommand.Execute(null);
                e.Handled = true;
            }
            return;
        }
        if (vm.Overlay is not null)
        {
            if (e.Key == Key.Escape)
            {
                vm.EscapeCommand.Execute(null);
                e.Handled = true;
            }
            return;
        }
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (vm.IsChoosingWalkTarget)
        {
            switch (e.Key)
            {
                case Key.Left: SelectTarget(vm, -1, 0); e.Handled = true; return;
                case Key.Right: SelectTarget(vm, 1, 0); e.Handled = true; return;
                case Key.Up: SelectTarget(vm, 0, 1); e.Handled = true; return;
                case Key.Down: SelectTarget(vm, 0, -1); e.Handled = true; return;
                // Without an arrow-selected target, Enter goes on to the focused card (a Tab-focused walk target).
                case Key.Enter when vm.KeyboardTarget is not null: vm.WalkKeyboardTarget(); e.Handled = true; return;
            }
        }
        switch (e.Key)
        {
            case Key.Space when !FocusOnPressable(): Invoke(vm, vm.PlaneswalkCommand, vm.PlaneswalkDisabledReason); break;
            case Key.C when !ctrl: Invoke(vm, vm.ChaosCommand, vm.ChaosDisabledReason); break;
            case Key.N when !ctrl && vm.Tracker is { } tracker: Invoke(vm, tracker.NextTurnCommand, tracker.TurnDisabledReason); break;
            case Key.Z when ctrl: Invoke(vm, vm.UndoCommand, vm.UndoDisabledReason); break;
            case Key.R when !ctrl: ResetView(); break;
            // Keyboard zoom and pan, for a remote or keyboard without a pointer. The arrows pan only while zoomed
            // in and no walk target is being chosen (they select targets then, see above).
            case Key.OemPlus or Key.Add when !ctrl: ZoomByKey(KeyboardZoomStep); break;
            case Key.OemMinus or Key.Subtract when !ctrl: ZoomByKey(1 / KeyboardZoomStep); break;
            case Key.Left when BoardViewport.Zoom > BoardViewport.MinZoom: PanByKey(1, 0); break;
            case Key.Right when BoardViewport.Zoom > BoardViewport.MinZoom: PanByKey(-1, 0); break;
            case Key.Up when BoardViewport.Zoom > BoardViewport.MinZoom: PanByKey(0, 1); break;
            case Key.Down when BoardViewport.Zoom > BoardViewport.MinZoom: PanByKey(0, -1); break;
            case Key.L when !ctrl: vm.ToggleLogCommand.Execute(null); break;
            case Key.M when !ctrl: Invoke(vm, vm.MenuCommand, null); break;
            case Key.Escape: vm.EscapeCommand.Execute(null); break;
            case Key.F11: ToggleFullScreen(); break;
            default: return;
        }
        e.Handled = true;
    }

    /// <summary>Selects the next keyboard walk target and pans the board so the selected cell is visible.</summary>
    private void SelectTarget(BoardViewModel vm, int dx, int dy)
    {
        vm.SelectKeyboardTarget(dx, dy);
        if (vm.KeyboardTarget is { } target) BoardViewport.EnsureCellVisible(target);
    }

    /// <summary>
    /// A focused button, menu item or filled card handles Space itself (presses it), so the Planeswalk shortcut
    /// stands aside. An empty cell does not, so Space still planeswalks even if focus somehow remains on one.
    /// </summary>
    private bool FocusOnPressable()
    {
        var focused = _topLevel?.FocusManager?.GetFocusedElement();
        return focused is Button or MenuItem
            || focused is CardView card && card.DataContext is CellViewModel { Cards.Count: > 0 };
    }

    private static void Invoke(BoardViewModel vm, ICommand command, string? disabledReason)
    {
        if (command.CanExecute(null)) command.Execute(null);
        else if (disabledReason is not null) vm.ShowReason(disabledReason);
    }

    private void ToggleFullScreen()
    {
        if (_topLevel is not Window window) return;
        if (window.WindowState == WindowState.FullScreen)
        {
            window.WindowState = _windowStateBeforeFullScreen;
            return;
        }
        _windowStateBeforeFullScreen = window.WindowState == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal;
        window.WindowState = WindowState.FullScreen;
    }

    private void ResetView() => BoardViewport.ResetView();

    private void OnResetViewClick(object? sender, RoutedEventArgs e) => ResetView();

    /// <summary>Disabled buttons take no input, so a tap lands on their "explain" wrapper: show the tooltip reason.</summary>
    private void ExplainDisabled(object? sender, PointerPressedEventArgs e)
    {
        if (Vm is { } vm && e.Source is Border { Child: Button { IsEffectivelyEnabled: false } button } wrapper
            && wrapper.Classes.Contains("explain") && ToolTip.GetTip(button) is string reason)
            vm.ShowReason(reason);
    }
}
