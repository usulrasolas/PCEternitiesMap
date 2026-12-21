using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using EternitiesMap.App.ViewModels;

namespace EternitiesMap.App.Views;

public partial class MainWindow : Window
{
    private MainWindowViewModel? _vm;

    public MainWindow() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        if (_vm is not null) _vm.PropertyChanged -= OnVmPropertyChanged;
        _vm = DataContext as MainWindowViewModel;
        if (_vm is not null) _vm.PropertyChanged += OnVmPropertyChanged;
        base.OnDataContextChanged(e);
        if (_vm?.Notice is not null) FocusNotice();
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (_vm?.Notice is not null) FocusNotice();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.Notice) && _vm?.Notice is not null) FocusNotice();
    }

    /// <summary>Posted: the layer may become visible before its button is laid out and focusable.</summary>
    private void FocusNotice() => Dispatcher.UIThread.Post(() => ErrorOkButton.Focus(NavigationMethod.Tab));
}
