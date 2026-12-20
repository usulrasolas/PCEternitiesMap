using Avalonia;
using Avalonia.Controls;
using EternitiesMap.App.Layout;
using EternitiesMap.App.ViewModels;

namespace EternitiesMap.App.Views;

/// <summary>
/// Sizes the overlay from the space it covers: the panel at most 90% of it, the cards side by side with the
/// plane aspect, as large as fits (at most <see cref="CardHeightShare"/> of the height, leaving room for the
/// title, counters and buttons).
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

    public OverlayView() => InitializeComponent();

    public double CardWidth { get => GetValue(CardWidthProperty); set => SetValue(CardWidthProperty, value); }
    public double CardHeight { get => GetValue(CardHeightProperty); set => SetValue(CardHeightProperty, value); }
    public double PanelMaxWidth { get => GetValue(PanelMaxWidthProperty); set => SetValue(PanelMaxWidthProperty, value); }
    public double PanelMaxHeight { get => GetValue(PanelMaxHeightProperty); set => SetValue(PanelMaxHeightProperty, value); }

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
