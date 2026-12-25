using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using EternitiesMap.App.Layout;

namespace EternitiesMap.App.Controls;

/// <summary>
/// The "Blind Eternities" backdrop (gradient void, aether haze, random starfield) behind the board and the start menu.
/// Each star layer is one tile bitmap repeated over an area one tile larger than the control, so moving the sky only
/// moves the layers and never redraws them.
/// </summary>
public partial class VoidBackdrop : UserControl
{
    private const double StarSaturation = 0.80;
    private const double StarLightness = 0.92;
    private const double HaloRadius = 4;
    private const byte HaloAlpha = 40;

    private static readonly TimeSpan GlideTime = TimeSpan.FromMilliseconds(400);

    private readonly List<LayerView> _layers = [];
    private bool _attached;

    // Shift = the board view's part + the planeswalks' part, which glides to its target.
    private Vector _view;
    private Vector _walk;
    private Vector _glideFrom;
    private Vector _glideTo;
    private TimeSpan? _glideStart; // the time of the glide's first frame
    private TopLevel? _frameSource; // where a frame is requested and has not come yet

    public VoidBackdrop()
    {
        InitializeComponent();
        Sky = Starfield.Create(Random.Shared);
        foreach (var layer in Sky.Layers)
        {
            var brush = new ImageBrush
            {
                TileMode = TileMode.Tile,
                Stretch = Stretch.None,
                DestinationRect = new RelativeRect(0, 0, layer.Tile, layer.Tile, RelativeUnit.Absolute),
            };
            brush.Bind(Brush.OpacityProperty, this.GetResourceObservable("Void.StarOpacity").ToBinding());
            var transform = new TranslateTransform();
            var area = new Border { Background = brush, RenderTransform = transform };
            StarLayers.Children.Add(area);
            _layers.Add(new LayerView(area, brush, transform));
        }
        Twinkles.NewSky(new TwinkleSchedule(Sky, Random.Shared));
        SizeLayers(default);
        MoveLayers();
    }

    internal Starfield Sky { get; private set; }

    /// <summary>How far the sky has moved, in pixels; each layer follows by its depth.</summary>
    internal Vector Shift { get; private set; }

    internal bool IsGliding { get; private set; }

    /// <summary>An animation frame is on its way; only ever while gliding (the last one may come just after).</summary>
    internal bool IsFrameRequested => _frameSource is not null;

    /// <summary>Whether stars twinkle now. Off is a pause: lit stars stay as they are and go on when it is on again.</summary>
    public bool IsTwinkling
    {
        get => Twinkles.IsRunning;
        set => Twinkles.IsRunning = value;
    }

    internal bool IsTwinkleTimerRunning => Twinkles.IsTimerRunning;

    /// <summary>How a frame is requested; tests replace it to deliver frames at times of their choice.</summary>
    internal Action<TopLevel, Action<TimeSpan>> FrameRequester { get; set; } =
        (source, onFrame) => source.RequestAnimationFrame(onFrame);

    /// <summary>Replaces the stars with a new random sky that has not moved.</summary>
    public void NewSky(Random? random = null)
    {
        random ??= Random.Shared;
        Sky = Starfield.Create(random);
        Twinkles.NewSky(new TwinkleSchedule(Sky, random));
        if (_attached) ShowTiles();
        IsGliding = false;
        _view = _walk = default;
        SetShift(default);
    }

    /// <summary>Moves the sky with the board view; a glide goes on independently.</summary>
    public void SetView(Vector shift)
    {
        _view = shift;
        SetShift(_view + _walk);
    }

    /// <summary>
    /// Moves the sky by <paramref name="delta"/> over 400 ms. During a glide the rest of it is added, and the sky goes
    /// on from where it is. While the backdrop is not on screen the move is immediate.
    /// </summary>
    public void Glide(Vector delta)
    {
        _glideTo = (IsGliding ? _glideTo : _walk) + delta;
        _glideFrom = _walk;
        _glideStart = null;
        IsGliding = true;
        if (_attached) RequestFrame();
        else AdvanceGlide(GlideTime);
    }

    /// <summary>Puts the sky where it is <paramref name="elapsed"/> after the glide started (cubic ease-out).</summary>
    internal void AdvanceGlide(TimeSpan elapsed)
    {
        if (!IsGliding) return;
        IsGliding = elapsed < GlideTime;
        var left = 1 - elapsed / GlideTime;
        _walk = IsGliding ? _glideFrom + (_glideTo - _glideFrom) * (1 - left * left * left) : _glideTo;
        SetShift(_view + _walk);
    }

    /// <summary>Asks for one frame, unless one is already on its way: a request can't be withdrawn.</summary>
    private void RequestFrame()
    {
        if (TopLevel.GetTopLevel(this) is not { } source || ReferenceEquals(source, _frameSource)) return;
        _frameSource = source;
        FrameRequester(source, time => OnFrame(source, time));
    }

    private void OnFrame(TopLevel source, TimeSpan time)
    {
        if (!ReferenceEquals(source, _frameSource)) return; // from a window the backdrop has left
        _frameSource = null;
        if (!IsGliding) return;
        _glideStart ??= time;
        AdvanceGlide(time - _glideStart.Value);
        if (IsGliding) RequestFrame();
    }

    internal void SetShift(Vector shift)
    {
        Shift = shift;
        MoveLayers();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        ShowTiles();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _attached = false;
        AdvanceGlide(GlideTime); // nobody sees the rest of a glide
        foreach (var view in _layers) SetTile(view, null);
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        SizeLayers(e.NewSize);
    }

    private void SizeLayers(Size size)
    {
        for (var i = 0; i < _layers.Count; i++)
        {
            _layers[i].Area.Width = size.Width + Sky.Layers[i].Tile;
            _layers[i].Area.Height = size.Height + Sky.Layers[i].Tile;
        }
    }

    private void MoveLayers()
    {
        for (var i = 0; i < _layers.Count; i++)
        {
            var layer = Sky.Layers[i];
            _layers[i].Transform.X = Starfield.Wrap(Starfield.Offset(Shift.X, layer.Depth), layer.Tile);
            _layers[i].Transform.Y = Starfield.Wrap(Starfield.Offset(Shift.Y, layer.Depth), layer.Tile);
        }
        Twinkles.SetShift(Shift);
    }

    private void ShowTiles()
    {
        for (var i = 0; i < _layers.Count; i++) SetTile(_layers[i], DrawTile(Sky.Layers[i]));
    }

    private static void SetTile(LayerView view, RenderTargetBitmap? tile)
    {
        var old = view.Brush.Source as IDisposable;
        view.Brush.Source = tile;
        old?.Dispose();
    }

    private static RenderTargetBitmap DrawTile(StarLayer layer)
    {
        var tile = new RenderTargetBitmap(new PixelSize(layer.Tile, layer.Tile));
        using var context = tile.CreateDrawingContext();
        foreach (var star in layer.Stars)
        {
            var centre = new Point(star.X, star.Y);
            if (layer.Halo) context.DrawEllipse(TintBrush(star.Hue, HaloAlpha), null, centre, HaloRadius, HaloRadius);
            context.DrawEllipse(TintBrush(star.Hue, star.Alpha), null, centre, layer.Radius, layer.Radius);
        }
        return tile;
    }

    private static SolidColorBrush TintBrush(double hue, byte alpha) => new(Tint(hue, alpha / 255.0));

    /// <summary>The colour of a star's light, at an opacity from 0 to 1.</summary>
    internal static Color Tint(double hue, double opacity) =>
        new HslColor(opacity, hue, StarSaturation, StarLightness).ToRgb();

    private sealed record LayerView(Border Area, ImageBrush Brush, TranslateTransform Transform);
}
