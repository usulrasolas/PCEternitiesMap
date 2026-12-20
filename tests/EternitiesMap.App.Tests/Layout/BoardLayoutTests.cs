using Avalonia;
using EternitiesMap.App.Layout;
using EternitiesMap.Core.Geometry;

namespace EternitiesMap.App.Tests.Layout;

public class BoardLayoutTests
{
    private const double Top = 120;
    private const double Grid = 7 + 6 * BoardLayout.GapFraction;

    public static TheoryData<double, double> Sizes => new()
    {
        { 1280, 720 }, { 1920, 1080 }, { 3840, 2160 }, { 2560, 1080 },
        { 3440, 1440 }, { 800, 600 }, { 1080, 1920 }, { 768, 1366 },
    };

    [Theory, MemberData(nameof(Sizes))]
    public void Layout_CellsInsideBoard_NoOverlap(double w, double h)
    {
        var l = BoardLayout.Compute(w, h, Top);
        Assert.Equal(25, l.Cells.Count);
        Assert.Equal(Coord.Visible, l.Cells.Select(c => c.Cell).ToList());
        const double eps = 1e-6;
        foreach (var c in l.Cells)
        {
            Assert.True(c.X >= l.Board.X - eps && c.Y >= l.Board.Y - eps
                && c.X + c.Width <= l.Board.Right + eps && c.Y + c.Height <= l.Board.Bottom + eps,
                $"{c.Cell} outside board at {w}x{h}");
        }
        for (var i = 0; i < l.Cells.Count; i++)
            for (var j = i + 1; j < l.Cells.Count; j++)
            {
                var a = l.Cells[i]; var b = l.Cells[j];
                var overlap = a.X < b.X + b.Width - eps && b.X < a.X + a.Width - eps
                           && a.Y < b.Y + b.Height - eps && b.Y < a.Y + a.Height - eps;
                Assert.False(overlap, $"{a.Cell} overlaps {b.Cell} at {w}x{h}");
            }
    }

    [Theory, MemberData(nameof(Sizes))]
    public void Layout_OneDimensionIsTight(double w, double h)
    {
        var l = BoardLayout.Compute(w, h, Top);
        var totalW = l.CellWidth * Grid;
        var totalH = l.CellHeight * Grid;
        Assert.True(Math.Abs(totalW - l.Board.Width) <= 0.5 || Math.Abs(totalH - l.Board.Height) <= 0.5,
            $"neither dimension tight at {w}x{h}: {totalW} vs {l.Board.Width}, {totalH} vs {l.Board.Height}");
    }

    [Theory, MemberData(nameof(Sizes))]
    public void Layout_AspectIsPlaneAspect(double w, double h)
    {
        var l = BoardLayout.Compute(w, h, Top);
        Assert.Equal(BoardLayout.PlaneAspect, l.CellWidth / l.CellHeight, 9);
    }

    [Fact]
    public void Layout_Portrait_MovesPanelsToBottom()
    {
        var l = BoardLayout.Compute(1080, 1920, Top);
        Assert.True(l.SidePanelsAtBottom);
        Assert.Equal(0, l.LeftPanel.Width);
        Assert.Equal(0, l.LeftPanel.Height);
        Assert.Equal(0, l.RightPanel.Width);
        Assert.Equal(0, l.RightPanel.Height);
        Assert.InRange(l.BottomBar.Height, 260, 520);
        Assert.Equal(1080, l.BottomBar.Width);
    }

    [Fact]
    public void Layout_Landscape_UsesSidePanels()
    {
        var l = BoardLayout.Compute(1920, 1080, Top);
        Assert.False(l.SidePanelsAtBottom);
        Assert.Equal(307.2, l.LeftPanel.Width, 6);
        Assert.Equal(307.2, l.RightPanel.Width, 6);
        Assert.Equal(0, l.BottomBar.Height);
        Assert.Equal(1920 - 2 * 307.2, l.Board.Width, 6);
        Assert.Equal(1080 - Top, l.Board.Height, 6);
    }

    [Fact]
    public void Layout_1080p_MatchesLegacyScale()
    {
        var l = BoardLayout.Compute(1920, 1080, Top);
        Assert.InRange(l.CellHeight, 143 - 15, 143 + 15);
        Assert.Equal(l.CellHeight / 143.0, l.FontScale, 9);
    }

    [Theory, MemberData(nameof(Sizes))]
    public void Layout_CentreCellIsCurrentPlane(double w, double h)
    {
        var l = BoardLayout.Compute(w, h, Top);
        var c = l.Cells.Single(x => x.Cell == Coord.Origin);
        Assert.Equal(l.Board.X + l.Board.Width / 2, c.X + c.Width / 2, 0.5);
        Assert.Equal(l.Board.Y + l.Board.Height / 2, c.Y + c.Height / 2, 0.5);
    }

    private const double Inset = 24;

    private static IEnumerable<Rect> Regions(ScreenLayout l) =>
        new[] { l.Board, l.LeftPanel, l.RightPanel, l.BottomBar, l.TopBars }.Where(r => r.Width > 0 && r.Height > 0);

    [Theory, MemberData(nameof(Sizes))]
    public void Layout_Inset_EveryRegionAndCellKeepsTheMargin(double w, double h)
    {
        var l = BoardLayout.Compute(w, h, Top, Inset);
        const double eps = 1e-6;
        var rects = Regions(l).Concat(l.Cells.Select(c => new Rect(c.X, c.Y, c.Width, c.Height)));
        foreach (var r in rects)
            Assert.True(r.Left >= Inset - eps && r.Top >= Inset - eps && r.Right <= w - Inset + eps && r.Bottom <= h - Inset + eps,
                $"{r} closer than {Inset} to the edge of {w}x{h}");
    }

    /// <summary>Compute(W, H, t, i) is Compute(W − 2i, H − 2i, t) moved by (i, i): the inset changes nothing else.</summary>
    [Theory, MemberData(nameof(Sizes))]
    public void Layout_Inset_IsTheSmallerWindowTranslated(double w, double h)
    {
        var a = BoardLayout.Compute(w, h, Top, Inset);
        var b = BoardLayout.Compute(w - 2 * Inset, h - 2 * Inset, Top);
        var shift = new Vector(Inset, Inset);
        Assert.Equal(b.SidePanelsAtBottom, a.SidePanelsAtBottom);
        Assert.Equal(b.CellWidth, a.CellWidth, 9);
        Assert.Equal(b.CellHeight, a.CellHeight, 9);
        Assert.Equal(b.FontScale, a.FontScale, 9);
        Assert.Equal(b.Board.Translate(shift), a.Board);
        Assert.Equal(b.TopBars.Translate(shift), a.TopBars);
        Assert.Equal(b.LeftPanel.Translate(shift), a.LeftPanel);
        Assert.Equal(b.RightPanel.Translate(shift), a.RightPanel);
        Assert.Equal(b.BottomBar.Translate(shift), a.BottomBar);
        Assert.Equal(b.Cells.Select(c => c with { X = c.X + Inset, Y = c.Y + Inset }), a.Cells);
    }

    [Theory, MemberData(nameof(Sizes))]
    public void Layout_Inset_CellsInsideBoard_OneDimensionTight(double w, double h)
    {
        var l = BoardLayout.Compute(w, h, Top, Inset);
        const double eps = 1e-6;
        foreach (var c in l.Cells)
            Assert.True(c.X >= l.Board.X - eps && c.Y >= l.Board.Y - eps
                && c.X + c.Width <= l.Board.Right + eps && c.Y + c.Height <= l.Board.Bottom + eps, $"{c.Cell} outside board");
        Assert.True(Math.Abs(l.CellWidth * Grid - l.Board.Width) <= 0.5 || Math.Abs(l.CellHeight * Grid - l.Board.Height) <= 0.5);
    }

    [Theory]
    [InlineData(5000)]
    [InlineData(double.MaxValue)]
    public void Layout_HugeInset_DoesNotThrow(double inset)
    {
        var l = BoardLayout.Compute(800, 600, Top, inset);
        Assert.Equal(25, l.Cells.Count);
        Assert.True(l.CellWidth >= 0 && l.CellHeight >= 0);
    }
}
