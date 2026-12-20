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
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (catalog, _) =>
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

    private sealed class FakeBitmap : IDisposable
    {
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }

    [Fact]
    public void MainWindow_ImageCache_ReusedPerCatalog_DisposedWhenReplacedAndOnClose()
    {
        _f.WritePack(_f.BuiltIn, "one", StartMenuFixture.Pack("one", cards:
            """{ "id": "a", "name": "A", "kind": "plane", "image": "a.jpg" }, { "id": "b", "name": "B", "kind": "plane", "image": "b.jpg" }"""));
        File.WriteAllText(Path.Combine(_f.BuiltIn, "one", "a.jpg"), "x");
        File.WriteAllText(Path.Combine(_f.BuiltIn, "one", "b.jpg"), "x");
        var placeholder = new FakeBitmap();
        var loaded = new List<FakeBitmap>();
        var caches = 0;
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (catalog, _) =>
        {
            caches++;
            return new ImageCache(catalog, _ =>
            {
                var bitmap = new FakeBitmap();
                loaded.Add(bitmap);
                return bitmap;
            }, placeholder);
        });
        var menu = new StartMenuViewModel(_f.Services(), _f.Links, main.ShowGame, _f.User, new SystemRandom(1));
        main.ShowMenu(menu);

        menu.NewGameCommand.Execute(null);
        ((BoardViewModel)main.Current).MenuCommand.Execute(null);
        ((BoardViewModel)main.Current).Overlay!.Buttons[0].Command.Execute(null);
        menu.NewGameCommand.Execute(null);

        Assert.Equal(1, caches); // same catalog: same cache
        Assert.Equal(2, loaded.Count); // each card's image decoded once across both games
        var firstGame = loaded.ToList();

        ((BoardViewModel)main.Current).MenuCommand.Execute(null);
        ((BoardViewModel)main.Current).Overlay!.Buttons[0].Command.Execute(null);
        menu.ReloadPacksCommand.Execute(null);
        menu.NewGameCommand.Execute(null);

        Assert.Equal(2, caches); // new catalog: new cache
        Assert.All(firstGame, b => Assert.True(b.Disposed));
        var secondGame = loaded.Except(firstGame).ToList();
        Assert.NotEmpty(secondGame);
        Assert.All(secondGame, b => Assert.False(b.Disposed));

        main.Dispose(); // the main window closed
        Assert.All(secondGame, b => Assert.True(b.Disposed));
        Assert.False(placeholder.Disposed);
    }
}
