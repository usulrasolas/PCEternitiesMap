using EternitiesMap.App.Presentation;
using EternitiesMap.App.Services;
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
        Assert.StartsWith("https://github.com/usulrasolas/PCEternitiesMap/issues/new?template=bug_report.yml&", uri.AbsoluteUri);
        Assert.Contains("ui%20boom", uri.AbsoluteUri);
        Assert.DoesNotContain("the%20report", uri.AbsoluteUri); // the report is pasted, never put in the link

        _f.Links.Succeeds = false;
        await main.Notice.OpenLogFolderCommand.ExecuteAsync(null);
        Assert.Equal("Couldn't open the log folder", main.Notice.CopyStatus);
        await main.Notice.ReportOnGitHubCommand.ExecuteAsync(null);
        Assert.Equal("Couldn't open GitHub in your browser", main.Notice.CopyStatus);
        File.Delete(log);
    }

    private static Dictionary<string, string> Query(Uri uri) => uri.Query.TrimStart('?').Split('&')
        .Select(part => part.Split('=', 2))
        .ToDictionary(pair => pair[0], pair => Uri.UnescapeDataString(pair[1]));

    [Fact]
    public void IssueUri_FillsTheFormsFields_ByTheirIds()
    {
        var main = Main();
        var card = ErrorCards.Get(ErrorCards.MajorLogic);
        main.ShowNotice(card, "The roll was cancelled", "/tmp/log.txt", null, "1a2b3c4d");

        var uri = main.Notice!.IssueUri();
        var query = Query(uri);

        Assert.Equal("https://github.com/usulrasolas/PCEternitiesMap/issues/new", uri.GetLeftPart(UriPartial.Path));
        Assert.Equal(["template", "title", "version", "os", "error-card", "error-code"], query.Keys);
        Assert.Equal("bug_report.yml", query["template"]);
        Assert.Equal($"[1a2b3c4d] {card.Name}: The roll was cancelled", query["title"]);
        Assert.Equal(CrashLog.AppVersion, query["version"]);
        Assert.StartsWith(System.Runtime.InteropServices.RuntimeInformation.OSDescription, query["os"]);
        Assert.Equal($"{card.Name} (major-logic)", query["error-card"]);
        Assert.Equal("1a2b3c4d", query["error-code"]);
        // The form applies its own label, and the report is pasted by the player.
        Assert.DoesNotContain("labels=", uri.Query);
        Assert.DoesNotContain("body=", uri.Query);
        Assert.DoesNotContain("report=", uri.Query);
    }

    [Fact]
    public void IssueUri_TheFormOnDisk_HasEveryFieldTheLinkFills()
    {
        var main = Main();
        main.ShowNotice(ErrorCards.Get(ErrorCards.MajorLogic), "x", null, null, "1a2b3c4d");
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, ".github"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        var form = File.ReadAllText(Path.Combine(dir!, ".github", "ISSUE_TEMPLATE", ErrorNoticeViewModel.IssueTemplate));

        foreach (var id in Query(main.Notice!.IssueUri()).Keys.Except(["template", "title"]))
            Assert.Contains($"id: {id}\n", form.ReplaceLineEndings("\n"));
        foreach (var id in new[] { "what-happened", "steps", "card-sets", "report" })
            Assert.Contains($"id: {id}\n", form.ReplaceLineEndings("\n"));
        Assert.False(File.Exists(Path.Combine(dir!, ".github", "ISSUE_TEMPLATE", "bug_report.md"))); // one bug template, not two
    }

    [Fact]
    public void IssueUri_NoFingerprint_TitleIsTheCardAndTheDetails_AndTheCodeIsLeftOut()
    {
        var main = Main();
        var card = ErrorCards.Get(ErrorCards.NoPlanes);
        main.ShowNotice(card, null);

        var query = Query(main.Notice!.IssueUri());

        Assert.Equal($"{card.Name}: {card.Meaning}".Length > 120 ? 120 : $"{card.Name}: {card.Meaning}".Length, query["title"].Length);
        Assert.StartsWith(card.Name + ": ", query["title"]);
        Assert.False(query.ContainsKey("error-code"));
        Assert.Null(main.Notice.Fingerprint);
        Assert.False(main.Notice.HasFingerprint);
        Assert.False(main.Notice.HasReportInfo);
        Assert.Equal("", main.Notice.FingerprintText);
    }

    [Fact]
    public void IssueUri_VeryLongDetails_TitleIsCutTo120_AndTheLinkStaysShort()
    {
        var main = Main();
        // Worst case for the link: every character takes nine once escaped.
        var details = string.Concat(Enumerable.Repeat("线\n\"&#%é", 20_000));
        main.ShowNotice(ErrorCards.Get(ErrorCards.Unhandled), details, "/tmp/log.txt", null, "1a2b3c4d");

        var uri = main.Notice!.IssueUri();
        var title = Query(uri)["title"];

        Assert.Equal(120, title.Length);
        Assert.StartsWith("[1a2b3c4d] Something Has Gone Wrong: 线", title);
        Assert.EndsWith("...", title);
        Assert.DoesNotContain('\n', title);
        Assert.True(uri.AbsoluteUri.Length < 4_000, $"the link is {uri.AbsoluteUri.Length} characters");
    }

    [Fact]
    public void Fingerprint_Blank_CountsAsNone()
    {
        var main = Main();
        main.ShowNotice(ErrorCards.Get(ErrorCards.Unhandled), "x", "/tmp/log.txt", null, "  ");
        Assert.Null(main.Notice!.Fingerprint);
        Assert.True(main.Notice.HasReportInfo); // the report's path is still shown
    }

    [Fact]
    public void PlayerNames_AreThoseTheGameStartedWith_AndNoneOffTheBoard()
    {
        var main = Main();
        main.ShowMenu(_f.Menu());
        Assert.Empty(main.PlayerNames());

        var game = TestGames.Create(TestCards.Planes(9), players: ["Ann", "Bob", "Cy"], start: true);
        main.ShowGame(game, _f.Services(), []);
        Assert.Equal(["Ann", "Bob", "Cy"], main.PlayerNames());

        // Removed from the game, but the messages so far can still name them.
        var board = Assert.IsType<BoardViewModel>(main.Current);
        board.Tracker!.RemoveCommand.Execute("Bob");
        Assert.DoesNotContain(board.Tracker.Players, p => p.Name == "Bob");
        Assert.Equal(["Ann", "Bob", "Cy"], main.PlayerNames());

        main.ShowGame(TestGames.Create(TestCards.Planes(9), start: true), _f.Services(), []);
        Assert.Empty(main.PlayerNames()); // no turn tracking: no names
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
