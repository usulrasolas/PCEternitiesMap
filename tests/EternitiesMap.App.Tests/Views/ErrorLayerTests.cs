using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EternitiesMap.App.Presentation;
using EternitiesMap.App.Tests.TestSupport;
using EternitiesMap.App.Tests.ViewModels;
using EternitiesMap.App.ViewModels;
using EternitiesMap.App.Views;

namespace EternitiesMap.App.Tests.Views;

/// <summary>The error layer of the main window: what it shows about the report under the card.</summary>
public sealed class ErrorLayerTests : IDisposable
{
    private readonly StartMenuFixture _f = new();

    public void Dispose() => _f.Dispose();

    private (MainWindow Window, MainWindowViewModel Main) Show()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        main.ShowMenu(_f.Menu());
        var window = new MainWindow { DataContext = main, Width = 1280, Height = 800 };
        window.Show();
        return (window, main);
    }

    private static SelectableTextBlock Text(Window window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return window.GetVisualDescendants().OfType<SelectableTextBlock>().Single(t => t.Name == name);
    }

    [AvaloniaFact]
    public void Fingerprint_IsShownUnderTheLogPath_OnThePanel()
    {
        var (window, main) = Show();
        main.ShowNotice(ErrorCards.Get(ErrorCards.MajorLogic), "boom", "/tmp/crash.txt", null, "1a2b3c4d");

        var code = Text(window, "ErrorFingerprint");
        var path = Text(window, "ErrorLogPath");

        Assert.True(code.IsEffectivelyVisible);
        Assert.Equal("Error code 1a2b3c4d", code.Text);
        Assert.True(path.IsEffectivelyVisible);
        // Same panel as the path (never bare on the scrim, where bright card art leaves text unreadable).
        var panel = code.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("panel"));
        Assert.Contains(panel, path.GetVisualAncestors());
        Assert.True(code.Bounds.Top >= path.Bounds.Bottom);
    }

    [AvaloniaFact]
    public void Fingerprint_WithoutAReport_IsStillShown_AndThePathIsNot()
    {
        var (window, main) = Show();
        main.ShowNotice(ErrorCards.Get(ErrorCards.MajorLogic), "boom", null, null, "1a2b3c4d");

        Assert.True(Text(window, "ErrorFingerprint").IsEffectivelyVisible);
        Assert.False(Text(window, "ErrorLogPath").IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void NoFingerprint_ShowsNoCode()
    {
        var (window, main) = Show();
        main.ShowNotice(ErrorCards.Get(ErrorCards.MajorLogic), "boom", "/tmp/crash.txt");
        Assert.False(Text(window, "ErrorFingerprint").IsEffectivelyVisible);
        Assert.True(Text(window, "ErrorLogPath").IsEffectivelyVisible);

        main.ShowNotice(ErrorCards.Get(ErrorCards.NoPlanes), "nothing enabled");
        Assert.False(Text(window, "ErrorFingerprint").IsEffectivelyVisible);
        Assert.False(Text(window, "ErrorLogPath").IsEffectivelyVisible);
    }
    [AvaloniaFact]
    public void MoreErrors_AppearOnThePanel_WhenOneIsCounted_AndNotBefore()
    {
        var (window, main) = Show();
        main.ShowNotice(ErrorCards.Get(ErrorCards.MajorLogic), "boom", "/tmp/crash.txt", null, "1a2b3c4d");
        TextBlock More()
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            return window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "ErrorMore");
        }
        Assert.False(More().IsEffectivelyVisible);

        main.Notice!.AddFollowUp(ErrorCards.Get(ErrorCards.Unhandled), "deadbeef");

        var more = More();
        Assert.True(more.IsEffectivelyVisible);
        Assert.Equal("+1 more error since this one (latest: Something Has Gone Wrong, error code deadbeef). Their reports are in the log folder.", more.Text);
        var panel = more.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("panel"));
        Assert.Contains(panel, Text(window, "ErrorFingerprint").GetVisualAncestors());
    }

    [AvaloniaFact]
    public void MoreErrors_OnACardWithNoReportOrCode_StillShowThePanel()
    {
        var (window, main) = Show();
        main.ShowNotice(ErrorCards.Get(ErrorCards.NoPlanes), "nothing enabled");
        main.Notice!.AddFollowUp(ErrorCards.Get(ErrorCards.Unhandled), null);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var more = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "ErrorMore");
        Assert.True(more.IsEffectivelyVisible);
        Assert.Contains("(latest: Something Has Gone Wrong)", more.Text);
    }
}
