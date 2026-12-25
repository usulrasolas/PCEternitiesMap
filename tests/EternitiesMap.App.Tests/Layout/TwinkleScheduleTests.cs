using Avalonia;
using EternitiesMap.App.Layout;

namespace EternitiesMap.App.Tests.Layout;

public class TwinkleScheduleTests
{
    private const double Step = 1.0 / 15;
    private static readonly Size Screen = new(1920, 1080);

    private sealed record Run(Starfield Sky, List<Twinkle> Started, List<int> LitCounts);

    /// <summary>Steps a schedule for <paramref name="seconds"/>; <paramref name="onStart"/> sees each new twinkle with the shift of its step.</summary>
    private static Run Simulate(int seed, double seconds, Size area, Func<double, Vector>? shiftAt = null, Action<Twinkle, Vector>? onStart = null)
    {
        var random = new Random(seed);
        var sky = Starfield.Create(random);
        var schedule = new TwinkleSchedule(sky, random);
        var run = new Run(sky, [], []);
        var before = new HashSet<Twinkle>(ReferenceEqualityComparer.Instance);
        for (var i = 1; i * Step <= seconds; i++)
        {
            var shift = shiftAt?.Invoke(i * Step) ?? default;
            schedule.Advance(i * Step, area, shift);
            foreach (var twinkle in schedule.Lit.Where(t => !before.Contains(t)))
            {
                run.Started.Add(twinkle);
                onStart?.Invoke(twinkle, shift);
            }
            before = new HashSet<Twinkle>(schedule.Lit, ReferenceEqualityComparer.Instance);
            run.LitCounts.Add(schedule.Lit.Count);
            Assert.Equal(schedule.Lit.Count, schedule.Lit.Select(t => (t.Star, t.X, t.Y)).Distinct().Count()); // no copy glows twice
        }
        return run;
    }

    private static (double Mean, double Deviation) Statistics(IReadOnlyCollection<double> values)
    {
        var mean = values.Average();
        return (mean, Math.Sqrt(values.Average(v => (v - mean) * (v - mean))));
    }

    [Theory, InlineData(1), InlineData(2), InlineData(3)]
    public void Starts_AreIndependent_AtTheDesignedRate(int seed)
    {
        const double seconds = 4000;
        var run = Simulate(seed, seconds, Screen);

        Assert.InRange(run.Started.Count / seconds, 2.5 * 0.95, 2.5 * 1.05);
        var starts = run.Started.Select(t => t.Start).Order().ToList();
        var (mean, deviation) = Statistics(starts.Zip(starts.Skip(1), (a, b) => b - a).ToList());
        Assert.InRange(deviation / mean, 0.9, 1.1); // exponential gaps; an even beat gives 0, groups give more than 1

        // Whether a star ends does not matter either: starts are as likely just after an end as at any other time.
        var ends = run.Started.Select(t => t.Start + t.Duration).Where(e => e < seconds - 1).ToList();
        var followed = ends.Count(e => starts.BinarySearch(e) is var i && (i < 0 ? ~i : i) is var next
            && next < starts.Count && starts[next] - e < 0.1);
        Assert.InRange(followed / (double)ends.Count, 1 - Math.Exp(-0.25) - 0.03, 1 - Math.Exp(-0.25) + 0.03);
    }

    [Theory, InlineData(1), InlineData(2), InlineData(3)]
    public void LitCount_Varies_AroundFive_AndNeverExceedsTheLimit(int seed)
    {
        var counts = Simulate(seed, 4000, Screen).LitCounts;
        Assert.True(counts.Max() <= 16);
        Assert.InRange(counts.Average(), 4, 6);
        Assert.True(counts.Distinct().Count() >= 6);
    }

    [Fact]
    public void Twinkles_HaveTheDesignedDurationsPeaksSizesAndLayers()
    {
        var run = Simulate(4, 4000, Screen);
        Assert.All(run.Started, t =>
        {
            Assert.InRange(t.Duration, 0.6, 5);
            Assert.InRange(t.PeakAt, 0.2, 0.6);
            Assert.InRange(t.Peak, 0.35, 1);
            Assert.InRange(t.Radius - 1.5 * t.Layer.Radius, 2.5 - 1e-9, 4 + 1e-9);
        });
        // 0.6 s + an exponential with mean 1.4 s cut at 4.4 s.
        Assert.InRange(run.Started.Average(t => t.Duration), 1.85, 2.03);
        double[] shares = [0.45, 0.36, 0.19];
        for (var i = 0; i < shares.Length; i++)
            Assert.InRange(run.Started.Count(t => t.Layer == run.Sky.Layers[i]) / (double)run.Started.Count, shares[i] - 0.03, shares[i] + 0.03);
    }

    [Fact]
    public void Twinkles_AreCopiesOfTheSkysStars_OnScreenWhenTheyStart()
    {
        var copies = new HashSet<(double, double)>();
        var run = Simulate(5, 1000, Screen, time => new Vector(37 * time, -23 * time), (t, shift) =>
        {
            Assert.InRange(t.X + Starfield.Offset(shift.X, t.Layer.Depth), 0, Screen.Width);
            Assert.InRange(t.Y + Starfield.Offset(shift.Y, t.Layer.Depth), 0, Screen.Height);
            var tiles = new Vector((t.X - t.Star.X) / t.Layer.Tile, (t.Y - t.Star.Y) / t.Layer.Tile);
            Assert.Equal(Math.Round(tiles.X), tiles.X, 1e-9);
            Assert.Equal(Math.Round(tiles.Y), tiles.Y, 1e-9);
            copies.Add((Math.Round(tiles.X), Math.Round(tiles.Y)));
        });
        Assert.All(run.Started, t =>
        {
            Assert.Contains(t.Layer, run.Sky.Layers);
            Assert.Contains(t.Star, t.Layer.Stars);
        });
        Assert.True(copies.Count > 4, "only a few of the repeated tiles twinkle");
    }

    [Fact]
    public void WindowSmallerThanATile_TwinklesAtTheSameRate()
    {
        const double seconds = 2000;
        var run = Simulate(6, seconds, new Size(640, 480));
        Assert.InRange(run.Started.Count / seconds, 2.5 * 0.95, 2.5 * 1.05);
    }

    [Fact]
    public void FewStarsOnScreen_NeverGlowTwice()
    {
        var most = Simulate(7, 1000, new Size(90, 60)).LitCounts.Max(); // Simulate checks that lit copies are distinct
        Assert.InRange(most, 1, 5);
    }

    [Fact]
    public void Opacity_RisesFromZeroToThePeak_AndFallsBackSmoothly()
    {
        var sky = Starfield.Create(new Random(1));
        var twinkle = new Twinkle(sky.Layers[0], sky.Layers[0].Stars[0], 0, 0, Start: 10, Duration: 2, PeakAt: 0.25, Peak: 0.8, Radius: 3);
        Assert.Equal(0, twinkle.OpacityAt(0));
        Assert.Equal(0, twinkle.OpacityAt(10));
        Assert.Equal(0.4, twinkle.OpacityAt(10.25), 1e-9); // smoothstep: half-way up at half the rise
        Assert.True(twinkle.OpacityAt(10.05) < 0.8 * 0.05 / 0.5);
        Assert.Equal(0.8, twinkle.OpacityAt(10.5), 1e-9);
        Assert.Equal(0.4, twinkle.OpacityAt(11.25), 1e-9);
        Assert.Equal(0, twinkle.OpacityAt(12));
        Assert.Equal(0, twinkle.OpacityAt(99));
    }

    [Theory, InlineData(0, 0), InlineData(0, 500), InlineData(500, 0)]
    public void ZeroSizeArea_LightsNothing(double width, double height) =>
        Assert.Empty(Simulate(1, 60, new Size(width, height)).Started);

    [Fact]
    public void LongStep_DoesNotCatchUpWithABurst()
    {
        var starts = 0;
        for (var seed = 0; seed < 200; seed++)
        {
            var random = new Random(seed);
            var schedule = new TwinkleSchedule(Starfield.Create(random), random);
            schedule.Advance(600, Screen, default);
            Assert.All(schedule.Lit, t => Assert.InRange(t.Start, 600 - 0.25, 600));
            starts += schedule.Lit.Count;
        }
        Assert.InRange(starts / 200.0, 0.25 * 2.5 - 0.2, 0.25 * 2.5 + 0.2); // as many as in 0.25 s
    }
}
