using EternitiesMap.Core.Geometry;

namespace EternitiesMap.Core.Tests.Geometry;

public class CoordTests
{
    [Fact]
    public void StaticLists_AreNotMutableArrays()
    {
        Assert.False(Coord.Orthogonals is Coord[]);
        Assert.False(Coord.Diagonals is Coord[]);
        Assert.False(Coord.Visible is Coord[]);
    }

    [Fact]
    public void Visible_Has25Cells_AllWithinDistance3()
    {
        Assert.Equal(25, Coord.Visible.Count);
        Assert.All(Coord.Visible, c => Assert.True(c.Distance <= 3));
        Assert.Equal(25, Coord.Visible.Distinct().Count());
    }

    [Fact]
    public void Visible_RowSizes_Are_1_3_5_7_5_3_1()
    {
        var sizes = Coord.Visible.GroupBy(c => c.Y).OrderByDescending(g => g.Key).Select(g => g.Count());
        Assert.Equal(new[] { 1, 3, 5, 7, 5, 3, 1 }, sizes);
    }

    [Fact]
    public void Visible_FirstIsTop_LastIsBottom()
    {
        Assert.Equal(new Coord(0, 3), Coord.Visible[0]);
        Assert.Equal(new Coord(0, -3), Coord.Visible[^1]);
    }

    [Fact]
    public void Orthogonals_And_Diagonals_HaveExpectedDistance()
    {
        Assert.All(Coord.Orthogonals, c => Assert.Equal(1, c.Distance));
        Assert.All(Coord.Diagonals, c => Assert.Equal(2, c.Distance));
        Assert.Equal(new Coord(0, 1), Coord.Orthogonals[0]);
    }

    [Theory]
    [InlineData(2, -1, 1, 1, -1, 2)]
    [InlineData(0, 0, 0, 0, 0, 0)]
    [InlineData(-3, 4, -3, 4, 5, -1)]
    [InlineData(5, 2, -2, 7, -4, 3)]
    [InlineData(-4, -4, 2, -3, 1, 1)]
    public void Subtracting_Target_MovesTargetToOrigin(int x, int y, int tx, int ty, int qx, int qy)
    {
        var target = new Coord(tx, ty);
        var p = new Coord(x, y);
        var q = new Coord(qx, qy);

        Assert.Equal(Coord.Origin, target - target);
        Assert.Equal(new Coord(x - tx, y - ty), p - target);
        Assert.Equal(new Coord(qx - tx, qy - ty), q - target);
        Assert.Equal(p - q, (p - target) - (q - target)); // offsets preserved
    }
}
