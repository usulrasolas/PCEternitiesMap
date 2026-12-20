using CommunityToolkit.Mvvm.ComponentModel;
using EternitiesMap.App.Services;
using EternitiesMap.Core;
using EternitiesMap.Core.Events;
using EternitiesMap.Packs;

namespace EternitiesMap.App.ViewModels;

/// <param name="imagesFor">
/// Creates the image source for a catalog. One is kept and reused for every game with the same catalog instance;
/// after a reload (new catalog) the old one is replaced, and disposed (with <see cref="Dispose"/> on close) when it is <see cref="IDisposable"/>.
/// </param>
public sealed partial class MainWindowViewModel(IClock clock, ILinkOpener links, Func<PackCatalog, IImageSource> imagesFor)
    : ViewModelBase, IDisposable
{
    private PackCatalog? _imagesCatalog;
    private IImageSource? _images;

    /// <summary>Releases the image cache (call when the main window closes).</summary>
    public void Dispose()
    {
        (_images as IDisposable)?.Dispose();
        _images = null;
        _imagesCatalog = null;
    }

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

    /// <summary>Switches to the board for a started game; <paramref name="startEvents"/> are shown as its first toasts.</summary>
    public void ShowGame(Game game, AppServices services, IReadOnlyList<GameEvent> startEvents) =>
        Current = new BoardViewModel(game, ImagesFor(services.Catalog), clock, links, BackToMenu, startEvents);

    private IImageSource ImagesFor(PackCatalog catalog)
    {
        if (_images is not null && ReferenceEquals(catalog, _imagesCatalog)) return _images;
        Dispose(); // the previous game's board is replaced right after this, so its images can go
        _imagesCatalog = catalog;
        return _images = imagesFor(catalog);
    }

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
