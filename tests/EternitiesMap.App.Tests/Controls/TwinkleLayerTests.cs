using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Rendering;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EternitiesMap.App.Controls;
using EternitiesMap.App.Layout;

namespace EternitiesMap.App.Tests.Controls;

public class TwinkleLayerTests
{
    private static readonly TimeSpan Step = TimeSpan.FromSeconds(1.0 / 15);

    private static (Window Window, VoidBackdrop Backdrop) Show(int seed = 1, bool twinkling = true)
    {
        var backdrop = new VoidBackdrop();
        backdrop.NewSky(new Random(seed));
        var window = new Window { Width = 1280, Height = 720, Content = backdrop };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        backdrop.IsTwinkling = twinkling;
        return (window, backdrop);
    }

    private static void Run(VoidBackdrop backdrop, double seconds)
    {
        for (var i = 0; i < seconds * 15; i++) backdrop.Twinkles.Advance(Step);
    }

    private static List<Control> Glows(VoidBackdrop backdrop) => backdrop.Twinkles.Children.Where(g => g.IsVisible).ToList();

    private static Point Centre(Control glow, VoidBackdrop backdrop) =>
        new Point(glow.Bounds.Width / 2, glow.Bounds.Height / 2).Transform(glow.TransformToVisual(backdrop)!.Value);

    private static void AssertGlowsAreOnTheirStars(VoidBackdrop backdrop)
    {
        Dispatcher.UIThread.RunJobs();
        var stars = backdrop.Twinkles.Lit.Select(t => new Point(
            t.X + Starfield.Offset(backdrop.Shift.X, t.Layer.Depth), t.Y + Starfield.Offset(backdrop.Shift.Y, t.Layer.Depth))).ToList();
        var glows = Glows(backdrop).Select(g => Centre(g, backdrop)).ToList();
        Assert.Equal(stars.Count, glows.Count);
        Assert.All(stars, star => Assert.Single(glows, g => Math.Abs(g.X - star.X) < 1e-6 && Math.Abs(g.Y - star.Y) < 1e-6));
    }

    [AvaloniaFact]
    public void Timer_RunsOnlyWhileTwinklingAndAttached()
    {
        var backdrop = new VoidBackdrop();
        Assert.False(backdrop.IsTwinkling);
        backdrop.IsTwinkling = true;
        Assert.False(backdrop.IsTwinkleTimerRunning); // not attached
        backdrop.IsTwinkling = false;

        var window = new Window { Width = 1280, Height = 720, Content = backdrop };
        window.Show();
        Assert.False(backdrop.IsTwinkleTimerRunning); // off by default
        backdrop.IsTwinkling = true;
        Assert.True(backdrop.IsTwinkleTimerRunning);
        backdrop.IsTwinkling = false;
        Assert.False(backdrop.IsTwinkleTimerRunning);

        backdrop.IsTwinkling = true;
        window.Content = null;
        Assert.False(backdrop.IsTwinkleTimerRunning);
        window.Content = backdrop;
        Dispatcher.UIThread.RunJobs();
        Assert.True(backdrop.IsTwinkleTimerRunning);
        window.Close();
        Assert.False(backdrop.IsTwinkleTimerRunning);
    }

    [AvaloniaFact]
    public async Task Timer_AdvancesTheRunningTime_AndAPauseStopsIt()
    {
        var (window, backdrop) = Show();
        var watch = Stopwatch.StartNew();
        while (backdrop.Twinkles.RunningTime < 0.3)
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), "the timer does not tick");
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
        Assert.True(backdrop.Twinkles.RunningTime <= watch.Elapsed.TotalSeconds + 0.1);

        backdrop.IsTwinkling = false;
        var paused = backdrop.Twinkles.RunningTime;
        var unseen = backdrop.Twinkles.SinceLastTick;
        await Task.Delay(400, TestContext.Current.CancellationToken);
        Assert.Equal(paused, backdrop.Twinkles.RunningTime);
        Assert.Equal(unseen, backdrop.Twinkles.SinceLastTick); // the first tick after the pause won't count it either
        window.Close();
    }

    [AvaloniaFact]
    public void Pause_KeepsTheLitStars_AndResumingGoesOnWhereItStopped()
    {
        var (window, backdrop) = Show();
        Run(backdrop, 20);
        var lit = backdrop.Twinkles.Lit.ToList();
        var opacities = Glows(backdrop).Select(g => g.Opacity).ToList();
        Assert.NotEmpty(lit);

        backdrop.IsTwinkling = false;
        Assert.Equal(lit, backdrop.Twinkles.Lit);
        Assert.Equal(opacities, Glows(backdrop).Select(g => g.Opacity));
        backdrop.IsTwinkling = true;
        Assert.Equal(lit, backdrop.Twinkles.Lit);
        Assert.Equal(opacities, Glows(backdrop).Select(g => g.Opacity));

        window.Content = null;
        window.Content = backdrop;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(lit, backdrop.Twinkles.Lit);
        window.Close();
    }

    [AvaloniaFact]
    public void LongStep_CountsAsAQuarterSecond()
    {
        var (window, backdrop) = Show(twinkling: false);
        Run(backdrop, 20);
        var before = backdrop.Twinkles.RunningTime;
        backdrop.Twinkles.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(before + 0.25, backdrop.Twinkles.RunningTime, 1e-9);
        window.Close();
    }

    [AvaloniaFact]
    public void Glows_FollowTheShiftExactlyLikeTheirLayer()
    {
        var (window, backdrop) = Show(twinkling: false);
        Run(backdrop, 20);
        Assert.NotEmpty(backdrop.Twinkles.Lit);
        AssertGlowsAreOnTheirStars(backdrop);
        foreach (var shift in new Vector[] { new(3, -4), new(333.3, -217.7), new(-5000, 9000) })
        {
            backdrop.SetShift(shift); // between two ticks
            AssertGlowsAreOnTheirStars(backdrop);
        }
        for (var i = 0; i < 100; i++)
        {
            backdrop.SetShift(new Vector(-7.3 * i, 5.1 * i));
            Run(backdrop, 0.2);
            AssertGlowsAreOnTheirStars(backdrop);
        }
        window.Close();
    }

    [AvaloniaFact]
    public void Glows_HaveTheirTwinklesOpacity_AndUnusedOnesAreHidden()
    {
        var (window, backdrop) = Show(twinkling: false);
        Assert.Equal(16, backdrop.Twinkles.Children.Count);
        Assert.Empty(Glows(backdrop));
        for (var i = 0; i < 300; i++)
        {
            backdrop.Twinkles.Advance(Step);
            var expected = backdrop.Twinkles.Lit.Select(t => t.OpacityAt(backdrop.Twinkles.RunningTime)).Order();
            Assert.Equal(expected, Glows(backdrop).Select(g => g.Opacity).Order());
        }
        Assert.All(backdrop.Twinkles.Children, g => Assert.InRange(g.Width, 1, 12));
        window.Close();
    }

    [AvaloniaFact]
    public void NewSky_ClearsTheLitStars_AndTwinklesTheNewOnes()
    {
        var (window, backdrop) = Show(twinkling: false);
        Run(backdrop, 20);
        Assert.NotEmpty(backdrop.Twinkles.Lit);
        backdrop.NewSky(new Random(9));
        Assert.Empty(backdrop.Twinkles.Lit);
        Assert.Empty(Glows(backdrop));

        Run(backdrop, 20);
        Assert.NotEmpty(backdrop.Twinkles.Lit);
        Assert.All(backdrop.Twinkles.Lit, t => Assert.Contains(t.Layer, backdrop.Sky.Layers));
        window.Close();
    }

    [AvaloniaFact]
    public void Glows_AffectNeitherTheMeasuredSizeNorHitTesting_AndLieOverTheStars()
    {
        var (window, backdrop) = Show(twinkling: false);
        Run(backdrop, 20);
        backdrop.SetShift(new Vector(9000, 9000)); // some glows are off-screen now
        backdrop.InvalidateMeasure();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(default, backdrop.DesiredSize);
        Assert.Equal(new Size(1280, 720), backdrop.Bounds.Size);
        backdrop.SetShift(default);
        Dispatcher.UIThread.RunJobs();
        Assert.NotEmpty(Glows(backdrop));
        Assert.All(Glows(backdrop), g => Assert.False(window.InputHitTest(Centre(g, backdrop)) is Visual hit && backdrop.IsVisualAncestorOf(hit)));
        var layers = (Panel)backdrop.Twinkles.Parent!;
        Assert.Same(backdrop.Twinkles, layers.Children[^1]);
        window.Close();
    }

    [AvaloniaFact]
    public void Glow_BrightensItsStar()
    {
        var (window, backdrop) = Show(twinkling: false);
        Twinkle? bright = null;
        for (var i = 0; i < 1000 && bright is null; i++)
        {
            backdrop.Twinkles.Advance(Step);
            bright = backdrop.Twinkles.Lit.FirstOrDefault(t => t.Layer == backdrop.Sky.Layers[0] && t.OpacityAt(backdrop.Twinkles.RunningTime) > 0.8);
        }
        Assert.NotNull(bright);
        var with = Pixels(window);
        backdrop.Twinkles.IsVisible = false;
        var without = Pixels(window);

        var at = (int)bright.Y * 1280 + (int)bright.X;
        Assert.True(Green(with[at]) > Green(without[at]) + 60, $"{Green(without[at])} → {Green(with[at])}");
        window.Close();
    }

    /// <summary>
    /// The performance budget: a tick redraws nothing beyond the glows. The compositor's debug overlay paints a new
    /// colour over everything it redraws; without separate dirty rectangles that is the box around all glows.
    /// </summary>
    [AvaloniaFact]
    public void Tick_RedrawsNothingBeyondTheGlows()
    {
        var (window, backdrop) = Show(twinkling: false);
        Run(backdrop, 20);
        window.RendererDiagnostics.DebugOverlays = RendererDebugOverlays.DirtyRects;
        for (var i = 0; i < 3; i++) // the first frames with the overlay are drawn in full
        {
            backdrop.Twinkles.Advance(Step);
            Pixels(window);
        }
        Rect? GlowBox() => Glows(backdrop).Select(g => (Rect?)new Rect(g.Bounds.Size).TransformToAABB(g.TransformToVisual(backdrop)!.Value))
            .Aggregate((Rect?)null, Union);
        var smallest = double.MaxValue;
        var starts = 0;
        var previous = GlowBox(); // the overlay cleans up its last colour, so it redraws the previous tick's box too
        for (var i = 0; i < 120; i++)
        {
            var before = Pixels(window);
            var lit = backdrop.Twinkles.Lit.ToList();
            var box = GlowBox();
            backdrop.Twinkles.Advance(Step);
            starts += backdrop.Twinkles.Lit.Except(lit).Count();
            var after = Pixels(window);
            box = Union(box, GlowBox());
            var allowed = Union(previous, box);
            previous = box;
            if (Box(before, after) is not { } redrawn) continue;
            Assert.NotNull(allowed);
            Assert.True(allowed.Value.Inflate(3).Contains(redrawn), $"tick {i}: redrawn {redrawn}, glows {allowed}");
            smallest = Math.Min(smallest, redrawn.Width * redrawn.Height);
        }
        Assert.True(starts > 5);
        Assert.True(smallest < 1280 * 720 / 4, "nothing was seen redrawn, or always most of the window: this shows nothing");
        window.Close();
    }

    private static Rect? Union(Rect? a, Rect? b) => a is null ? b : b is null ? a : a.Value.Union(b.Value);

    /// <summary>The box around the pixels that differ; null when none do.</summary>
    private static Rect? Box(int[] before, int[] after)
    {
        Rect? box = null;
        for (var y = 0; y < 720; y++)
        {
            var row = before.AsSpan(y * 1280, 1280);
            var first = row.CommonPrefixLength(after.AsSpan(y * 1280, 1280));
            if (first == 1280) continue;
            var last = 1279;
            while (row[last] == after[y * 1280 + last]) last--;
            box = Union(box, new Rect(first, y, last - first + 1, 1));
        }
        return box;
    }

    private static int Green(int pixel) => pixel >> 8 & 0xFF;

    private static int[] Pixels(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame()!;
        using var pixels = frame.Lock();
        var result = new int[pixels.Size.Width * pixels.Size.Height];
        for (var y = 0; y < pixels.Size.Height; y++)
            System.Runtime.InteropServices.Marshal.Copy(pixels.Address + y * pixels.RowBytes, result, y * pixels.Size.Width, pixels.Size.Width);
        return result;
    }
}
