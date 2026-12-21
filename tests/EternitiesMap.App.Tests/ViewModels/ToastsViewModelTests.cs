using EternitiesMap.App.Presentation;
using EternitiesMap.App.Tests.TestSupport;
using EternitiesMap.App.ViewModels;

namespace EternitiesMap.App.Tests.ViewModels;

public class ToastsViewModelTests
{
    private static PlayerMessage Info(string text) => new(text, MessageKind.Info);

    [Fact]
    public void Toasts_MaxThreeVisible_AllLogged()
    {
        var toasts = new ToastsViewModel(new FakeClock());

        foreach (var text in new[] { "a", "b", "c", "d", "e" }) toasts.Add(Info(text));

        Assert.Equal(["c", "d", "e"], toasts.Visible.Select(m => m.Text));
        Assert.Equal(["e", "d", "c", "b", "a"], toasts.Log.Select(m => m.Text));
    }

    [Fact]
    public void Toasts_ExpireAfterFiveSeconds()
    {
        var clock = new FakeClock();
        var toasts = new ToastsViewModel(clock);
        toasts.Add(Info("first"));
        clock.Advance(TimeSpan.FromSeconds(2));
        toasts.Add(Info("second"));

        clock.Advance(TimeSpan.FromSeconds(2.9));
        Assert.Equal(["first", "second"], toasts.Visible.Select(m => m.Text));
        clock.Advance(TimeSpan.FromSeconds(0.1));
        Assert.Equal(["second"], toasts.Visible.Select(m => m.Text));
        clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Empty(toasts.Visible);
        Assert.Equal(2, toasts.Log.Count);
    }

    [Fact]
    public void Toasts_DroppedToast_CancelsItsTimer_EqualTextsHandledSeparately()
    {
        var clock = new FakeClock();
        var toasts = new ToastsViewModel(clock);
        toasts.Add(Info("same"));
        clock.Advance(TimeSpan.FromSeconds(1));
        foreach (var _ in Enumerable.Range(0, 3)) toasts.Add(Info("same"));

        Assert.Equal(3, toasts.Visible.Count);
        Assert.Equal(3, clock.PendingCount); // the dropped toast's timer is gone
        clock.Advance(TimeSpan.FromSeconds(4.5));
        Assert.Equal(3, toasts.Visible.Count);
        clock.Advance(TimeSpan.FromSeconds(0.5));
        Assert.Empty(toasts.Visible);
    }

    [Fact]
    public void Toasts_MustAcknowledge_LoggedButNotToasted()
    {
        var toasts = new ToastsViewModel(new FakeClock());
        toasts.Add(new PlayerMessage("Take 3 damage", MessageKind.MustAcknowledge));

        Assert.Empty(toasts.Visible);
        Assert.Equal("Take 3 damage", Assert.Single(toasts.Log).Text);
    }

    [Fact]
    public void Toasts_Dispose_CancelsVisibleTimers()
    {
        var clock = new FakeClock();
        var toasts = new ToastsViewModel(clock);
        toasts.Add(Info("one"));
        toasts.Add(Info("two"));
        Assert.Equal(2, clock.PendingCount);

        toasts.Dispose();

        Assert.Equal(0, clock.PendingCount);
        Assert.Empty(toasts.Visible);
        clock.Advance(TimeSpan.FromSeconds(10)); // nothing fires after dispose
        Assert.Empty(toasts.Visible);
    }
}
