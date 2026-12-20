using CommunityToolkit.Mvvm.ComponentModel;
using EternitiesMap.App.Services;
using EternitiesMap.Core;
using EternitiesMap.Packs;

namespace EternitiesMap.App.ViewModels;

/// <param name="imagesFor">Creates the image source for a game from the catalog current at its start (so a reload in the menu is picked up).</param>
public sealed partial class MainWindowViewModel(IClock clock, ILinkOpener links, Func<PackCatalog, IImageSource> imagesFor)
    : ViewModelBase
{
    private StartMenuViewModel? _menu;

    /// <summary>The screen currently shown (start menu or board).</summary>
    [ObservableProperty]
    private ViewModelBase _current = new PlaceholderViewModel("Eternities Map");

    /// <summary>Shows the start menu; the same instance is shown again when the players leave a game.</summary>
    public void ShowMenu(StartMenuViewModel menu)
    {
        _menu = menu;
        Current = menu;
    }

    /// <summary>Switches to the board for a started game.</summary>
    public void ShowGame(Game game, AppServices services) =>
        Current = new BoardViewModel(game, imagesFor(services.Catalog), clock, links, BackToMenu);

    private void BackToMenu()
    {
        if (_menu is null) return;
        _menu.ReturnedFromGame();
        Current = _menu;
    }
}

/// <summary>Shown before the start menu is ready.</summary>
public sealed class PlaceholderViewModel(string text) : ViewModelBase
{
    public string Text { get; } = text;
}
