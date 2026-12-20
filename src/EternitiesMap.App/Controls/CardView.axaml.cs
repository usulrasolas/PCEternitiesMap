using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using EternitiesMap.App.ViewModels;

namespace EternitiesMap.App.Controls;

/// <summary>A board cell. A tap runs <see cref="Command"/> with the cell's coordinate.</summary>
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

    private void OnTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is not CellViewModel cell || Command is not { } command || !command.CanExecute(cell.Coord)) return;
        command.Execute(cell.Coord);
        e.Handled = true;
    }
}
