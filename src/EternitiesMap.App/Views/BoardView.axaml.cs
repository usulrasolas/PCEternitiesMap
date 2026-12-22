using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using EternitiesMap.App.Controls;
using EternitiesMap.App.Layout;
using EternitiesMap.App.ViewModels;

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
    private TopLevel? _topLevel;
    private WindowState _windowStateBeforeFullScreen = WindowState.Normal;

    public BoardView()
    {
        InitializeComponent();
        Focusable = true;
        Diamond.LayoutChanged += ApplyScale;
        // The OK button takes the focus whenever the message dialog appears (remote/keyboard use).
        ModalLayer.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && ModalLayer.IsVisible) FocusModal();
        };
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
        BoardViewport.ResetView(); // a new game/board starts fit to the window
        foreach (var cell in _cells) BoardViewport.Surface.Children.Remove(cell);
        _cells.Clear();
        if (Vm is not { } vm) return;
        foreach (var cellVm in vm.Cells)
        {
            var card = new CardView { DataContext = cellVm, Command = vm.CellCommand };
            DiamondPanel.SetRegion(card, DiamondRegion.Cell);
            DiamondPanel.SetCell(card, cellVm.Coord);
            _cells.Add(card);
        }
        BoardViewport.Surface.Children.AddRange(_cells); // under the panels, log drawer and overlays (later siblings of the Diamond)
    }

    private void ApplyScale(ScreenLayout layout, Size size)
    {
        var ui = size.Height / ReferenceHeight;
        Resources["UiFontSize"] = Math.Max(12, 20 * ui);
        Resources["StatusFontSize"] = Math.Max(13, 26 * ui);
        Resources["CardFontSize"] = Math.Max(9, 16 * layout.FontScale);
        Resources["TouchTarget"] = 48 * ui;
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
        return Math.Max(3 * 48 * ui, (rightWidth - 3 * chrome) / 3);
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
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _topLevel?.RemoveHandler(KeyDownEvent, OnKeyDown);
        _topLevel = null;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>
    /// While a modal is open, Space/Enter = OK and every other shortcut is blocked. While an overlay is open, Esc =
    /// close/cancel and every other key goes to its focused button. Otherwise: Space = Planeswalk/Cancel (unless a
    /// button or menu item has the focus), C = Chaos, N = Next turn, Ctrl+Z = Undo, R = reset board zoom/pan,
    /// L = log, M = menu, Esc = close zoom/cancel walk, F11 = full screen.
    /// </summary>
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (Vm is not { } vm) return;
        // The error card over the whole window is modal: no board shortcut may fire behind it.
        if (TopLevel.GetTopLevel(this)?.DataContext is MainWindowViewModel { Notice: not null }) return;
        if (vm.Modal is not null)
        {
            if (e.Key is Key.Space or Key.Enter)
            {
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
                case Key.Enter: vm.WalkKeyboardTarget(); e.Handled = true; return;
            }
        }
        switch (e.Key)
        {
            case Key.Space when !FocusOnPressable(): Invoke(vm, vm.PlaneswalkCommand, vm.PlaneswalkDisabledReason); break;
            case Key.C when !ctrl: Invoke(vm, vm.ChaosCommand, vm.ChaosDisabledReason); break;
            case Key.N when !ctrl && vm.Tracker is { } tracker: Invoke(vm, tracker.NextTurnCommand, tracker.TurnDisabledReason); break;
            case Key.Z when ctrl: Invoke(vm, vm.UndoCommand, vm.UndoDisabledReason); break;
            case Key.R when !ctrl: ResetView(); break;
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

    /// <summary>A focused button, menu item or card handles Space itself (presses it), so the Planeswalk shortcut stands aside.</summary>
    private bool FocusOnPressable() => _topLevel?.FocusManager?.GetFocusedElement() is Button or MenuItem or CardView;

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
