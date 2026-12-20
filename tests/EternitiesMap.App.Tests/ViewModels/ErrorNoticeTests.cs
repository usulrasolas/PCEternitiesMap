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
}
