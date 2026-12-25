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

    private readonly List<LayerView> _layers = [];
    private bool _attached;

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
        SizeLayers(default);
        MoveLayers();
    }

    internal Starfield Sky { get; private set; }

    /// <summary>How far the sky has moved, in pixels; each layer follows by its depth.</summary>
    internal Vector Shift { get; private set; }

    /// <summary>Replaces the stars with a new random sky.</summary>
    public void NewSky(Random? random = null)
    {
        Sky = Starfield.Create(random ?? Random.Shared);
        if (_attached) ShowTiles();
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
            if (layer.Halo) context.DrawEllipse(Tint(star.Hue, HaloAlpha), null, centre, HaloRadius, HaloRadius);
            context.DrawEllipse(Tint(star.Hue, star.Alpha), null, centre, layer.Radius, layer.Radius);
        }
        return tile;
    }

    private static SolidColorBrush Tint(double hue, byte alpha) =>
        new(new HslColor(alpha / 255.0, hue, StarSaturation, StarLightness).ToRgb());

    private sealed record LayerView(Border Area, ImageBrush Brush, TranslateTransform Transform);
}
