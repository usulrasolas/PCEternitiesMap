using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using EternitiesMap.App.Layout;

namespace EternitiesMap.App.Controls;

/// <summary>
/// Draws the twinkling stars of a <see cref="VoidBackdrop"/>. Each glow is a small visual of its own, so a tick redraws
/// only the glows' squares, never the window. The timer runs only while <see cref="IsRunning"/> is on and the layer is
/// attached; otherwise the lit stars and the running time stay as they are.
/// </summary>
internal sealed class TwinkleLayer : Canvas
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(1.0 / 15);

    private readonly List<Glow> _glows = [];
    private readonly DispatcherTimer _timer = new() { Interval = TickInterval };
    private readonly Stopwatch _sinceLastTick = new(); // stopped while paused
    private TwinkleSchedule? _schedule;
    private Vector _shift;
    private bool _attached;

    public TwinkleLayer()
    {
        for (var i = 0; i < TwinkleSchedule.MaxLit; i++) _glows.Add(new Glow());
        Children.AddRange(_glows);
        _timer.Tick += (_, _) =>
        {
            var step = _sinceLastTick.Elapsed;
            _sinceLastTick.Restart();
            Advance(step);
        };
    }

    public bool IsRunning
    {
        get;
        set
        {
            field = value;
            UpdateTimer();
        }
    }

    internal bool IsTimerRunning => _timer.IsEnabled;

    internal IReadOnlyList<Twinkle> Lit => _schedule?.Lit ?? [];

    /// <summary>Seconds shown so far for this sky, without pauses.</summary>
    internal double RunningTime { get; private set; }

    /// <summary>What the next tick will add to the running time.</summary>
    internal TimeSpan SinceLastTick => _sinceLastTick.Elapsed;

    /// <summary>Starts over with the stars of a new sky, none of them lit.</summary>
    public void NewSky(TwinkleSchedule schedule)
    {
        _schedule = schedule;
        RunningTime = 0;
        ShowLit();
    }

    /// <summary>Moves the glows with their stars.</summary>
    public void SetShift(Vector shift)
    {
        _shift = shift;
        foreach (var glow in _glows) glow.MoveTo(shift);
    }

    /// <summary>One tick. A step longer than <see cref="TwinkleSchedule.MaxStep"/> (a stalled UI thread) is cut to it.</summary>
    internal void Advance(TimeSpan step)
    {
        RunningTime += Math.Min(step.TotalSeconds, TwinkleSchedule.MaxStep);
        _schedule?.Advance(RunningTime, Bounds.Size, _shift);
        ShowLit();
    }

    /// <summary>Gives every lit star a glow, which it keeps until it ends, and hides the glows of the others.</summary>
    private void ShowLit()
    {
        foreach (var glow in _glows)
            if (glow.Twinkle is { } ended && !Lit.Contains(ended)) glow.Show(null, _shift);
        foreach (var twinkle in Lit)
            if (_glows.All(g => g.Twinkle != twinkle)) _glows.First(g => g.Twinkle is null).Show(twinkle, _shift);
        foreach (var glow in _glows)
            if (glow.Twinkle is { } lit) glow.Opacity = lit.OpacityAt(RunningTime);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        UpdateTimer();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _attached = false;
        UpdateTimer();
        base.OnDetachedFromVisualTree(e);
    }

    private void UpdateTimer()
    {
        var run = IsRunning && _attached;
        if (run == _timer.IsEnabled) return;
        _timer.IsEnabled = run;
        if (run) _sinceLastTick.Start();
        else _sinceLastTick.Stop();
    }

    /// <summary>
    /// The square of one twinkle: a white centre in the star's tint. Its size never changes and it is moved by a
    /// transform, so only its own square is redrawn.
    /// </summary>
    private sealed class Glow : Border
    {
        private const double Side = 12; // the largest glow is just under 6 px in radius
        private const double TintStop = 0.3;
        private const double TintOpacity = 0.4;

        private readonly TranslateTransform _position = new();

        public Glow()
        {
            Width = Height = Side;
            IsVisible = false;
            RenderTransform = _position;
        }

        public Twinkle? Twinkle { get; private set; }

        public void Show(Twinkle? twinkle, Vector shift)
        {
            Twinkle = twinkle;
            IsVisible = twinkle is not null;
            if (twinkle is null) return;
            var radius = new RelativeScalar(twinkle.Radius, RelativeUnit.Absolute);
            Background = new RadialGradientBrush
            {
                RadiusX = radius, RadiusY = radius,
                GradientStops =
                {
                    new GradientStop(Colors.White, 0),
                    new GradientStop(VoidBackdrop.Tint(twinkle.Star.Hue, TintOpacity), TintStop),
                    new GradientStop(VoidBackdrop.Tint(twinkle.Star.Hue, 0), 1),
                },
            };
            MoveTo(shift);
        }

        public void MoveTo(Vector shift)
        {
            if (Twinkle is not { } twinkle) return;
            _position.X = twinkle.X + Starfield.Offset(shift.X, twinkle.Layer.Depth) - Side / 2;
            _position.Y = twinkle.Y + Starfield.Offset(shift.Y, twinkle.Layer.Depth) - Side / 2;
        }
    }
}
