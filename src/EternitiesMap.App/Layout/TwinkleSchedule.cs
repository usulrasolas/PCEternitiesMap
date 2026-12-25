using Avalonia;

namespace EternitiesMap.App.Layout;

/// <summary>
/// One star copy brightening once. <paramref name="X"/> and <paramref name="Y"/> are its position with the layer's
/// unwrapped offset at zero, so on screen it is at X + Starfield.Offset(shift, layer.Depth). Times are in seconds;
/// <paramref name="PeakAt"/> is the fraction of the duration at which <paramref name="Peak"/>, the highest opacity, is reached.
/// </summary>
public sealed record Twinkle(StarLayer Layer, Star Star, double X, double Y,
                             double Start, double Duration, double PeakAt, double Peak, double Radius)
{
    /// <summary>A smoothstep rise and fall; 0 outside the twinkle's time.</summary>
    public double OpacityAt(double seconds)
    {
        var at = (seconds - Start) / Duration;
        if (at is <= 0 or >= 1) return 0;
        var level = at < PeakAt ? at / PeakAt : (1 - at) / (1 - PeakAt);
        return Peak * level * level * (3 - 2 * level);
    }
}

/// <summary>
/// Decides when which stars twinkle. The gaps between starts are exponential, whatever is already lit (a Poisson
/// process), so every star starts independently of the others.
/// </summary>
public sealed class TwinkleSchedule(Starfield sky, Random random)
{
    public const int MaxLit = 16; // the compositor's limit of separately redrawn rectangles
    public const double Rate = 2.5; // starts per second

    /// <summary>A longer step (a stalled UI thread) counts as this many seconds: it must not light a burst of stars.</summary>
    internal const double MaxStep = 0.25;

    private const double MinDuration = 0.6;
    private const double MeanExtraDuration = 1.4;
    private const double MaxDuration = 5;

    private static readonly double[] LayerShares = [0.45, 0.36, 0.19]; // dust, small, bright

    private readonly List<Twinkle> _lit = [];
    private double _next = Exponential(random, 1 / Rate);

    public IReadOnlyList<Twinkle> Lit => _lit;

    /// <summary>Drops the twinkles that have ended and starts those that are due.</summary>
    /// <param name="seconds">The running time so far, paused time excluded.</param>
    public void Advance(double seconds, Size area, Vector shift)
    {
        _lit.RemoveAll(t => t.Start + t.Duration <= seconds);
        // The gaps have no memory, so starts missed in a long step can be dropped by drawing a new gap.
        if (_next < seconds - MaxStep) _next = seconds - MaxStep + Exponential(random, 1 / Rate);
        for (; _next <= seconds; _next += Exponential(random, 1 / Rate))
            if (_lit.Count < MaxLit) Light(_next, area, shift);
    }

    private void Light(double start, Size area, Vector shift)
    {
        var choices = sky.Layers.Zip(LayerShares, (layer, share) => (Layer: layer, Share: share, Copies: UnlitCopies(layer, area, shift)))
            .Where(c => c.Copies.Count > 0).ToList();
        if (choices.Count == 0) return;
        var roll = random.NextDouble() * choices.Sum(c => c.Share);
        var chosen = choices[^1];
        foreach (var choice in choices)
        {
            if (roll < choice.Share)
            {
                chosen = choice;
                break;
            }
            roll -= choice.Share;
        }
        var (star, x, y) = chosen.Copies[random.Next(chosen.Copies.Count)];
        _lit.Add(new Twinkle(chosen.Layer, star, x, y, start,
            Duration: Math.Min(MaxDuration, MinDuration + Exponential(random, MeanExtraDuration)),
            PeakAt: Between(0.2, 0.6), Peak: Between(0.35, 1), Radius: Between(2.5, 4) + 1.5 * chosen.Layer.Radius));
    }

    /// <summary>The layer's star copies whose centre is on screen and that do not glow already.</summary>
    private List<(Star Star, double X, double Y)> UnlitCopies(StarLayer layer, Size area, Vector shift)
    {
        var copies = from star in layer.Stars
                     from x in Positions(star.X, layer.Tile, Starfield.Offset(shift.X, layer.Depth), area.Width)
                     from y in Positions(star.Y, layer.Tile, Starfield.Offset(shift.Y, layer.Depth), area.Height)
                     where !_lit.Any(t => ReferenceEquals(t.Star, star) && t.X == x && t.Y == y)
                     select (star, x, y);
        return copies.ToList();
    }

    /// <summary>
    /// Along one axis: <paramref name="at"/> + whole tiles, wherever that is within [0, length) once moved by
    /// <paramref name="offset"/>. Always computed from the tile's number, so the same copy has exactly the same position.
    /// </summary>
    private static IEnumerable<double> Positions(double at, int tile, double offset, double length)
    {
        for (var n = Math.Ceiling((-offset - at) / tile); at + n * tile + offset < length; n++)
            yield return at + n * tile;
    }

    private double Between(double min, double max) => min + random.NextDouble() * (max - min);

    private static double Exponential(Random random, double mean) => -mean * Math.Log(1 - random.NextDouble());
}
