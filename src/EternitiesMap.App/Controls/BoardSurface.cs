using Avalonia;
using Avalonia.Controls;
using EternitiesMap.App.Layout;
using EternitiesMap.Core.Geometry;

namespace EternitiesMap.App.Controls;

/// <summary>
/// The cells of the board in fit-to-board local coordinates. Arranges each <see cref="CardView"/> at the
/// rectangle <see cref="BoardLayout"/> computed (moved to the board area's origin); <see cref="BoardViewport"/>
/// applies the zoom/pan transform to this layer so the cells scale and move together.
/// </summary>
public sealed class BoardSurface : Panel
{
    private ScreenLayout? _layout;
    private Dictionary<Coord, Rect>? _cellRects;

    public BoardSurface()
    {
        // Exact positions: BoardLayout places cells on fractional pixels (see CardView).
        UseLayoutRounding = false;
    }

    /// <summary>The geometry of the last layout pass, relative to the board area's origin.</summary>
    public ScreenLayout? Layout
    {
        get => _layout;
        set
        {
            if (ReferenceEquals(_layout, value)) return;
            _layout = value;
            _cellRects = value?.Cells.ToDictionary(c => c.Cell,
                c => new Rect(c.X - value.Board.X, c.Y - value.Board.Y, c.Width, c.Height));
            InvalidateMeasure();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = new Size(
            double.IsInfinity(availableSize.Width) ? Bounds.Width : availableSize.Width,
            double.IsInfinity(availableSize.Height) ? Bounds.Height : availableSize.Height);
        foreach (var child in Children) child.Measure(RectFor(child).Size);
        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var child in Children) child.Arrange(RectFor(child));
        return finalSize;
    }

    private Rect RectFor(Control child) =>
        _cellRects is { } rects && rects.TryGetValue(DiamondPanel.GetCell(child), out var rect) ? rect : default;
}
