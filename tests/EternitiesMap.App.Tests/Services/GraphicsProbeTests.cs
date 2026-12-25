using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using EternitiesMap.App.Services;

namespace EternitiesMap.App.Tests.Services;

public class GraphicsProbeTests
{
    [Theory]
    [InlineData(null, null, "Graphics: software (no GPU)")]
    [InlineData("OpenGL", null, "Graphics: GPU (OpenGL)")]
    [InlineData("OpenGL", " \n", "Graphics: GPU (OpenGL)")]
    [InlineData("OpenGL", "ANGLE (NVIDIA, NVIDIA GeForce RTX 3060 Direct3D11 vs_5_0 ps_5_0, D3D11)",
        "Graphics: GPU (OpenGL; ANGLE (NVIDIA, NVIDIA GeForce RTX 3060 Direct3D11 vs_5_0 ps_5_0, D3D11))")]
    [InlineData("OpenGL", "llvmpipe (LLVM 20.1.2, 256 bits)", "Graphics: software (OpenGL; llvmpipe (LLVM 20.1.2, 256 bits))")]
    [InlineData("OpenGL", "softpipe", "Graphics: software (OpenGL; softpipe)")]
    [InlineData("OpenGL", "ANGLE (Microsoft, Microsoft Basic Render Driver Direct3D11 vs_5_0 ps_5_0, D3D11)",
        "Graphics: software (OpenGL; ANGLE (Microsoft, Microsoft Basic Render Driver Direct3D11 vs_5_0 ps_5_0, D3D11))")]
    [InlineData("OpenGL", "Google SWIFTSHADER", "Graphics: software (OpenGL; Google SWIFTSHADER)")]
    [InlineData("OpenGL", "GDI Generic", "Graphics: software (OpenGL; GDI Generic)")]
    [InlineData("OpenGL", "Some\nCard\t2\u20283\0", "Graphics: GPU (OpenGL; Some Card 2 3)")]
    public void Describe_NamesTheRenderer_AndTellsSoftwareFromGpu(string? backend, string? renderer, string line) =>
        Assert.Equal(line, GraphicsProbe.Describe(backend, renderer));

    [Fact]
    public void Describe_CapsTheRenderersName_ButStillKnowsASoftwareOne()
    {
        Assert.Equal($"Graphics: GPU (OpenGL; {new string('x', 200)})", GraphicsProbe.Describe("OpenGL", new string('x', 5000)));
        Assert.Equal($"Graphics: software (OpenGL; {new string('x', 200)})", GraphicsProbe.Describe("OpenGL", new string('x', 300) + "llvmpipe"));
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
