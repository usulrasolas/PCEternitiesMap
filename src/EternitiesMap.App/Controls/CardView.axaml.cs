using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EternitiesMap.App.ViewModels;
using EternitiesMap.App.Views;

namespace EternitiesMap.App.Controls;

/// <summary>A board cell. A tap or Enter/Space runs <see cref="Command"/> with the cell's coordinate.</summary>
public partial class CardView : UserControl
{
    public static readonly StyledProperty<ICommand?> CommandProperty =
        AvaloniaProperty.Register<CardView, ICommand?>(nameof(Command));

    public CardView()
    {
        InitializeComponent();
        Tapped += OnTapped;
    }

    public ICommand? Command
    {
        get => GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key is not (Key.Enter or Key.Space)) return;
        // An empty cell has nothing to open: leave the key unhandled so Space reaches the board's planeswalk shortcut.
        if (DataContext is not CellViewModel { Cards.Count: > 0 } cell) return;
        if (Command is { } command && command.CanExecute(cell.Coord))
            command.Execute(cell.Coord);
        e.Handled = true;
    }

    private void OnTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is not CellViewModel cell || Command is not { } command || !command.CanExecute(cell.Coord)) return;
        command.Execute(cell.Coord);
        e.Handled = true;
        // A mouse tap must not leave the focus on the cell (Space would press the cell again instead of planeswalking).
        ResetFocus();
        // Posted too: a zoom overlay opened by the command focuses its own button after the command, which must win.
        Dispatcher.UIThread.Post(ResetFocus);
    }

    private void ResetFocus()
    {
        if (ReferenceEquals(TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement(), this)
            && this.FindAncestorOfType<BoardView>() is { } board)
            board.Focus();
    }
}
