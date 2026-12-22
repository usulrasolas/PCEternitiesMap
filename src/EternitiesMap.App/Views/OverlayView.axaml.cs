using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EternitiesMap.App.Layout;
using EternitiesMap.App.ViewModels;

namespace EternitiesMap.App.Views;

/// <summary>
/// Sizes the overlay from the space it covers: the panel at most 90% of it, the cards side by side with the
/// plane aspect, as large as fits (at most <see cref="CardHeightShare"/> of the height, leaving room for the
/// title, counters and buttons). Focuses a button inside the overlay when it opens and keeps Tab inside it.
/// </summary>
public partial class OverlayView : UserControl
{
    public static readonly StyledProperty<double> CardWidthProperty = AvaloniaProperty.Register<OverlayView, double>(nameof(CardWidth));
    public static readonly StyledProperty<double> CardHeightProperty = AvaloniaProperty.Register<OverlayView, double>(nameof(CardHeight));
    public static readonly StyledProperty<double> PanelMaxWidthProperty = AvaloniaProperty.Register<OverlayView, double>(nameof(PanelMaxWidth));
    public static readonly StyledProperty<double> PanelMaxHeightProperty = AvaloniaProperty.Register<OverlayView, double>(nameof(PanelMaxHeight));

    private const double MaxShare = 0.9;
    private const double CardHeightShare = 0.55;
    private const double Chrome = 80; // panel padding + gaps between cards

    /// <summary>The focused overlay button's content/parameter, kept across an overlay rebuild to restore focus.</summary>
    private string? _focusedKey;

    public OverlayView()
    {
        InitializeComponent();
        AddHandler(GotFocusEvent, OnGotFocus, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    public double CardWidth { get => GetValue(CardWidthProperty); set => SetValue(CardWidthProperty, value); }
    public double CardHeight { get => GetValue(CardHeightProperty); set => SetValue(CardHeightProperty, value); }
    public double PanelMaxWidth { get => GetValue(PanelMaxWidthProperty); set => SetValue(PanelMaxWidthProperty, value); }
    public double PanelMaxHeight { get => GetValue(PanelMaxHeightProperty); set => SetValue(PanelMaxHeightProperty, value); }

    private static string? FocusKey(Button button) => button.Content as string ?? button.CommandParameter as string;

    private void OnGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (e.NewFocusedElement is Button { } button && FocusKey(button) is { } key) _focusedKey = key;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is not OverlayViewModel overlay)
        {
            _focusedKey = null;
            return;
        }
        var preferred = _focusedKey;
        Dispatcher.UIThread.Post(() => FocusOverlay(overlay, preferred));
    }

    /// <summary>Posted: the overlay's buttons are realized after layout; keep focus off an open modal or disabled content.</summary>
    private void FocusOverlay(OverlayViewModel overlay, string? preferred)
    {
        if (!ReferenceEquals(DataContext, overlay)) return;
        if (!IsEffectivelyVisible || !IsEffectivelyEnabled) return;
        if (this.FindAncestorOfType<BoardView>()?.DataContext is BoardViewModel { Modal: not null }) return;
        var buttons = this.GetVisualDescendants().OfType<Button>()
            .Where(b => b.Focusable && b.IsEffectivelyEnabled && b.IsEffectivelyVisible).ToList();
        if (buttons.Count == 0) return;
        var target = preferred is null ? null : buttons.FirstOrDefault(b => FocusKey(b) == preferred);
        (target ?? buttons[0]).Focus(NavigationMethod.Tab);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (!double.IsInfinity(availableSize.Width) && !double.IsInfinity(availableSize.Height))
        {
            var count = DataContext is OverlayViewModel o ? Math.Max(1, o.Cards.Count + o.Items.Count) : 1;
            PanelMaxWidth = MaxShare * availableSize.Width;
            PanelMaxHeight = MaxShare * availableSize.Height;
            var width = Math.Min((PanelMaxWidth - Chrome) / count, CardHeightShare * availableSize.Height * BoardLayout.PlaneAspect);
            CardWidth = Math.Max(0, width);
            CardHeight = CardWidth / BoardLayout.PlaneAspect;
        }
        return base.MeasureOverride(availableSize);
    }
}
