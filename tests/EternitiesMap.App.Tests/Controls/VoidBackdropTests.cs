using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EternitiesMap.App.Controls;
using EternitiesMap.App.Layout;

namespace EternitiesMap.App.Tests.Controls;

public class VoidBackdropTests
{
    private static Window Show(Control content, double width = 1280, double height = 720)
    {
        var window = new Window { Width = width, Height = height, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static List<Border> StarLayers(VoidBackdrop backdrop) =>
        backdrop.GetVisualDescendants().OfType<Border>().Where(b => b.Background is ImageBrush).ToList();

    private static List<Bitmap?> Tiles(VoidBackdrop backdrop) =>
        StarLayers(backdrop).Select(b => (Bitmap?)((ImageBrush)b.Background!).Source).ToList();

    private static void AssertCovers(VoidBackdrop backdrop, Size size)
    {
        Assert.Equal(size, backdrop.Bounds.Size);
        var layers = StarLayers(backdrop);
        Assert.Equal(3, layers.Count);
        foreach (var layer in layers)
        {
            var area = new Rect(layer.Bounds.Size).TransformToAABB(layer.TransformToVisual(backdrop)!.Value);
            Assert.True(area.Contains(new Rect(size)), $"{area} does not cover {size} at shift {backdrop.Shift}");
        }
    }

    [AvaloniaFact]
    public void StarLayers_CoverTheBackdrop_AtEveryShiftAndAfterAResize()
    {
        var backdrop = new VoidBackdrop();
        var window = Show(backdrop);
        foreach (var size in new[] { new Size(1280, 720), new Size(1920, 1080) })
        {
            window.Width = size.Width;
            window.Height = size.Height;
            Dispatcher.UIThread.RunJobs();
            foreach (var shift in new Vector[] { new(0, 0), new(10000, 10000), new(-10000, 10000), new(10000, -10000), new(-10000, -10000) })
            {
                backdrop.SetShift(shift);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(shift, backdrop.Shift);
                AssertCovers(backdrop, size);
            }
        }
        window.Close();
    }

    [AvaloniaFact]
    public void SizeZero_DoesNotThrow_AndGrowingCoversTheBackdrop()
    {
        var backdrop = new VoidBackdrop();
        var host = new Panel { Width = 0, Height = 0, Children = { backdrop } };
        var window = Show(host);
        Assert.Equal(default, backdrop.Bounds.Size);
        host.Width = 640;
        host.Height = 480;
        Dispatcher.UIThread.RunJobs();
        AssertCovers(backdrop, new Size(640, 480));
        window.Close();
    }

    [AvaloniaFact]
    public void OversizedLayers_DoNotAffectTheMeasuredSize_AndAreClipped()
    {
        var backdrop = new VoidBackdrop();
        var window = Show(backdrop);
        backdrop.InvalidateMeasure();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(default, backdrop.DesiredSize);
        Assert.True(backdrop.ClipToBounds);
        window.Close();
    }

    [AvaloniaFact]
    public void NewSky_ChangesTheSky_AndReplacesTheTiles()
    {
        var backdrop = new VoidBackdrop();
        var window = Show(backdrop);
        var sky = backdrop.Sky;
        var tiles = Tiles(backdrop);

        backdrop.NewSky(new Random(3));

        Assert.NotEqual(sky.Layers[0].Stars, backdrop.Sky.Layers[0].Stars);
        Assert.Equal(Starfield.Create(new Random(3)).Layers[0].Stars, backdrop.Sky.Layers[0].Stars);
        Assert.All(tiles, AssertDisposed);
        Assert.All(Tiles(backdrop), tile => Assert.True(tile!.PixelSize.Width > 0));
        window.Close();
    }

    [AvaloniaFact]
    public void EachBackdrop_HasItsOwnSky() =>
        Assert.NotEqual(new VoidBackdrop().Sky.Layers[0].Stars, new VoidBackdrop().Sky.Layers[0].Stars);

    [AvaloniaFact]
    public void Detaching_DisposesTheTiles_AndAttachingAgainShowsStars()
    {
        var backdrop = new VoidBackdrop();
        backdrop.NewSky(new Random(4));
        var window = Show(backdrop);
        var tiles = Tiles(backdrop);
        Assert.Equal(3, tiles.Count);

        window.Content = null;
        Dispatcher.UIThread.RunJobs();
        Assert.All(tiles, AssertDisposed);

        window.Content = backdrop;
        Dispatcher.UIThread.RunJobs();
        AssertBrightStarsAreDrawn(window, backdrop);
        window.Close();
    }

    [AvaloniaFact]
    public void Stars_AreDrawnAtTheirPositionPlusTheLayersOffset()
    {
        var backdrop = new VoidBackdrop();
        backdrop.NewSky(new Random(4));
        var window = Show(backdrop);
        AssertBrightStarsAreDrawn(window, backdrop);
        backdrop.SetShift(new Vector(-300, 170));
        AssertBrightStarsAreDrawn(window, backdrop);
        window.Close();
    }

    [AvaloniaFact]
    public void Void_IsCachedAsOneBitmap_AndTheBackdropIgnoresInput()
    {
        var backdrop = new VoidBackdrop();
        var window = Show(backdrop);
        var cached = Assert.Single(backdrop.GetVisualDescendants().OfType<Panel>(), p => p.CacheMode is BitmapCache);
        Assert.Equal(5, cached.Children.Count); // gradient, three hazes, vignette
        Assert.False(backdrop.IsHitTestVisible);
        Assert.False(backdrop.Focusable);
        window.Close();
    }

    [AvaloniaFact]
    public void StarLayers_UseTheThemesStarOpacity()
    {
        var backdrop = new VoidBackdrop();
        var window = Show(backdrop);
        Assert.True(Application.Current!.TryGetResource("Void.StarOpacity", Application.Current.ActualThemeVariant, out var token));
        var layers = StarLayers(backdrop);
        Assert.Equal(3, layers.Count);
        Assert.All(layers, layer => Assert.Equal(Assert.IsType<double>(token), layer.Background!.Opacity));
        window.Close();
    }

    [AvaloniaFact]
    public void BrightStar_HasAFaintHalo()
    {
        var backdrop = new VoidBackdrop();
        backdrop.NewSky(new Random(4));
        var window = Show(backdrop);
        var star = backdrop.Sky.Layers[2].Stars.First(s => s.X < 1200 && s.Y < 700);
        var (x, y) = ((int)star.X + 3, (int)star.Y); // outside the star's radius (1.3), inside the halo's (4)

        var with = Green(window, x, y);
        StarLayers(backdrop)[2].IsVisible = false;
        var without = Green(window, x, y);

        // Alpha 40/255 × the layer's opacity 0.85 of a nearly white tint over the dark void.
        Assert.InRange(with - without, 15, 40);
        window.Close();
    }

    [AvaloniaFact]
    public void Glide_EasesOutOver400Milliseconds()
    {
        var (window, backdrop) = ShowForGlide();
        backdrop.Glide(new Vector(100, 0));
        Assert.True(backdrop.IsGliding);

        AssertShift(0, 0, backdrop);
        backdrop.AdvanceGlide(TimeSpan.Zero);
        AssertShift(0, 0, backdrop);
        backdrop.AdvanceGlide(TimeSpan.FromMilliseconds(200));
        AssertShift(87.5, 0, backdrop);
        Assert.True(backdrop.IsGliding);
        backdrop.AdvanceGlide(TimeSpan.FromMilliseconds(400));
        AssertShift(100, 0, backdrop);
        Assert.False(backdrop.IsGliding);
        window.Close();
    }

    [AvaloniaFact]
    public void Glide_DuringAGlide_ContinuesWithoutAJump_AndEndsAtTheSum()
    {
        var (window, backdrop) = ShowForGlide();
        backdrop.Glide(new Vector(100, 0));
        backdrop.AdvanceGlide(TimeSpan.FromMilliseconds(200));

        backdrop.Glide(new Vector(50, 0));
        AssertShift(87.5, 0, backdrop);
        backdrop.AdvanceGlide(TimeSpan.Zero);
        AssertShift(87.5, 0, backdrop);
        backdrop.AdvanceGlide(TimeSpan.FromMilliseconds(200));
        AssertShift(87.5 + 0.875 * 62.5, 0, backdrop);
        backdrop.AdvanceGlide(TimeSpan.FromMilliseconds(1000));
        AssertShift(150, 0, backdrop);
        Assert.False(backdrop.IsGliding);

        // Several walks in one action: no frame between them.
        backdrop.Glide(new Vector(10, 0));
        backdrop.Glide(new Vector(0, -20));
        backdrop.Glide(new Vector(30, 5));
        AssertShift(150, 0, backdrop);
        backdrop.AdvanceGlide(TimeSpan.FromMilliseconds(400));
        AssertShift(190, -15, backdrop);
        window.Close();
    }

    [AvaloniaFact]
    public void SetView_AddsToTheGlide()
    {
        var (window, backdrop) = ShowForGlide();
        backdrop.SetView(new Vector(5, 7));
        AssertShift(5, 7, backdrop);
        backdrop.Glide(new Vector(100, 0));
        backdrop.AdvanceGlide(TimeSpan.FromMilliseconds(200));
        AssertShift(92.5, 7, backdrop);

        backdrop.SetView(new Vector(-10, 20));
        AssertShift(77.5, 20, backdrop);
        backdrop.AdvanceGlide(TimeSpan.FromMilliseconds(400));
        AssertShift(90, 20, backdrop);
        window.Close();
    }

    [AvaloniaFact]
    public async Task NewSky_StartsUnmoved_AndDropsTheGlide()
    {
        var (window, backdrop) = ShowForGlide();
        backdrop.SetView(new Vector(5, 7));
        backdrop.Glide(new Vector(100, 0));
        backdrop.AdvanceGlide(TimeSpan.FromMilliseconds(200));

        backdrop.NewSky();
        Assert.Equal(default, backdrop.Shift);
        Assert.False(backdrop.IsGliding);
        await PumpUntilNoFrameIsRequested(backdrop);
        Assert.Equal(default, backdrop.Shift);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Glide_IsDrivenByFrames_AndRequestsNoneAfterwards()
    {
        var (window, backdrop) = ShowForGlide();
        Assert.False(backdrop.IsFrameRequested);
        backdrop.SetView(new Vector(5, 7));
        Assert.False(backdrop.IsFrameRequested);

        backdrop.Glide(new Vector(100, 0));
        Assert.True(backdrop.IsFrameRequested);
        await PumpUntilNoFrameIsRequested(backdrop);

        AssertShift(105, 7, backdrop);
        Assert.False(backdrop.IsGliding);
        window.Close();
    }

    [AvaloniaFact]
    public async Task DetachingDuringAGlide_EndsItAtItsTarget_AndTheFrameLoopStops()
    {
        var (window, backdrop) = ShowForGlide();
        backdrop.Glide(new Vector(100, 0));
        backdrop.AdvanceGlide(TimeSpan.FromMilliseconds(200));

        window.Content = null;
        Assert.False(backdrop.IsGliding);
        AssertShift(100, 0, backdrop);
        Tick(); // the one request already made; it must not ask for another
        Assert.False(backdrop.IsFrameRequested);

        backdrop.Glide(new Vector(10, 0)); // not on screen: nothing to animate
        Assert.False(backdrop.IsGliding);
        Assert.False(backdrop.IsFrameRequested);
        AssertShift(110, 0, backdrop);

        window.Content = backdrop;
        backdrop.Glide(new Vector(10, 0));
        await PumpUntilNoFrameIsRequested(backdrop);
        AssertShift(120, 0, backdrop);
        window.Close();
    }

    [AvaloniaFact]
    public void Frames_ALaterGlide_TakesItsFullTime()
    {
        var (window, backdrop) = ShowForGlide();
        var frames = new Frames(backdrop);
        backdrop.Glide(new Vector(100, 0));
        frames.Deliver(1000);
        AssertShift(0, 0, backdrop);
        frames.Deliver(1200);
        AssertShift(87.5, 0, backdrop);
        frames.Deliver(1400);
        AssertShift(100, 0, backdrop);
        Assert.Equal(0, frames.Requested);

        backdrop.Glide(new Vector(50, 0));
        frames.Deliver(5000);
        AssertShift(100, 0, backdrop);
        frames.Deliver(5200);
        AssertShift(143.75, 0, backdrop);
        Assert.True(backdrop.IsGliding);
        frames.Deliver(5400);
        AssertShift(150, 0, backdrop);
        Assert.False(backdrop.IsGliding);
        Assert.Equal(0, frames.Requested);
        window.Close();
    }

    [AvaloniaFact]
    public void Frames_AGlideDuringAGlide_DoesNotJump_AndTakesItsFullTime()
    {
        var (window, backdrop) = ShowForGlide();
        var frames = new Frames(backdrop);
        backdrop.Glide(new Vector(100, 0));
        frames.Deliver(1000);
        frames.Deliver(1200);

        backdrop.Glide(new Vector(50, 0));
        frames.Deliver(1216);
        AssertShift(87.5, 0, backdrop); // its first frame does not move the sky
        frames.Deliver(1416);
        AssertShift(87.5 + 0.875 * 62.5, 0, backdrop);
        frames.Deliver(1616);
        AssertShift(150, 0, backdrop);
        Assert.Equal(0, frames.Requested);
        window.Close();
    }

    [AvaloniaFact]
    public void Frames_AGlideAfterReattaching_UsesTheRequestStillOnItsWay_AndTakesItsFullTime()
    {
        var (window, backdrop) = ShowForGlide();
        var frames = new Frames(backdrop);
        backdrop.Glide(new Vector(100, 0));
        frames.Deliver(1000);
        frames.Deliver(1200);

        window.Content = null;
        Dispatcher.UIThread.RunJobs();
        AssertShift(100, 0, backdrop);
        window.Content = backdrop;
        Dispatcher.UIThread.RunJobs();
        backdrop.Glide(new Vector(50, 0));
        Assert.True(backdrop.IsGliding);

        frames.Deliver(1300); // requested before the detach; Deliver checks that it is the only one
        AssertShift(100, 0, backdrop);
        frames.Deliver(1500);
        AssertShift(143.75, 0, backdrop);
        frames.Deliver(1700);
        AssertShift(150, 0, backdrop);
        Assert.False(backdrop.IsGliding);
        Assert.Equal(0, frames.Requested);
        window.Close();
    }

    /// <summary>Takes a backdrop's frame requests and delivers them at chosen times.</summary>
    private sealed class Frames
    {
        private readonly Queue<Action<TimeSpan>> _requests = new();

        public Frames(VoidBackdrop backdrop) => backdrop.FrameRequester = (_, onFrame) => _requests.Enqueue(onFrame);

        public int Requested => _requests.Count;

        public void Deliver(double milliseconds)
        {
            Assert.Single(_requests); // never two frame loops at once
            _requests.Dequeue()(TimeSpan.FromMilliseconds(milliseconds));
        }
    }

    private static (Window, VoidBackdrop) ShowForGlide()
    {
        var backdrop = new VoidBackdrop();
        return (Show(backdrop), backdrop);
    }

    private static void AssertShift(double x, double y, VoidBackdrop backdrop)
    {
        Assert.Equal(x, backdrop.Shift.X, 1e-9);
        Assert.Equal(y, backdrop.Shift.Y, 1e-9);
    }

    private static void Tick()
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Awaits, because frames are paced by a dispatcher timer, which RunJobs alone never fires.</summary>
    private static async Task PumpUntilNoFrameIsRequested(VoidBackdrop backdrop)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (backdrop.IsFrameRequested)
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), "frames are still being requested");
            Tick();
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
    }

    private static int Green(Window window, int x, int y)
    {
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame()!;
        using var pixels = frame.Lock();
        return System.Runtime.InteropServices.Marshal.ReadByte(pixels.Address, y * pixels.RowBytes + x * 4 + 1);
    }

    private static void AssertDisposed(Bitmap? tile)
    {
        Assert.NotNull(tile);
        Assert.ThrowsAny<Exception>(() => tile.PixelSize);
    }

    /// <summary>Every bright star whose centre is on screen shows as a light pixel there.</summary>
    private static void AssertBrightStarsAreDrawn(Window window, VoidBackdrop backdrop)
    {
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame()!;
        using var pixels = frame.Lock();
        var layer = backdrop.Sky.Layers[2];
        var seen = 0;
        foreach (var star in layer.Stars)
        {
            var x = (int)(star.X + Starfield.Offset(backdrop.Shift.X, layer.Depth));
            var y = (int)(star.Y + Starfield.Offset(backdrop.Shift.Y, layer.Depth));
            if (x < 0 || y < 0 || x >= pixels.Size.Width || y >= pixels.Size.Height) continue;
            seen++;
            var green = System.Runtime.InteropServices.Marshal.ReadByte(pixels.Address, y * pixels.RowBytes + x * 4 + 1);
            Assert.True(green > 100, $"no star at {x},{y}: green {green}");
        }
        Assert.True(seen > 0, "no bright star on screen");
    }
}
