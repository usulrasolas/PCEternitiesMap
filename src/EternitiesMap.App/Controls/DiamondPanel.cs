using Avalonia;
using Avalonia.Controls;
using EternitiesMap.App.Layout;
using EternitiesMap.Core.Geometry;

namespace EternitiesMap.App.Controls;

/// <summary>Where a child of <see cref="DiamondPanel"/> goes.</summary>
public enum DiamondRegion
{
    /// <summary>The whole panel (overlays, toasts, dialogs). The default.</summary>
    Fill,
    /// <summary>Tracker strip and status line across the top.</summary>
    TopBars,
    /// <summary>Persistent phenomena: left of the board, or the left part of the bottom bar in portrait.</summary>
    LeftPanel,
    /// <summary>Buttons and counters: right of the board, or the bottom bar in portrait.</summary>
    RightPanel,
    /// <summary>One board cell, chosen by <see cref="DiamondPanel.CellProperty"/>.</summary>
    Cell,
    /// <summary>The board area between the panels (in portrait: between the top bars and the bottom bar); toasts.</summary>
    Board,
}

/// <summary>
/// Lays out the whole board screen from one <see cref="BoardLayout.Compute"/> call on its own size, so the cells
/// and panels always come from the same geometry. In portrait the side panels share the bottom bar (the left
/// part only when the left panel has something to show).
/// </summary>
public sealed class DiamondPanel : Panel
{
    public static readonly AttachedProperty<DiamondRegion> RegionProperty =
        AvaloniaProperty.RegisterAttached<DiamondPanel, Control, DiamondRegion>("Region");

    public static readonly AttachedProperty<Coord> CellProperty =
        AvaloniaProperty.RegisterAttached<DiamondPanel, Control, Coord>("Cell");

    /// <summary>Share of the portrait bottom bar given to a visible left panel.</summary>
    public const double PortraitLeftShare = 0.35;

    /// <summary>Margin between the window edge and the board and panels, in px at the 1080p reference height (Space.Outer).</summary>
    public static readonly StyledProperty<double> InsetProperty =
        AvaloniaProperty.Register<DiamondPanel, double>(nameof(Inset));

    static DiamondPanel()
    {
        AffectsParentMeasure<DiamondPanel>(RegionProperty, CellProperty);
        AffectsMeasure<DiamondPanel>(InsetProperty);
    }

    /// <inheritdoc cref="InsetProperty"/>
    public double Inset { get => GetValue(InsetProperty); set => SetValue(InsetProperty, value); }

    /// <summary>The <see cref="Inset"/> for a window this tall: proportional to height / 1080, like the rest of the UI.</summary>
    public static double ScaledInset(double inset, double windowHeight) => Math.Round(inset * windowHeight / 1080.0);

    public static DiamondRegion GetRegion(Control c) => c.GetValue(RegionProperty);
    public static void SetRegion(Control c, DiamondRegion value) => c.SetValue(RegionProperty, value);
    public static Coord GetCell(Control c) => c.GetValue(CellProperty);
    public static void SetCell(Control c, Coord value) => c.SetValue(CellProperty, value);

    /// <summary>
    /// Height of the tracker strip + status line for a window this size. In portrait the status line is narrow and
    /// often wraps to its second line, so the bars get a little more (uncapped) height; the board is width-bound there.
    /// </summary>
    public static double TopBarsHeight(double windowWidth, double windowHeight) => windowWidth < windowHeight
        ? Math.Max(80, 0.12 * windowHeight)
        : Math.Clamp(0.11 * windowHeight, 80, 200);

    /// <summary>The geometry of the last layout pass; null before the first.</summary>
    public ScreenLayout? Layout { get; private set; }

    /// <summary>
    /// Raised during measure when the size (and so the geometry) changes; handlers may update sizes of children.
    /// It fires before any child is measured, so a handler that changes resources or properties of children
    /// (BoardView sets font/touch/glow sizes) only invalidates children that are about to be measured in this
    /// same pass; anything still invalid is picked up by the layout manager's next pass. The layout is cached
    /// per size, so the event fires once per size change and cannot loop.
    /// </summary>
    public event Action<ScreenLayout, Size>? LayoutChanged;

    private Size _laidOutFor;
    private double _insetFor = double.NaN;
    private bool _leftShownFor;

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = new Size(
            double.IsInfinity(availableSize.Width) ? Bounds.Width : availableSize.Width,
            double.IsInfinity(availableSize.Height) ? Bounds.Height : availableSize.Height);
        var layout = LayoutFor(size);
        foreach (var child in Children) child.Measure(RectFor(child, layout, size).Size);
        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var layout = LayoutFor(finalSize);
        foreach (var child in Children) child.Arrange(RectFor(child, layout, finalSize));
        return finalSize;
    }

    private ScreenLayout LayoutFor(Size size)
    {
        if (Layout is not null && size == _laidOutFor && Inset == _insetFor)
        {
            var leftShown = LeftPanelShown();
            if (leftShown != _leftShownFor)
            {
                _leftShownFor = leftShown;
                LayoutChanged?.Invoke(Layout, size);
            }
            return Layout;
        }
        _laidOutFor = size;
        _insetFor = Inset;
        _leftShownFor = LeftPanelShown();
        Layout = BoardLayout.Compute(size.Width, size.Height, TopBarsHeight(size.Width, size.Height), ScaledInset(Inset, size.Height));
        LayoutChanged?.Invoke(Layout, size);
        return Layout;
    }

    private Rect RectFor(Control child, ScreenLayout layout, Size size) => GetRegion(child) switch
    {
        DiamondRegion.TopBars => layout.TopBars,
        DiamondRegion.LeftPanel when layout.SidePanelsAtBottom => BottomLeft(layout),
        DiamondRegion.LeftPanel => layout.LeftPanel,
        DiamondRegion.RightPanel when layout.SidePanelsAtBottom => BottomRight(layout),
        DiamondRegion.RightPanel => layout.RightPanel,
        DiamondRegion.Cell => CellRect(layout, GetCell(child)),
        DiamondRegion.Board => layout.Board,
        _ => new Rect(size),
    };

    private bool LeftPanelShown() => Children.Any(c => GetRegion(c) == DiamondRegion.LeftPanel && c.IsVisible);

    private Rect BottomLeft(ScreenLayout layout)
    {
        var bar = layout.BottomBar;
        return bar.WithWidth(LeftPanelShown() ? bar.Width * PortraitLeftShare : 0);
    }

    private Rect BottomRight(ScreenLayout layout)
    {
        var left = BottomLeft(layout).Width;
        var bar = layout.BottomBar;
        return new Rect(bar.X + left, bar.Y, bar.Width - left, bar.Height);
    }

    private static Rect CellRect(ScreenLayout layout, Coord at)
    {
        foreach (var c in layout.Cells)
            if (c.Cell == at) return new Rect(c.X, c.Y, c.Width, c.Height);
        return default; // not a visible cell: nothing to show
    }
}
