using EternitiesMap.App.Presentation;
using EternitiesMap.App.Tests.TestSupport;
using EternitiesMap.App.ViewModels;

namespace EternitiesMap.App.Tests.ViewModels;

public sealed class ErrorNoticeTests : IDisposable
{
    private readonly StartMenuFixture _f = new();

    public void Dispose() => _f.Dispose();

    private MainWindowViewModel Main() => new(new FakeClock(), _f.Links, (_, _) => new FakeImages());

    [Fact]
    public void ShowNotice_Dismiss_ClearsIt()
    {
        var main = Main();
        main.ShowNotice(ErrorCards.Get(ErrorCards.Unhandled), "details", "/tmp/log.txt");
        var notice = Assert.IsType<ErrorNoticeViewModel>(main.Notice);
        Assert.Equal("Something Has Gone Wrong", notice.Card.Name);
        Assert.True(notice.HasDetails);
        Assert.True(notice.HasLog);
        Assert.False(notice.CanQuit);
        notice.DismissCommand.Execute(null);
        Assert.Null(main.Notice);
    }

    [Fact]
    public void Quit_RunsTheQuitAction()
    {
        var main = Main();
        var quits = 0;
        main.ShowNotice(ErrorCards.Get(ErrorCards.Unhandled), null, null, () => quits++);
        Assert.True(main.Notice!.CanQuit);
        Assert.False(main.Notice.HasDetails);
        main.Notice.QuitCommand.Execute(null);
        Assert.Equal(1, quits);
    }

    [Fact]
    public void NewGame_NothingEnabled_ShowsAnEmptyWorld()
    {
        _f.WritePack(_f.BuiltIn, "one", StartMenuFixture.Pack("one", defaultEnabled: false));
        var main = Main();
        var menu = _f.Menu();
        main.ShowMenu(menu);

        menu.NewGameCommand.Execute(null);

        Assert.Equal("An Empty World", main.Notice?.Card.Name);
        Assert.Equal(menu.Banner, main.Notice!.Details); // the reason is on the card's notice too
        Assert.Empty(_f.Started);
    }

    [Fact]
    public async Task CopyReport_CopiesTheLogFile_ReportOnGitHub_OpensANewIssue()
    {
        var log = Path.Combine(Path.GetTempPath(), $"emap-crash-test-{Guid.NewGuid():N}.txt");
        File.WriteAllText(log, "the report");
        var main = Main();
        string? copied = null;
        main.CopyText = t => { copied = t; return Task.CompletedTask; };
        main.ShowNotice(ErrorCards.Get(ErrorCards.Unhandled), "ui boom", log);

        await main.Notice!.CopyReportCommand.ExecuteAsync(null);
        Assert.Equal("the report", copied);
        Assert.Equal("Report copied — paste it into your bug report", main.Notice.CopyStatus);

        await main.Notice!.ReportOnGitHubCommand.ExecuteAsync(null);
        var uri = Assert.Single(_f.Links.Opened);
        Assert.StartsWith("https://github.com/usulrasolas/PCEternitiesMap/issues/new", uri.ToString());
        Assert.Contains("ui%20boom", uri.AbsoluteUri);

        _f.Links.Succeeds = false;
        await main.Notice.OpenLogFolderCommand.ExecuteAsync(null);
        Assert.Equal("Couldn't open the log folder", main.Notice.CopyStatus);
        await main.Notice.ReportOnGitHubCommand.ExecuteAsync(null);
        Assert.Equal("Couldn't open GitHub in your browser", main.Notice.CopyStatus);
        File.Delete(log);
    }

    [Fact]
    public async Task CopyReport_ClipboardFailure_ShowsMessage()
    {
        var log = Path.Combine(Path.GetTempPath(), $"emap-crash-test-{Guid.NewGuid():N}.txt");
        File.WriteAllText(log, "the report");
        var main = Main();
        main.CopyText = _ => Task.FromException(new InvalidOperationException("no clipboard"));
        main.ShowNotice(ErrorCards.Get(ErrorCards.Unhandled), "ui boom", log);

        await main.Notice!.CopyReportCommand.ExecuteAsync(null);

        Assert.Contains("Couldn't copy the report", main.Notice.CopyStatus);
        File.Delete(log);
    }

    [Fact]
    public void DescribeState_Board_ListsGameAndRecentMessages()
    {
        _f.WritePack(_f.BuiltIn, "one", StartMenuFixture.Pack("one", cards: string.Join(", ", Enumerable.Range(1, 9).Select(i =>
            $$"""{ "id": "p{{i}}", "name": "Plane {{i}}", "kind": "plane", "scryfallId": "0000aaaa-0000-4000-8000-00000000000{{i}}" }"""))));
        var main = Main();
        var menu = _f.Menu();
        main.ShowMenu(menu);
        menu.NewGameCommand.Execute(null);
        main.ShowGame(_f.Started[0], _f.Services(), []);

        var text = main.DescribeState();
        Assert.Contains("Screen: board", text);
        Assert.Contains("Deck: 4 cards", text);
        Assert.Contains("Active: Plane", text);
        Assert.Contains("\"PhenomenonMode\"", text); // the settings, as saved
        Assert.Contains("Enabled card sets: one", text);
    }
}
