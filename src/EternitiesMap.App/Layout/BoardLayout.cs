using Avalonia;
using EternitiesMap.Core.Geometry;

namespace EternitiesMap.App.Layout;

public readonly record struct CellRect(Coord Cell, double X, double Y, double Width, double Height);

public sealed record ScreenLayout(bool SidePanelsAtBottom, Rect Board, Rect LeftPanel, Rect RightPanel, Rect BottomBar,
                                  IReadOnlyList<CellRect> Cells, double CellWidth, double CellHeight, double FontScale, Rect TopBars);

public static class BoardLayout
{
    public const double PlaneAspect = 88.0 / 63.0;
    public const double GapFraction = 0.04;

    /// <summary>
    /// Computes the screen regions and the 25 visible cell rectangles. <paramref name="inset"/> keeps an even margin
    /// between all of them and the window edge.
    /// <para>
    /// Cell size derivation. Let k = <see cref="GapFraction"/>, r = <see cref="PlaneAspect"/>, cell width w,
    /// cell height h = w / r, horizontal gap g = k·w, vertical gap g_v = k·h.
    /// Total grid width is 7w + 6g = w(7 + 6k). Total grid height is 7h + 6k·h = h(7 + 6k) = (w / r)(7 + 6k).
    /// Width fits the board area W iff w ≤ W / (7 + 6k); height fits H iff w ≤ r·H / (7 + 6k).
    /// The largest w satisfying both is w = min(W, r·H) / (7 + 6k). The grid is centred in the board area.
    /// </para>
    /// </summary>
    public static ScreenLayout Compute(double windowWidth, double windowHeight, double topBarsHeight, double inset = 0)
    {
        if (inset <= 0) return ComputeInside(windowWidth, windowHeight, topBarsHeight);
        // Everything is laid out in the window minus an even margin, then moved back by the margin.
        var inner = ComputeInside(Math.Max(0, windowWidth - 2 * inset), Math.Max(0, windowHeight - 2 * inset), topBarsHeight);
        Rect Move(Rect r) => r.Translate(new Vector(inset, inset));
        return inner with
        {
            Board = Move(inner.Board), LeftPanel = Move(inner.LeftPanel), RightPanel = Move(inner.RightPanel),
            BottomBar = Move(inner.BottomBar), TopBars = Move(inner.TopBars),
            Cells = inner.Cells.Select(c => c with { X = c.X + inset, Y = c.Y + inset }).ToList(),
        };
    }

    private static ScreenLayout ComputeInside(double windowWidth, double windowHeight, double topBarsHeight)
    {
        var atBottom = windowWidth < windowHeight;
        var contentHeight = Math.Max(0, windowHeight - topBarsHeight);
        Rect board, left = default, right = default, bottom = default;
        if (atBottom)
        {
            var barH = Math.Min(Math.Clamp(0.22 * windowHeight, 260, 520), contentHeight);
            board = new Rect(0, topBarsHeight, windowWidth, contentHeight - barH);
            bottom = new Rect(0, windowHeight - barH, windowWidth, barH);
        }
        else
        {
            var panelW = Math.Min(Math.Clamp(0.16 * windowWidth, 220, 420), windowWidth / 2);
            left = new Rect(0, topBarsHeight, panelW, contentHeight);
            right = new Rect(windowWidth - panelW, topBarsHeight, panelW, contentHeight);
            board = new Rect(panelW, topBarsHeight, windowWidth - 2 * panelW, contentHeight);
        }

        var span = 7 + 6 * GapFraction;
        var w = Math.Min(board.Width, PlaneAspect * board.Height) / span;
        var h = w / PlaneAspect;
        var gapX = GapFraction * w;
        var gapY = GapFraction * h;
        var originX = board.X + (board.Width - w * span) / 2;
        var originY = board.Y + (board.Height - h * span) / 2;

        var cells = new List<CellRect>(Coord.Visible.Count);
        foreach (var c in Coord.Visible)
        {
            var col = c.X + 3;
            var row = 3 - c.Y;
            cells.Add(new CellRect(c, originX + col * (w + gapX), originY + row * (h + gapY), w, h));
        }
        return new ScreenLayout(atBottom, board, left, right, bottom, cells, w, h, h / 143.0, new Rect(0, 0, windowWidth, topBarsHeight));
    }
}
