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
    private const double PanelBorderHorizontal = 2; // Border.panel: 1 px on each side
    private const double CardButtonBorderHorizontal = 2; // Button.card theme border: 1 px on each side
    private const double FallbackCardGap = 12; // Space.L
    private const double FitMargin = 1; // keeps rounding from producing a horizontal scrollbar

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

    /// <summary>
    /// A stable key for focus restoration: card id + role for zoom controls, the pick command parameter for
    /// overlay cards, and the label for footer buttons. Two merged cards' "+" or "Card details" buttons differ.
    /// </summary>
    private static string? FocusKey(Button button)
    {
        switch (button.DataContext)
        {
            case ZoomCard zoom:
                var role = (button.Content as string) switch
                {
                    "−" => "counter-minus",
                    "+" => "counter-plus",
                    "Card details" => "card-details",
                    var other => other ?? "button",
                };
                return $"zoom:{zoom.Card.Id}:{role}";
            case OverlayCard card:
                return "card:" + (button.CommandParameter as string ?? card.Card.Id);
            case OverlayButton footer:
                return "button:" + footer.Label;
            default:
                return button.Content as string ?? button.CommandParameter as string;
        }
    }

    /// <summary>Safe default: Stay for confirmations, Close for a zoom; otherwise the first focusable button.</summary>
    private static Button DefaultButton(OverlayViewModel overlay, List<Button> buttons)
    {
        if (overlay is ConfirmOverlay)
            return buttons.FirstOrDefault(b => b.DataContext is OverlayButton { Label: "Stay" })
                   ?? buttons.FirstOrDefault(b => b.Content as string == "Stay") ?? buttons[0];
        if (overlay is ZoomOverlay)
            return buttons.FirstOrDefault(b => b.DataContext is OverlayButton { Label: "Close" })
                   ?? buttons.FirstOrDefault(b => b.Content as string == "Close") ?? buttons[0];
        return buttons[0];
    }

    private void OnGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (e.NewFocusedElement is Button { } button && FocusKey(button) is { } key) _focusedKey = key;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        InvalidateMeasure(); // a different overlay may have a different card count / title
        if (DataContext is not OverlayViewModel overlay)
        {
            _focusedKey = null;
            return;
        }
        var preferred = _focusedKey;
        Dispatcher.UIThread.Post(() => FocusOverlay(overlay, preferred));
    }

    /// <summary>Focuses the current overlay's safe default button (synchronously when laid out, else posted).</summary>
    internal bool FocusDefault()
    {
        if (DataContext is not OverlayViewModel overlay) return false;
        _focusedKey = null;
        if (FocusOverlay(overlay, null)) return true;
        Dispatcher.UIThread.Post(() =>
        {
            if (!ReferenceEquals(DataContext, overlay)) return;
            _focusedKey = null;
            FocusOverlay(overlay, null);
        });
        return false;
    }

    /// <summary>Posted: the overlay's buttons are realized after layout; keep focus off an open modal or disabled content.</summary>
    private bool FocusOverlay(OverlayViewModel overlay, string? preferred)
    {
        if (!ReferenceEquals(DataContext, overlay)) return false;
        if (!IsEffectivelyVisible || !IsEffectivelyEnabled) return false;
        if (this.FindAncestorOfType<BoardView>()?.DataContext is BoardViewModel { Modal: not null }) return false;
        var buttons = this.GetVisualDescendants().OfType<Button>()
            .Where(b => b.Focusable && b.IsEffectivelyEnabled && b.IsEffectivelyVisible).ToList();
        if (buttons.Count == 0) return false;
        var target = preferred is null ? null : buttons.FirstOrDefault(b => FocusKey(b) == preferred);
        return (target ?? DefaultButton(overlay, buttons)).Focus(NavigationMethod.Tab);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (!double.IsInfinity(availableSize.Width) && !double.IsInfinity(availableSize.Height))
        {
            var count = DataContext is OverlayViewModel o ? Math.Max(1, o.Cards.Count + o.Items.Count) : 1;
            PanelMaxWidth = MaxShare * availableSize.Width;
            PanelMaxHeight = MaxShare * availableSize.Height;
            // The panel chrome is its border + padding + the horizontal gaps between cards, so the row fits
            // inside PanelMaxWidth without a horizontal scroll/clip for any card count.
            var padding = Resource("Pad.Dialog", new Thickness(20));
            var gap = Resource("Space.L", FallbackCardGap);
            var contentWidth = Math.Max(0, PanelMaxWidth - padding.Left - padding.Right - PanelBorderHorizontal);
            OverlayTitle.MaxWidth = contentWidth;
            var chrome = PanelBorderHorizontal + padding.Left + padding.Right
                         + CardButtonBorderHorizontal * count + gap * Math.Max(0, count - 1);
            var width = Math.Min(
                Math.Max(0, PanelMaxWidth - chrome - FitMargin) / count,
                CardHeightShare * availableSize.Height * BoardLayout.PlaneAspect);
            // Whole-pixel card widths keep layout rounding from rounding every button up and overflowing the row.
            CardWidth = Math.Floor(Math.Max(0, width));
            CardHeight = CardWidth / BoardLayout.PlaneAspect;
        }
        return base.MeasureOverride(availableSize);
    }

    private T Resource<T>(string key, T fallback)
    {
        if (this.TryFindResource(key, ActualThemeVariant, out var value) && value is T typed) return typed;
        if (Application.Current is { } app && app.TryGetResource(key, ActualThemeVariant, out value) && value is T appTyped)
            return appTyped;
        return fallback;
    }
}
