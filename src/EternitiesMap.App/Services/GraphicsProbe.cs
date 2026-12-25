using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering.Composition;
using Avalonia.Skia;
using Avalonia.Threading;

namespace EternitiesMap.App.Services;

/// <summary>
/// Notes once, when a window is first drawn, whether the app draws on the GPU. Only the compositor's drawing code can
/// tell, so an empty visual asks while it is drawn and is then removed. Never throws: a graphics driver that can't be
/// asked is not a reason to stop the app from starting.
/// </summary>
public static class GraphicsProbe
{
    internal const string Unknown = "Graphics: unknown";

    /// <summary>Call before the window is shown. <paramref name="write"/> gets one line, on the UI thread.</summary>
    public static void Attach(Window window, Action<string> write) => Attach(window, write, ReadBackend);

    /// <summary>Test seam: how the backend's name is read while drawing (null = no GPU).</summary>
    internal static void Attach(Window window, Action<string> write, Func<ImmediateDrawingContext, string?> readBackend)
    {
        window.Opened += OnOpened;

        void OnOpened(object? sender, EventArgs e)
        {
            window.Opened -= OnOpened;
            try
            {
                var compositor = ElementComposition.GetElementVisual(window)!.Compositor;
                var visual = compositor.CreateCustomVisual(new Handler(readBackend, line => Dispatcher.UIThread.Post(() => Finish(line))));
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

    internal static string Describe(string? backend) =>
        backend is null ? "Graphics: software (no GPU)" : $"Graphics: GPU ({backend})";

    private static string? ReadBackend(ImmediateDrawingContext context)
    {
        var feature = context.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature)) as ISkiaSharpApiLeaseFeature
            ?? throw new NotSupportedException("The renderer does not lend its Skia context.");
        using var lease = feature.Lease();
        return lease.GrContext?.Backend.ToString();
    }

    /// <summary>Runs on the render thread, where an exception must not get out.</summary>
    private sealed class Handler(Func<ImmediateDrawingContext, string?> readBackend, Action<string> report)
        : CompositionCustomVisualHandler
    {
        private bool _done; // it may be drawn again before the UI thread has removed it

        public override void OnRender(ImmediateDrawingContext drawingContext)
        {
            if (_done) return;
            _done = true;
            string line;
            try { line = Describe(readBackend(drawingContext)); }
            catch (Exception) { line = Unknown; }
            report(line);
        }
    }
}
