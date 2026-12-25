namespace EternitiesMap.App.Layout;

/// <summary>One star: its centre within the layer's tile, its opacity and its hue in degrees.</summary>
public sealed record Star(double X, double Y, byte Alpha, double Hue);

/// <summary>
/// Stars on a square tile of <paramref name="Tile"/> pixels that repeats across the sky. <paramref name="Depth"/> is
/// the fraction of the board's movement the layer follows; a <paramref name="Halo"/> puts a faint glow around each star.
/// </summary>
public sealed record StarLayer(int Tile, double Depth, double Radius, bool Halo, IReadOnlyList<Star> Stars);

/// <summary>A random sky, from the farthest layer to the nearest: dust, small, bright.</summary>
public sealed record Starfield(IReadOnlyList<StarLayer> Layers)
{
    private const double EdgeMargin = 6; // px: no star or halo is cut off at the edge of its tile
    private const double MinHue = 210;
    private const double MaxHue = 250;

    // The tile sizes are primes, so the combined pattern practically never repeats.
    public static Starfield Create(Random random) => new(
    [
        CreateLayer(random, tile: 701, count: 90, depth: 0.10, radius: 0.6, minAlpha: 70, maxAlpha: 130, halo: false),
        CreateLayer(random, tile: 853, count: 35, depth: 0.20, radius: 0.9, minAlpha: 130, maxAlpha: 190, halo: false),
        CreateLayer(random, tile: 997, count: 9, depth: 0.35, radius: 1.3, minAlpha: 190, maxAlpha: 250, halo: true),
    ]);

    /// <summary>How far a layer at <paramref name="depth"/> has moved, not wrapped. Whole pixels keep the stars sharp.</summary>
    public static double Offset(double shift, double depth) => Math.Round(shift * depth);

    /// <summary>The same offset wrapped into [-tile, 0), so a layer one tile larger than the window always covers it.</summary>
    public static double Wrap(double offset, int tile) => (offset % tile + tile) % tile - tile;

    private static StarLayer CreateLayer(Random random, int tile, int count, double depth, double radius,
                                         byte minAlpha, byte maxAlpha, bool halo)
    {
        double Between(double min, double max) => min + random.NextDouble() * (max - min);
        var stars = new Star[count];
        for (var i = 0; i < count; i++)
            stars[i] = new Star(Between(EdgeMargin, tile - EdgeMargin), Between(EdgeMargin, tile - EdgeMargin),
                (byte)random.Next(minAlpha, maxAlpha + 1), Between(MinHue, MaxHue));
        return new StarLayer(tile, depth, radius, halo, stars);
    }
}
