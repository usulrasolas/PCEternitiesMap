using EternitiesMap.App.Presentation;
using EternitiesMap.App.Services;
using EternitiesMap.App.Tests.TestSupport;
using EternitiesMap.App.ViewModels;
using EternitiesMap.Core;
using EternitiesMap.Core.Events;
using static EternitiesMap.App.Tests.TestSupport.TestCards;

namespace EternitiesMap.App.Tests.ViewModels;

/// <summary>Which errors become a plain message and which become a crash report.</summary>
[Collection(CrashReporterCollection.Name)]
public sealed class ErrorRoutingTests : IDisposable
{
    private readonly string _logs = Path.Combine(Path.GetTempPath(), "emap-routing-" + Guid.NewGuid().ToString("N"));
    private readonly StartMenuFixture _f = new();
    private readonly CrashReporter? _previous = CrashReporter.Current;

    public void Dispose()
    {
        CrashReporter.Current = _previous;
        _f.Dispose();
        if (Directory.Exists(_logs)) Directory.Delete(_logs, true);
    }

    private StartMenuViewModel MenuWithAPlayablePack()
    {
        _f.WritePack(_f.BuiltIn, "one", StartMenuFixture.Pack("one"));
        return _f.Menu();
    }

    private string[] Reports() => Directory.Exists(_logs) ? Directory.GetFiles(_logs, "crash-*.txt") : [];

    [Fact]
    public void NewGame_SetupProblem_IsABanner_NotACrash()
    {
        CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        var vm = MenuWithAPlayablePack();
        vm.CreateGame = _ => throw new GameSetupException("Duplicate card id \"x\".");

        vm.NewGameCommand.Execute(null);

        Assert.Equal("Couldn't start the game: Duplicate card id \"x\".", vm.Banner);
        Assert.Empty(_f.Started);
        Assert.Empty(Reports());
        Assert.True(vm.NewGameCommand.CanExecute(null));
    }

    /// <summary>ArgumentOutOfRangeException is an ArgumentException: the old catch showed such a bug as a setup banner.</summary>
    [Theory]
    [InlineData(typeof(ArgumentOutOfRangeException))]
    [InlineData(typeof(ArgumentNullException))]
    [InlineData(typeof(ArgumentException))]
    [InlineData(typeof(InvalidOperationException))]
    public void NewGame_Bug_IsNotShownAsASetupProblem_WithoutAReporterItPropagates(Type bug)
    {
        CrashReporter.Current = null;
        var vm = MenuWithAPlayablePack();
        var banner = vm.Banner;
        vm.CreateGame = _ => throw (Exception)Activator.CreateInstance(bug)!;

        Assert.Throws(bug, () => vm.NewGameCommand.Execute(null));

        Assert.Equal(banner, vm.Banner);
        Assert.Empty(_f.Started);
        Assert.True(vm.NewGameCommand.CanExecute(null));
    }

    [Fact]
    public void NewGame_Bug_WithAReporter_ShowsTheErrorCardAndWritesAReport()
    {
        var reporter = CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        var vm = MenuWithAPlayablePack();
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        main.ShowMenu(vm);
        using var watch = reporter.WatchUiThread(main, () => { });
        var banner = vm.Banner;
        vm.CreateGame = _ => throw new ArgumentOutOfRangeException("index", "engine bug");

        vm.NewGameCommand.Execute(null);

        Assert.Equal(ErrorCards.Unhandled, main.Notice?.Card.Id);
        Assert.Contains("ArgumentOutOfRangeException", File.ReadAllText(Assert.Single(Reports())));
        Assert.Equal(banner, vm.Banner);
        Assert.True(vm.NewGameCommand.CanExecute(null));
    }

    private sealed record UnmappedEvent : GameEvent;
    private sealed record OtherUnmappedEvent : GameEvent;

    [Fact]
    public void Board_UndescribableEvents_OneReportPerEventType_AndTheToastSaysSo()
    {
        CrashReporter.Current = new CrashReporter(new CrashLog(_logs));
        var source = Plane("P0");
        var game = TestGames.Create([source, .. Planes(8, from: 1)], start: true);

        using var board = new BoardViewModel(game, new FakeImages(), new FakeClock(), _f.Links, () => { },
            [new UnmappedEvent(), new UnmappedEvent(), new OtherUnmappedEvent(), new Reminder(source, "Must be seen", true)]);

        var reports = Reports();
        Assert.Equal(2, reports.Length);
        Assert.All(reports, r =>
        {
            Assert.DoesNotContain("-fatal", Path.GetFileName(r));
            Assert.Contains("Unmapped GameEvent type", File.ReadAllText(r));
        });
        var texts = board.Toasts.Log.Select(m => m.Text).Reverse().ToList(); // oldest first
        Assert.Equal(4, texts.Count);
        Assert.Contains("report was saved", texts[0]);
        Assert.DoesNotContain("report was saved", texts[1]); // same type again: no second report
        Assert.Contains("report was saved", texts[2]);
        Assert.Equal("Must be seen", texts[3]);
        // The reminder after the bad events still blocks the board until acknowledged.
        Assert.Equal(new PlayerMessage("Must be seen", MessageKind.MustAcknowledge), board.Modal);
        Assert.Equal(3, board.Toasts.Log.Count(m => m.IsWarning));
    }
}
