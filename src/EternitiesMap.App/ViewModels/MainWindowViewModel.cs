using CommunityToolkit.Mvvm.ComponentModel;
using EternitiesMap.App.Presentation;
using EternitiesMap.App.Services;
using EternitiesMap.Core;
using EternitiesMap.Core.Events;
using EternitiesMap.Packs;
using EternitiesMap.Packs.Images;

namespace EternitiesMap.App.ViewModels;

/// <summary>Switches between the start menu and the board; owns the image cache and the board's background image download.</summary>
public sealed partial class MainWindowViewModel : ViewModelBase, IDisposable
{
    private readonly IClock _clock;
    private readonly ILinkOpener _links;
    private readonly Func<PackCatalog, bool, IImageSource> _imagesFor;
    private readonly ScryfallDownloader? _downloader;
    private readonly IUiDispatcher? _dispatcher;

    private PackCatalog? _imagesCatalog;
    private bool _imagesUseScryfall;
    private IImageSource? _images;
    private readonly object _downloadGate = new();
    private CancellationTokenSource? _download;
    private StartMenuViewModel? _menu;

    /// <param name="imagesFor">
    /// Creates the image source for a catalog and the "use Scryfall images" setting. One is kept and reused for every game with
    /// the same catalog instance and setting; when either changes the old one is replaced, and disposed (with
    /// <see cref="Dispose"/> on close) when it is <see cref="IDisposable"/>.
    /// </param>
    /// <param name="downloader">Fetches the deck's missing Scryfall images in the background at game start (setting on); null: never.</param>
    /// <param name="dispatcher">Brings the downloader's "image stored" notifications onto the UI thread; required with a downloader.</param>
    public MainWindowViewModel(IClock clock, ILinkOpener links, Func<PackCatalog, bool, IImageSource> imagesFor,
        ScryfallDownloader? downloader = null, IUiDispatcher? dispatcher = null)
    {
        if (downloader is not null && dispatcher is null)
            throw new ArgumentNullException(nameof(dispatcher), "A downloader needs a dispatcher");
        _clock = clock;
        _links = links;
        _imagesFor = imagesFor;
        _downloader = downloader;
        _dispatcher = dispatcher;
        if (_downloader is not null) _downloader.ImageStored += OnImageStored;
    }

    /// <summary>The download started with the current game; null when none was started.</summary>
    internal Task<DownloadSummary>? BackgroundDownload { get; private set; }

    /// <summary>The screen currently shown (start menu or board).</summary>
    [ObservableProperty]
    private ViewModelBase _current = new PlaceholderViewModel("Eternities Map");

    /// <summary>Stops the background download and releases the board and the image cache (call when the main window closes).</summary>
    public void Dispose()
    {
        if (_downloader is not null) _downloader.ImageStored -= OnImageStored;
        CancelDownload();
        (Current as BoardViewModel)?.Dispose();
        ReleaseImages();
    }

    /// <summary>The start menu in use (the one shown again when the players leave a game); null before the first.</summary>
    public StartMenuViewModel? Menu => _menu;

    /// <summary>Shows the start menu; the same instance is shown again when the players leave a game.</summary>
    /// <param name="recreate">Builds a new menu when the language changes; null: the menu is kept as it is.</param>
    public void ShowMenu(StartMenuViewModel menu, Func<StartMenuViewModel>? recreate = null)
    {
        _menu = menu;
        menu.ShowError = (card, details) => ShowNotice(card, details);
        menu.LanguageChanged = recreate is null ? null : () => Rebuild(menu, recreate);
        Current = menu;
    }

    private void Rebuild(StartMenuViewModel old, Func<StartMenuViewModel> recreate)
    {
        if (!ReferenceEquals(Current, old)) return;
        // Card packs carry translated text too.
        old.Services.Reload();
        if (CrashReporter.Current?.AppLog is { } log)
            foreach (var warning in old.Services.LogWarnings) log.Write("Reload warning: " + warning);
        var menu = recreate();
        menu.ContinueFrom(old);
        // Through a different screen first: the view would otherwise be reused, keeping its x:Static text.
        Current = new PlaceholderViewModel("");
        ShowMenu(menu, recreate);
    }

    /// <summary>The error card shown over everything; null when there is none.</summary>
    [ObservableProperty]
    private ErrorNoticeViewModel? _notice;

    /// <summary>Shows an error card (replacing any shown); "OK" closes it, "Quit" (when given) runs <paramref name="quit"/>.</summary>
    /// <param name="fingerprint">The error's short code (Services/ErrorFingerprint), shown so it can be quoted; null: none.</param>
    /// <param name="earlierErrors">Errors this card takes the place of (CrashReporter.Raise); 0: none.</param>
    /// <param name="logFolder">For a notice with no report: the folder its "Open log folder" button opens; null: the report's.</param>
    public void ShowNotice(ErrorCard card, string? details, string? logPath = null, Action? quit = null, string? fingerprint = null,
        int earlierErrors = 0, string? logFolder = null) =>
        Notice = new ErrorNoticeViewModel(card, details, logPath, () => Notice = null, quit,
            path => _links.OpenFolderAsync(path),
            CopyText is { } copy ? async text => { await copy(text); return true; } : null,
            uri => _links.OpenAsync(uri), fingerprint, earlierErrors, logFolder);

    /// <summary>Puts text on the clipboard (set by the app once the window exists); null: "Copy report" is unavailable.</summary>
    public Func<string, Task>? CopyText { get; set; }

    private AppServices? _services;

    // Every name a game was started with in this run. The tracker only lists who is still playing, and a report
    // written after the players left the game (a late error from it, say) can still mention them.
    private readonly List<string> _playedNames = [];

    /// <summary>
    /// The players' names for crash reports to leave out (Services/Redactor): everyone who played in this run, those
    /// playing now, and the names typed on the start menu. Empty when turn tracking was never used.
    /// </summary>
    public IReadOnlyList<string> PlayerNames()
    {
        var now = (Current as BoardViewModel)?.Tracker?.Players.Select(p => p.Name) ?? [];
        IEnumerable<string> typed = [];
        try { typed = _menu?.Players.Names.Select(n => n.Name).ToList() ?? []; }
        catch (InvalidOperationException) { /* read off the UI thread while the list changed: the rest still counts */ }
        return _playedNames.Concat(now).Concat(typed).Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => n.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// The app's state for a crash report: the screen, the saved settings, the enabled card sets and, during a game, the
    /// game itself and its recent messages. Never mentions anything outside the app.
    /// </summary>
    public string DescribeState()
    {
        var services = _services ?? _menu?.Services;
        var lines = new List<string> { $"Screen: {(Current is BoardViewModel ? "board" : Current is StartMenuViewModel ? "start menu" : "other")}" };
        if (services is not null)
        {
            lines.Add("Enabled card sets: " + string.Join(", ", services.Catalog.Packs
                .Where(p => services.Resolve().IsPackEnabled(p.Pack.Manifest.Id))
                .Select(p => p.Pack.Manifest.Id + (p.OverridesBuiltIn ? " (user override)" : ""))));
            if (services.Catalog.Failures.Count > 0)
                lines.Add("Card sets that failed to load: " + string.Join("; ", services.Catalog.Failures.Select(f => $"{f.Folder}: {f.Error}")));
            lines.Add("Settings: " + System.Text.Json.JsonSerializer.Serialize(services.Settings));
        }
        if (ErrorCards.LoadError is { } cardsError) lines.Add("Error cards: " + cardsError);
        if (Current is BoardViewModel board) lines.Add(board.Describe());
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// Switches to the board for a started game; <paramref name="startEvents"/> are shown as its first toasts.
    /// With Scryfall images on, the deck's missing images are then fetched in the background — the board never waits for them.
    /// </summary>
    public void ShowGame(Game game, AppServices services, IReadOnlyList<GameEvent> startEvents)
    {
        var useScryfall = services.Settings.UseScryfallImages;
        var reuseImages = _images is not null && ReferenceEquals(services.Catalog, _imagesCatalog)
            && useScryfall == _imagesUseScryfall;
        IImageSource images;
        var createdNewImages = false;
        if (reuseImages)
        {
            images = _images!;
        }
        else
        {
            // Build the new image source before touching the old board/cache: a throwing factory or board
            // constructor must leave the previous game (and its images) fully intact.
            images = _imagesFor(services.Catalog, useScryfall);
            createdNewImages = !ReferenceEquals(images, _images);
        }

        BoardViewModel board;
        try
        {
            board = new BoardViewModel(game, images, _clock, _links, BackToMenu, startEvents,
                services.Settings.MovingStars, services.Settings.TwinklingStars);
        }
        catch
        {
            if (createdNewImages) (images as IDisposable)?.Dispose();
            throw;
        }

        // Commit: switch the screen first, then release the previous board and (if replaced) its image cache.
        CancelDownload();
        var oldBoard = Current as BoardViewModel;
        var oldImages = _images;
        _images = images;
        _imagesCatalog = services.Catalog;
        _imagesUseScryfall = useScryfall;
        _services = services;
        foreach (var name in game.State.Turns?.Players ?? [])
            if (!_playedNames.Contains(name, StringComparer.OrdinalIgnoreCase)) _playedNames.Add(name);
        Current = board;
        oldBoard?.Dispose();
        if (!ReferenceEquals(oldImages, images)) (oldImages as IDisposable)?.Dispose();
        if (useScryfall && _downloader is not null)
            StartDownload(_downloader, DeckAssembler.EnabledCards(services.Catalog, services.Resolve()));
    }

    private void StartDownload(ScryfallDownloader downloader, IReadOnlyList<Core.Cards.CardDef> cards)
    {
        var cts = new CancellationTokenSource();
        lock (_downloadGate) _download = cts;
        // Task.Run: even the first (synchronous) part of a request must not hold up showing the board.
        var download = Task.Run(() => downloader.DownloadMissingAsync(cards, null, cts.Token));
        BackgroundDownload = download;
        // Dispose only after the download finishes, and only while holding the gate so a concurrent Cancel can't
        // overlap a callback still reading the token.
        _ = download.ContinueWith(_ =>
        {
            lock (_downloadGate)
            {
                if (ReferenceEquals(_download, cts)) _download = null;
                try { cts.Dispose(); }
                catch (Exception) { /* disposal must never escape into an unobserved continuation */ }
            }
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private void CancelDownload()
    {
        lock (_downloadGate)
        {
            var cts = _download;
            _download = null;
            if (cts is null) return;
            // Cancel while holding the gate: the continuation can then only dispose after Cancel returns.
            try { cts.Cancel(); }
            catch (Exception) { /* already disposed, or a token callback threw: cancelling must not crash the UI */ }
        }
    }

    /// <summary>On the downloading thread: the cache is touched on the UI thread only.</summary>
    private void OnImageStored(string scryfallId) => _dispatcher!.Post(() => _images?.Invalidate(scryfallId));

    private void ReleaseImages()
    {
        (_images as IDisposable)?.Dispose();
        _images = null;
        _imagesCatalog = null;
    }

    private void BackToMenu()
    {
        if (_menu is null) return;
        CancelDownload();
        (Current as BoardViewModel)?.Dispose();
        _menu.ReturnedFromGame();
        Current = _menu;
    }
}

/// <summary>Shown before the start menu is ready.</summary>
public sealed class PlaceholderViewModel(string text) : ViewModelBase
{
    public string Text { get; } = text;
}
