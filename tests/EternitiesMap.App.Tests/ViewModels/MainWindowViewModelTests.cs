using EternitiesMap.App.Services;
using EternitiesMap.App.Tests.TestSupport;
using EternitiesMap.App.ViewModels;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Packs;

namespace EternitiesMap.App.Tests.ViewModels;

public sealed class MainWindowViewModelTests : IDisposable
{
    private readonly StartMenuFixture _f = new();

    public void Dispose() => _f.Dispose();

    [Fact]
    public void MainWindow_NewGame_ShowsBoard_MenuReturnsToSameStartMenu()
    {
        _f.WritePack(_f.BuiltIn, "one", StartMenuFixture.Pack("one"));
        var catalogs = new List<PackCatalog>();
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, catalog =>
        {
            catalogs.Add(catalog);
            return new FakeImages();
        });
        var services = _f.Services();
        var menu = new StartMenuViewModel(services, _f.Links, main.ShowGame, _f.User, new SystemRandom(1));
        main.ShowMenu(menu);
        Assert.Same(menu, main.Current);

        menu.NewGameCommand.Execute(null);
        var board = Assert.IsType<BoardViewModel>(main.Current);
        Assert.Same(services.Catalog, Assert.Single(catalogs));
        Assert.NotEmpty(board.Toasts.Log); // the Start events reached the board

        board.MenuCommand.Execute(null);
        board.Overlay!.Buttons.Single(b => b.Label == "Leave").Command.Execute(null);

        Assert.Same(menu, main.Current);
        Assert.True(menu.NewGameCommand.CanExecute(null));

        // A reload in the menu is picked up by the next game's images.
        menu.ReloadPacksCommand.Execute(null);
        menu.NewGameCommand.Execute(null);
        Assert.IsType<BoardViewModel>(main.Current);
        Assert.Same(services.Catalog, catalogs[1]);
        Assert.NotSame(catalogs[0], catalogs[1]);
    }
}
