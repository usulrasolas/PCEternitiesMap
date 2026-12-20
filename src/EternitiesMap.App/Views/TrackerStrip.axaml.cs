using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using EternitiesMap.App.ViewModels;

namespace EternitiesMap.App.Views;

public partial class TrackerStrip : UserControl
{
    public TrackerStrip() => InitializeComponent();

    /// <summary>The menu opened by the last right-click / long-press on a name (for tests).</summary>
    internal ContextMenu? PlayerMenu { get; private set; }

    /// <summary>
    /// Right-click / long-press on a name: "Takes the next turn" and "Remove from the game" for that player.
    /// Built here because a menu in a popup can't bind back to the strip's commands.
    /// </summary>
    private void OnPlayerMenu(object? sender, ContextRequestedEventArgs e)
    {
        if (DataContext is not TrackerViewModel vm
            || (e.Source as Control)?.FindAncestorOfType<Button>(includeSelf: true) is not { DataContext: TrackerPlayer player } button)
            return;
        PlayerMenu?.Close();
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem { Header = "Takes the next turn", Command = vm.ExtraTurnCommand, CommandParameter = player.Name });
        menu.Items.Add(new MenuItem { Header = "Remove from the game", Command = vm.RemoveCommand, CommandParameter = player.Name });
        // Not assigned to button.ContextMenu: that would make the button open this stale menu itself next time.
        PlayerMenu = menu;
        menu.Open(button);
        e.Handled = true;
    }
}
