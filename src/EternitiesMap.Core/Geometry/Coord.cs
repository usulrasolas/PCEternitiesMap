namespace EternitiesMap.Core.Geometry;

/// <summary>A map cell. Current plane at origin, y up.</summary>
public readonly record struct Coord(int X, int Y)
{
    public static readonly Coord Origin = new(0, 0);

    /// <summary>Manhattan distance from the origin: |X|+|Y|.</summary>
    public int Distance => Math.Abs(X) + Math.Abs(Y);

    public static Coord operator +(Coord a, Coord b) => new(a.X + b.X, a.Y + b.Y);
    public static Coord operator -(Coord a, Coord b) => new(a.X - b.X, a.Y - b.Y);

    /// <summary>N, S, E, W in that order.</summary>
    public static IReadOnlyList<Coord> Orthogonals { get; } =
        Array.AsReadOnly([new Coord(0, 1), new Coord(0, -1), new Coord(1, 0), new Coord(-1, 0)]);

    public static IReadOnlyList<Coord> Diagonals { get; } =
        Array.AsReadOnly([new Coord(1, 1), new Coord(-1, 1), new Coord(1, -1), new Coord(-1, -1)]);

    /// <summary>All cells with Distance &lt;= 3, ordered Y descending then X ascending.</summary>
    public static IReadOnlyList<Coord> Visible { get; } = Array.AsReadOnly(BuildVisible());

    private static Coord[] BuildVisible()
    {
        var list = new List<Coord>(25);
        for (var y = 3; y >= -3; y--)
        {
            var half = 3 - Math.Abs(y);
            for (var x = -half; x <= half; x++) list.Add(new Coord(x, y));
        }
        return list.ToArray();
    }
}
