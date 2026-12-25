using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using EternitiesMap.App.Layout;
using EternitiesMap.Core.Geometry;

namespace EternitiesMap.App.Controls;

/// <summary>
/// The clipped board area. Hosts a <see cref="BoardSurface"/> with the cells and owns the board view's zoom/pan:
/// wheel and pinch zoom around the pointer, drag pans (a click that never passes the drag threshold is left to the
/// cells so tapping a card still works), and pan/zoom are clamped so the grid always covers the board area.
/// Panels, toasts and overlays are siblings outside this control and never transform.
/// </summary>
public sealed class BoardViewport : Panel
{
    public const double MinZoom = 1.0;
    public const double MaxZoom = 4.0;
    private const double DragThreshold = 6; // px: below this a press is a click/tap, not a pan
    private const double TouchDragThreshold = 12; // px: a finger slides further than a mouse during an intended tap

    private readonly MatrixTransform _transform = new();
    private ScreenLayout? _layout;
    private Rect _content;
    private bool _hasLayout;
    private TopLevel? _topLevel;

    // Drag state: the press position is kept until the threshold is crossed, then the pointer is captured.
    private IPointer? _pressPointer;
    private Point _pressPoint;
    private Vector _dragStartPan;
    private bool _dragging;

    // Pinch state: PinchEventArgs.Scale is cumulative since the gesture began.
    private bool _pinching;
    private double _pinchStartZoom;
    private Vector _pinchStartPan;
    private Point _pinchOrigin;
    private Point _pinchAnchor;

    public BoardViewport()
    {
        ClipToBounds = true;
        UseLayoutRounding = false;
        Background = Brushes.Transparent; // hit-testable across the board area, including gaps between cards
        Surface = new BoardSurface { RenderTransformOrigin = RelativePoint.TopLeft, RenderTransform = _transform };
        Children.Add(Surface);
        GestureRecognizers.Add(new PinchGestureRecognizer());
        AddHandler(PointerPressedEvent, OnPointerPressed, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerCaptureLostEvent, OnPointerCaptureLost);
        AddHandler(PointerWheelChangedEvent, OnPointerWheelChanged, RoutingStrategies.Bubble);
        Pinch += OnPinch;
        PinchEnded += OnPinchEnded;
    }

    public BoardSurface Surface { get; }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        if (_topLevel is not { } topLevel) return;
        // Listen in the tunnel on the window: a pending press that starts in the board and crosses into a sibling
        // panel before the drag threshold must still pan (the board never sees moves outside itself).
        topLevel.AddHandler(PointerMovedEvent, OnPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        topLevel.AddHandler(PointerReleasedEvent, OnPointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_topLevel is { } topLevel)
        {
            topLevel.RemoveHandler(PointerMovedEvent, OnPointerMoved);
            topLevel.RemoveHandler(PointerReleasedEvent, OnPointerReleased);
        }
        _topLevel = null;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>Current zoom (1 = fit-to-window, up to <see cref="MaxZoom"/>).</summary>
    public double Zoom { get; private set; } = MinZoom;

    /// <summary>Translation in board-area pixels applied after scaling (origin = board area's top-left).</summary>
    public Vector Pan { get; private set; }

    /// <summary>Raised after <see cref="Zoom"/>, <see cref="Pan"/> or <see cref="Layout"/> was set.</summary>
    public event Action? ViewChanged;

    /// <summary>How far the view moves the sky: it follows a pan, and zooming about the centre leaves it in place.</summary>
    public Vector SkyShift
    {
        get
        {
            var size = _layout?.Board.Size ?? Bounds.Size;
            return Pan + new Vector(size.Width, size.Height) * ((Zoom - 1) / 2);
        }
    }

    /// <summary>
    /// The board geometry for the current window size. Setting it re-clamps the view so a resize can never leave
    /// the grid off-screen.
    /// </summary>
    public ScreenLayout? Layout
    {
        get => _layout;
        set
        {
            if (ReferenceEquals(_layout, value)) return;
            _layout = value;
            _hasLayout = value is not null;
            _content = value is null ? default : ContentBounds(value);
            Surface.Layout = value;
            if (_hasLayout)
            {
                Zoom = Math.Clamp(Zoom, MinZoom, MaxZoom);
                Pan = ClampPan(Pan, Zoom);
            }
            ApplyTransform();
        }
    }

    /// <summary>Zooms by <paramref name="factor"/> keeping the content point under <paramref name="point"/> fixed.</summary>
    public void ZoomAt(Point point, double factor)
    {
        if (factor <= 0 || double.IsNaN(factor)) return;
        var zoom = Math.Clamp(Zoom * factor, MinZoom, MaxZoom);
        if (zoom == Zoom) return;
        // p = c * zoom + pan  =>  c = (p - pan) / zoom; keep c under p: pan' = p - c * zoom'.
        var ratio = zoom / Zoom;
        var pan = new Vector(point.X - (point.X - Pan.X) * ratio, point.Y - (point.Y - Pan.Y) * ratio);
        SetView(zoom, pan);
    }

    /// <summary>Moves the view by a screen-pixel delta, clamped to the board area.</summary>
    public void PanBy(Vector delta) => SetView(Zoom, Pan + delta);

    /// <summary>Returns to the fit-to-window layout (zoom 1, no pan).</summary>
    public void ResetView()
    {
        CancelDrag();
        _pinching = false;
        SetView(MinZoom, default);
    }

    /// <summary>Pans the view minimally so a cell is inside the board area (when its zoomed size fits).</summary>
    public void EnsureCellVisible(Coord cell)
    {
        if (!_hasLayout || _layout is not { } layout) return;
        CellRect? target = null;
        foreach (var c in layout.Cells)
        {
            if (c.Cell != cell) continue;
            target = c;
            break;
        }
        if (target is not { } cellRect) return;
        var rect = new Rect(cellRect.X - layout.Board.X, cellRect.Y - layout.Board.Y, cellRect.Width, cellRect.Height);
        var viewport = layout.Board.Size;
        var pan = new Vector(
            EnsureAxisVisible(Pan.X, rect.X, rect.Right, Zoom, viewport.Width),
            EnsureAxisVisible(Pan.Y, rect.Y, rect.Bottom, Zoom, viewport.Height));
        if (pan != Pan) SetView(Zoom, pan);
    }

    private static double EnsureAxisVisible(double pan, double start, double end, double zoom, double viewport)
    {
        var scaledStart = start * zoom;
        var scaledEnd = end * zoom;
        if (scaledEnd - scaledStart >= viewport) return viewport / 2 - (scaledStart + scaledEnd) / 2;
        return Math.Clamp(pan, -scaledStart, viewport - scaledEnd);
    }

    private void SetView(double zoom, Vector pan)
    {
        Zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        Pan = ClampPan(pan, Zoom);
        ApplyTransform();
    }

    private void ApplyTransform()
    {
        _transform.Matrix = new Matrix(Zoom, 0, 0, Zoom, Pan.X, Pan.Y);
        ViewChanged?.Invoke();
    }

    private Vector ClampPan(Vector pan, double zoom)
    {
        if (!_hasLayout || _layout is not { } layout) return pan;
        var viewport = layout.Board.Size;
        return new Vector(
            ClampAxis(pan.X, zoom, _content.X, _content.Right, viewport.Width),
            ClampAxis(pan.Y, zoom, _content.Y, _content.Bottom, viewport.Height));
    }

    /// <summary>
    /// Clamp one axis: while the scaled grid is larger than the board area it may pan until its edges reach the
    /// area's edges (no blank gap, no card lost); while smaller it stays centred.
    /// </summary>
    private static double ClampAxis(double pan, double zoom, double start, double end, double viewport)
    {
        var scaledStart = start * zoom;
        var scaledEnd = end * zoom;
        if (scaledEnd - scaledStart <= viewport)
            return viewport / 2 - (scaledStart + scaledEnd) / 2;
        return Math.Clamp(pan, viewport - scaledEnd, -scaledStart);
    }

    private static Rect ContentBounds(ScreenLayout layout)
    {
        if (layout.Cells.Count == 0) return new Rect(0, 0, layout.Board.Width, layout.Board.Height);
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var cell in layout.Cells)
        {
            minX = Math.Min(minX, cell.X); minY = Math.Min(minY, cell.Y);
            maxX = Math.Max(maxX, cell.X + cell.Width); maxY = Math.Max(maxY, cell.Y + cell.Height);
        }
        return new Rect(minX - layout.Board.X, minY - layout.Board.Y, maxX - minX, maxY - minY);
    }

    // ---- Layout: the viewport fills the board region and the surface fills the viewport. ----

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = new Size(
            double.IsInfinity(availableSize.Width) ? Bounds.Width : availableSize.Width,
            double.IsInfinity(availableSize.Height) ? Bounds.Height : availableSize.Height);
        Surface.Measure(size);
        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Surface.Arrange(new Rect(finalSize));
        return finalSize;
    }

    // ---- Wheel / pinch zoom ----

    private void OnPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (e.Delta.Y == 0) return;
        // One notch is 1.0 in Avalonia; fractional deltas (trackpads) zoom proportionally.
        ZoomAt(e.GetPosition(this), Math.Pow(1.1, e.Delta.Y));
        e.Handled = true;
    }

    private void OnPinch(object? sender, PinchEventArgs e)
    {
        if (!_pinching)
        {
            _pinching = true;
            CancelDrag();
            _pinchStartZoom = Zoom;
            _pinchStartPan = Pan;
            _pinchOrigin = e.ScaleOrigin;
            _pinchAnchor = new Point(
                (_pinchOrigin.X - _pinchStartPan.X) / _pinchStartZoom,
                (_pinchOrigin.Y - _pinchStartPan.Y) / _pinchStartZoom);
        }
        var zoom = Math.Clamp(_pinchStartZoom * e.Scale, MinZoom, MaxZoom);
        // The anchor content point stays under the current midpoint, so moving both fingers pans while zooming.
        var pan = new Vector(e.ScaleOrigin.X - _pinchAnchor.X * zoom, e.ScaleOrigin.Y - _pinchAnchor.Y * zoom);
        SetView(zoom, pan);
        e.Handled = true;
    }

    private void OnPinchEnded(object? sender, PinchEndedEventArgs e) => _pinching = false;

    // ---- Drag pan (click without drag falls through to the cell's Tapped) ----

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_pinching) return;
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed) return;
        if (_pressPointer is not null)
        {
            // A second contact starts a pinch; the first pointer must not pan.
            CancelDrag();
            return;
        }
        _pressPointer = e.Pointer;
        _pressPoint = point.Position;
        _dragStartPan = Pan;
        _dragging = false;
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_pinching || _pressPointer is null || !ReferenceEquals(_pressPointer, e.Pointer)) return;
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed)
        {
            CancelDrag();
            return;
        }
        var position = point.Position;
        if (!_dragging)
        {
            var delta = position - _pressPoint;
            var threshold = e.Pointer.Type == PointerType.Touch ? TouchDragThreshold : DragThreshold;
            if (Math.Abs(delta.X) < threshold && Math.Abs(delta.Y) < threshold) return;
            // Nothing to pan (e.g. fit-to-window zoom): leave the pointer alone so the press can still end as a tap
            // on the card instead of being captured by a drag that cannot move anything.
            if (ClampPan(_dragStartPan + delta, Zoom) == Pan) return;
            _dragging = true;
            e.Pointer.Capture(this);
        }
        SetView(Zoom, _dragStartPan + (position - _pressPoint));
        e.Handled = true;
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!ReferenceEquals(_pressPointer, e.Pointer)) return;
        var dragged = _dragging;
        _pressPointer = null;
        _dragging = false;
        if (dragged) e.Handled = true;
    }

    private void OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (ReferenceEquals(_pressPointer, e.Pointer))
        {
            _pressPointer = null;
            _dragging = false;
        }
    }

    private void CancelDrag()
    {
        if (_dragging && _pressPointer is { } pointer && ReferenceEquals(pointer.Captured, this))
            pointer.Capture(null);
        _pressPointer = null;
        _dragging = false;
    }
}
