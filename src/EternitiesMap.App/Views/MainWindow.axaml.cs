using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EternitiesMap.App.ViewModels;

namespace EternitiesMap.App.Views;

public partial class MainWindow : Window
{
    private MainWindowViewModel? _vm;
    private IInputElement? _focusBeforeNotice;
    private IInputElement? _lastFocused;
    private bool _noticeActive;

    public MainWindow()
    {
        InitializeComponent();
        AddHandler(GotFocusEvent, OnGotFocus, RoutingStrategies.Bubble, handledEventsToo: true);
        SizeChanged += (_, e) => Layout.UiScale.Apply(ErrorScaler, e.NewSize);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        if (_vm is not null) _vm.PropertyChanged -= OnVmPropertyChanged;
        _vm = DataContext as MainWindowViewModel;
        if (_vm is not null) _vm.PropertyChanged += OnVmPropertyChanged;
        base.OnDataContextChanged(e);
        _noticeActive = _vm?.Notice is not null;
        if (_noticeActive)
        {
            _focusBeforeNotice = CaptureFocusBeforeNotice();
            FocusNotice();
        }
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (_vm?.Notice is not null)
        {
            _noticeActive = true;
            FocusNotice();
        }
    }

    private void OnGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (_vm?.Notice is null && e.NewFocusedElement is { } focused) _lastFocused = focused;
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainWindowViewModel.Notice)) return;
        if (_vm?.Notice is not null)
        {
            if (!_noticeActive)
            {
                _noticeActive = true;
                _focusBeforeNotice = CaptureFocusBeforeNotice();
            }
            FocusNotice();
            return;
        }
        if (!_noticeActive) return;
        _noticeActive = false;
        Dispatcher.UIThread.Post(RestoreFocusAfterNotice);
    }

    /// <summary>The element focused just before the error card appeared (tracked while no notice was open).</summary>
    private IInputElement? CaptureFocusBeforeNotice()
    {
        if (FocusManager?.GetFocusedElement() is { } focused && !IsInErrorLayer(focused)) return focused;
        return _lastFocused;
    }

    private bool IsInErrorLayer(IInputElement element) =>
        element is Visual visual && (ReferenceEquals(visual, ErrorLayer)
            || visual.GetVisualAncestors().Any(a => ReferenceEquals(a, ErrorLayer)));

    /// <summary>Posted: the layer may become visible before its button is laid out and focusable.</summary>
    private void FocusNotice() => Dispatcher.UIThread.Post(() =>
    {
        if (_vm?.Notice is null) return;
        ErrorOkButton.Focus(NavigationMethod.Tab);
    });

    /// <summary>Put focus back where it was, or on the current overlay's safe button / the board when it is gone.</summary>
    private void RestoreFocusAfterNotice()
    {
        if (_vm?.Notice is not null) return;
        var previous = _focusBeforeNotice;
        _focusBeforeNotice = null;
        if (previous is InputElement { Focusable: true, IsEffectivelyEnabled: true, IsEffectivelyVisible: true } target
            && TopLevel.GetTopLevel(target) is not null
            && target.Focus(NavigationMethod.Tab))
            return;
        if (_vm?.Current is BoardViewModel)
        {
            var board = this.GetVisualDescendants().OfType<BoardView>().FirstOrDefault();
            board?.RestoreFocus();
        }
    }
}
