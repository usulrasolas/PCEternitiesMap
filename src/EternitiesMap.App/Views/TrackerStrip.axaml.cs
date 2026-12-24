using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EternitiesMap.App.ViewModels;

namespace EternitiesMap.App.Views;

public partial class TrackerStrip : UserControl
{
    public TrackerStrip()
    {
        InitializeComponent();
        // Mouse/touch use must not leave focus on a tracker button, or Space would press it again instead of planeswalking.
        AddHandler(PointerReleasedEvent, OnPointerReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble);
    }

    /// <summary>The menu opened by the last right-click / long-press on a name (for tests).</summary>
    internal ContextMenu? PlayerMenu { get; private set; }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (PlayerMenu is { IsOpen: true }) return;
        // The button may take the focus after this handler (and its command may rebuild the player buttons).
        ResetFocus();
        Dispatcher.UIThread.Post(ResetFocus);
    }

    private void ResetFocus()
    {
        if (PlayerMenu is { IsOpen: true }) return;
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Control focused
            && focused.FindAncestorOfType<TrackerStrip>(includeSelf: true) == this)
            this.FindAncestorOfType<BoardView>()?.Focus();
    }

    private static bool IsMenuKey(KeyEventArgs e) =>
        e.Key == Key.Apps || (e.Key == Key.F10 && e.KeyModifiers.HasFlag(KeyModifiers.Shift));

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (!IsMenuKey(e) || e.Handled) return;
        if (DataContext is not TrackerViewModel vm) return;
        if ((e.Source as Control)?.FindAncestorOfType<Button>(includeSelf: true) is not { DataContext: TrackerPlayer player } button
            || button.FindAncestorOfType<TrackerStrip>() != this)
            return;
        OpenPlayerMenu(vm, player, button, focusFirst: true);
        e.Handled = true;
    }

    /// <summary>
    /// Right-click / long-press on a name: "Takes the next turn" and "Remove from the game" for that player.
    /// Built here because a menu in a popup can't bind back to the strip's commands.
    /// </summary>
    private void OnPlayerMenu(object? sender, ContextRequestedEventArgs e)
    {
        if (DataContext is not TrackerViewModel vm
            || (e.Source as Control)?.FindAncestorOfType<Button>(includeSelf: true) is not { DataContext: TrackerPlayer player } button)
            return;
        OpenPlayerMenu(vm, player, button, focusFirst: false);
        e.Handled = true;
    }

    private void OpenPlayerMenu(TrackerViewModel vm, TrackerPlayer player, Button button, bool focusFirst)
    {
        PlayerMenu?.Close();
        var menu = new ContextMenu();
        var extraTurn = new MenuItem { Header = Strings.Tracker_TakesNextTurn, Command = vm.ExtraTurnCommand, CommandParameter = player.Name };
        var remove = new MenuItem { Header = Strings.Tracker_Remove, Command = vm.RemoveCommand, CommandParameter = player.Name };
        menu.Items.Add(extraTurn);
        menu.Items.Add(remove);
        // Not assigned to button.ContextMenu: that would make the button open this stale menu itself next time.
        PlayerMenu = menu;
        menu.Open(button);
        if (!focusFirst) return;
        // The popup closes itself on a context-menu key release; swallow the release of the key that opened it.
        var swallowKeyUp = true;
        menu.AddHandler(KeyUpEvent, (_, e) =>
        {
            if (!swallowKeyUp || !IsMenuKey(e)) return;
            swallowKeyUp = false;
            e.Handled = true;
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        // Keyboard context menu: focus the first item so Enter/Space activates it. Posted at background priority so the
        // popup lays out first; the opening key's release is swallowed above so the popup stays open.
        extraTurn.Focus(NavigationMethod.Tab);
        Dispatcher.UIThread.Post(() =>
        {
            if (PlayerMenu == menu && menu.IsOpen) extraTurn.Focus(NavigationMethod.Tab);
        }, DispatcherPriority.Background);
    }
}
