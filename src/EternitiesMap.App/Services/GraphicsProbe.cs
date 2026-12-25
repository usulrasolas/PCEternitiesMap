using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.OpenGL;
using Avalonia.Rendering.Composition;
using Avalonia.Skia;
using Avalonia.Threading;

namespace EternitiesMap.App.Services;

/// <summary>
/// Notes once, when a window is first drawn, whether the app draws on the GPU. Only the compositor's drawing code can
/// tell, so an empty visual asks while it is drawn and is then removed. OpenGL can itself be drawn by the processor, so
/// the line names the renderer. Never throws: a graphics driver that can't be asked is not a reason to stop the app from
/// starting.
/// </summary>
public static class GraphicsProbe
{
    internal const string Unknown = "Graphics: unknown";
    private const int MaxNameLength = 200;

    /// <summary>Parts of the names of OpenGL renderers that draw on the processor.</summary>
    private static readonly string[] SoftwareRenderers =
        ["llvmpipe", "softpipe", "SwiftShader", "Microsoft Basic Render", "GDI Generic"];

    /// <summary>Call before the window is shown. <paramref name="write"/> gets one line, on the UI thread.</summary>
    public static void Attach(Window window, Action<string> write) => Attach(window, write, Read);

    /// <summary>Test seam: how the names are read while drawing; no backend = no GPU, no renderer = name not known.</summary>
    internal static void Attach(Window window, Action<string> write, Func<ImmediateDrawingContext, (string? Backend, string? Renderer)> read)
    {
        window.Opened += OnOpened;

        void OnOpened(object? sender, EventArgs e)
        {
            window.Opened -= OnOpened;
            try
            {
                var compositor = ElementComposition.GetElementVisual(window)!.Compositor;
                var visual = compositor.CreateCustomVisual(new Handler(read, line => Dispatcher.UIThread.Post(() => Finish(line))));
                visual.Size = new(1, 1); // an empty one is not drawn
                ElementComposition.SetElementChildVisual(window, visual);
            }
            catch (Exception)
            {
                Finish(Unknown);
            }
        }

        void Finish(string line)
        {
            try { ElementComposition.SetElementChildVisual(window, null); }
            catch (Exception) { /* an empty visual stays: harmless */ }
            try { write(line); }
            catch (Exception) { /* the line is only a note */ }
        }
    }

    internal static string Describe(string? backend, string? renderer)
    {
        if (backend is null) return "Graphics: software (no GPU)";
        var name = OneLine(renderer ?? "");
        var kind = SoftwareRenderers.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase)) ? "software" : "GPU";
        if (name.Length > MaxNameLength) name = name[..MaxNameLength];
        return name.Length == 0 ? $"Graphics: {kind} ({backend})" : $"Graphics: {kind} ({backend}; {name})";
    }

    /// <summary>The name comes from the graphics driver, so it could hold anything.</summary>
    private static string OneLine(string text) =>
        string.Concat(text.Select(c => char.IsControl(c) || c is '\u2028' or '\u2029' ? ' ' : c)).Trim();

    private static (string? Backend, string? Renderer) Read(ImmediateDrawingContext context)
    {
        var feature = context.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature)) as ISkiaSharpApiLeaseFeature
            ?? throw new NotSupportedException("The renderer does not lend its Skia context.");
        using var lease = feature.Lease();
        return lease.GrContext is { } gpu ? (gpu.Backend.ToString(), ReadRenderer(lease)) : (null, null);
    }

    /// <summary>The OpenGL renderer's name; null when there is none or it can't be read.</summary>
    private static string? ReadRenderer(ISkiaSharpApiLease lease)
    {
        try
        {
            using var platform = lease.TryLeasePlatformGraphicsApi(); // returned before the Skia lease
            return (platform?.Context as IGlContext)?.GlInterface.Renderer;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Runs on the render thread, where an exception must not get out.</summary>
    private sealed class Handler(Func<ImmediateDrawingContext, (string? Backend, string? Renderer)> read, Action<string> report)
        : CompositionCustomVisualHandler
    {
        private bool _done; // it may be drawn again before the UI thread has removed it

        public override void OnRender(ImmediateDrawingContext drawingContext)
        {
            if (_done) return;
            _done = true;
            string line;
            try
            {
                var (backend, renderer) = read(drawingContext);
                line = Describe(backend, renderer);
            }
            catch (Exception) { line = Unknown; }
            report(line);
        }
    }
}
