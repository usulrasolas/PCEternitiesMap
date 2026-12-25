using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using EternitiesMap.App.Services;

namespace EternitiesMap.App.Tests.Services;

public class GraphicsProbeTests
{
    [Fact]
    public void Describe_NamesTheBackend_OrSaysSoftware()
    {
        Assert.Equal("Graphics: software (no GPU)", GraphicsProbe.Describe(null));
        Assert.Equal("Graphics: GPU (OpenGL)", GraphicsProbe.Describe("OpenGL"));
    }

    [AvaloniaFact]
    public void Attach_WritesOneLineAfterTheFirstDraw_AndLeavesNothingBehind()
    {
        var lines = new List<string>();
        var window = new Window { Width = 200, Height = 100 };
        GraphicsProbe.Attach(window, lines.Add);
        Assert.Empty(lines);
        window.Show();
        Render(window);
        Assert.Equal(["Graphics: software (no GPU)"], lines); // headless Skia draws without a GPU
        Assert.Null(ElementComposition.GetElementChildVisual(window));

        Render(window);
        window.Hide();
        window.Show(); // raises Opened again
        Render(window);
        Assert.Single(lines);
        Assert.Null(ElementComposition.GetElementChildVisual(window));
        window.Close();
    }

    [AvaloniaFact]
    public void Attach_FailureWhileDrawing_WritesUnknownOnce()
    {
        var lines = new List<string>();
        var window = new Window { Width = 200, Height = 100 };
        GraphicsProbe.Attach(window, lines.Add, _ => throw new InvalidOperationException("no lease"));
        window.Show();
        Render(window);
        Render(window);
        Assert.Equal(["Graphics: unknown"], lines);
        Assert.Null(ElementComposition.GetElementChildVisual(window));
        window.Close();
    }

    [AvaloniaFact]
    public void Attach_ThrowingWrite_DoesNotEscape_AndIsNotRepeated()
    {
        var calls = 0;
        var window = new Window { Width = 200, Height = 100 };
        GraphicsProbe.Attach(window, _ =>
        {
            calls++;
            throw new IOException("disk full");
        });
        window.Show();
        Render(window);
        Render(window);
        Assert.Equal(1, calls);
        Assert.True(window.IsVisible);
        window.Close();
    }

    private static void Render(Window window)
    {
        window.InvalidateVisual();
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.CaptureRenderedFrame()?.Dispose();
        }
        Dispatcher.UIThread.RunJobs();
    }
}
