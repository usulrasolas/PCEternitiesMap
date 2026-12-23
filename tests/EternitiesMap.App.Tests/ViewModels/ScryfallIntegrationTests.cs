using System.Collections.Concurrent;
using System.Diagnostics;
using EternitiesMap.App.Services;
using EternitiesMap.App.Tests.TestSupport;
using EternitiesMap.App.ViewModels;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Geometry;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Packs;
using EternitiesMap.Packs.Images;
using EternitiesMap.Packs.Settings;

namespace EternitiesMap.App.Tests.ViewModels;

/// <summary>Scryfall images in the app: the option, "Download images now", the background download and live tile refresh. No network.</summary>
public sealed class ScryfallIntegrationTests : IDisposable
{
    private const string Offline = "Scryfall couldn't be reached — using bundled images";
    private readonly StartMenuFixture _f = new();
    private readonly string _cacheDir = Path.Combine(Path.GetTempPath(), "emap-sfc-" + Guid.NewGuid().ToString("N"));
    private readonly FakeScryfallHandler _handler = new();
    private readonly ScryfallDiskCache _cache;
    private readonly ScryfallDownloader _downloader;

    public ScryfallIntegrationTests()
    {
        _cache = new ScryfallDiskCache(_cacheDir);
        _downloader = new ScryfallDownloader(new ScryfallClient(_handler, new RequestGate(TimeSpan.Zero, TimeProvider.System)), _cache);
    }

    public void Dispose()
    {
        _f.Dispose();
        if (Directory.Exists(_cacheDir)) Directory.Delete(_cacheDir, true);
    }

    private static string[] NewIds(int n) => Enumerable.Range(0, n).Select(_ => Guid.NewGuid().ToString("D")).ToArray();

    /// <summary>A pack whose cards c0, c1, … each have a local image (c.jpg) and the given Scryfall id.</summary>
    private void WritePack(string id, string[] scryfallIds, bool enabled = true)
    {
        var cards = string.Join(", ", scryfallIds.Select((sid, i) =>
            $$"""{ "id": "c{{i}}", "name": "C{{i}}", "kind": "plane", "image": "c.jpg", "scryfallId": "{{sid}}" }"""));
        _f.WritePack(_f.BuiltIn, id, StartMenuFixture.Pack(id, enabled, cards: cards));
        File.WriteAllText(Path.Combine(_f.BuiltIn, id, "c.jpg"), "x");
    }

    /// <summary>A pack with the given planes and phenomena, all with a local image and a Scryfall id.</summary>
    private void WriteKindPack(string id, string[] planeIds, string[] phenomenonIds)
    {
        var cards = string.Join(", ",
            planeIds.Select((sid, i) =>
                $$"""{ "id": "p{{i}}", "name": "P{{i}}", "kind": "plane", "image": "c.jpg", "scryfallId": "{{sid}}" }""")
            .Concat(phenomenonIds.Select((sid, i) =>
                $$"""{ "id": "x{{i}}", "name": "X{{i}}", "kind": "phenomenon", "image": "c.jpg", "scryfallId": "{{sid}}" }""")));
        _f.WritePack(_f.BuiltIn, id, StartMenuFixture.Pack(id, cards: cards));
        File.WriteAllText(Path.Combine(_f.BuiltIn, id, "c.jpg"), "x");
    }

    /// <summary>A start menu with the Scryfall setting on: downloading is only offered then.</summary>
    private StartMenuViewModel Menu(IUiDispatcher? ui = null, Action<Core.Game, AppServices, IReadOnlyList<Core.Events.GameEvent>>? onStart = null) =>
        new(_f.Services(), _f.Links, onStart ?? ((_, _, _) => { }), _f.User, new SystemRandom(1), _downloader, ui ?? new InlineDispatcher())
        {
            UseScryfallImages = true,
        };

    [Fact]
    public async Task StartMenu_ClearDownloadedImages_EmptiesTheCache()
    {
        var ids = NewIds(2);
        WritePack("one", ids);
        foreach (var id in ids) _handler.Serve(id);
        var menu = Menu();
        Assert.Equal("No downloaded images on this computer", menu.ImageCacheText);
        Assert.False(menu.ClearImageCacheCommand.CanExecute(null));

        await menu.DownloadImagesCommand.ExecuteAsync(null);
        Assert.StartsWith("Downloaded images: ", menu.ImageCacheText);
        Assert.True(menu.ClearImageCacheCommand.CanExecute(null));

        menu.ClearImageCacheCommand.Execute(null);
        Assert.Equal("Removed 2 downloaded images", menu.DownloadMessage);
        Assert.Equal("No downloaded images on this computer", menu.ImageCacheText);
        Assert.Null(_cache.PathFor(ids[0]));
        Assert.False(menu.ClearImageCacheCommand.CanExecute(null));
    }

    [Fact]
    public async Task StartMenu_Download_IsOnlyOfferedWhileTheScryfallSettingIsOn()
    {
        var id = NewIds(1)[0];
        WritePack("one", [id]);
        var menu = Menu();
        menu.UseScryfallImages = false;
        Assert.False(menu.DownloadImagesCommand.CanExecute(null));
        await menu.DownloadImagesCommand.ExecuteAsync(null);
        Assert.Empty(_handler.Requests);
        Assert.False(menu.HasDownloadProgress);

        menu.UseScryfallImages = true;
        Assert.True(menu.DownloadImagesCommand.CanExecute(null));
    }

    private sealed class FakeBitmap(string path) : IDisposable
    {
        public string Path { get; } = path;
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }

    private static readonly object Placeholder = new();

    private ImageCache NewCache(PackCatalog catalog, bool useScryfall) =>
        new(catalog, path => new FakeBitmap(path), Placeholder, null, _cache, useScryfall);

    // ---- Start menu ----

    [Fact]
    public void StartMenu_ToggleScryfall_Saves()
    {
        WritePack("one", NewIds(2));
        var menu = Menu();
        menu.UseScryfallImages = false; // the helper turns it on; start from the default
        Assert.False(_f.Store.Saved!.UseScryfallImages);

        menu.UseScryfallImages = true;

        Assert.True(_f.Store.Saved!.UseScryfallImages);
        _f.Store = new StartMenuFixture.FakeStore(new UserSettings { UseScryfallImages = true });
        Assert.True(Menu().UseScryfallImages);
    }

    [Fact]
    public async Task StartMenu_DownloadNow_ShowsProgressAndSummary()
    {
        var ids = NewIds(3);
        var disabled = NewIds(1);
        WritePack("one", ids);
        WritePack("two", disabled, enabled: false);
        _cache.Store(ids[2], FakeScryfallHandler.Jpeg);
        _handler.Serve(ids[0], ids[1]).Serve(disabled);
        var menu = Menu();
        var done = new List<int>();
        var downloading = new List<bool>();
        menu.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StartMenuViewModel.DownloadDone)) done.Add(menu.DownloadDone);
            if (e.PropertyName == nameof(StartMenuViewModel.IsDownloading)) downloading.Add(menu.IsDownloading);
        };

        await menu.DownloadImagesCommand.ExecuteAsync(null);

        Assert.Equal([1, 2, 3], done);
        Assert.Equal([true, false], downloading);
        Assert.Equal(3, menu.DownloadTotal);
        Assert.Equal("3 / 3 · 0 failed", menu.DownloadProgressText);
        Assert.Equal("Done: 2 downloaded, 1 already saved, 0 failed", menu.DownloadMessage);
        Assert.NotNull(_cache.PathFor(ids[0]));
        Assert.NotNull(_cache.PathFor(ids[1]));
        Assert.DoesNotContain(_handler.Requests, u => u.ToString().Contains(disabled[0])); // disabled pack: not downloaded
        Assert.True(menu.DownloadImagesCommand.CanExecute(null));
    }

    [Fact]
    public async Task StartMenu_DownloadRespectsIncludePhenomenaOff()
    {
        var ids = NewIds(3);
        WriteKindPack("one", [ids[0], ids[1]], [ids[2]]);
        _handler.Serve(ids);
        var menu = Menu();
        menu.Packs[0].Options.Single(o => o.Id == "includePhenomena").IsOn = false;

        await menu.DownloadImagesCommand.ExecuteAsync(null);

        Assert.Equal(2, menu.DownloadTotal);
        Assert.Equal("Done: 2 downloaded, 0 already saved, 0 failed", menu.DownloadMessage);
        Assert.NotNull(_cache.PathFor(ids[0]));
        Assert.NotNull(_cache.PathFor(ids[1]));
        Assert.Null(_cache.PathFor(ids[2]));
        Assert.DoesNotContain(_handler.Requests, u => u.ToString().Contains(ids[2]));
    }

    [Fact]
    public async Task StartMenu_DownloadRespectsIncludePlanesOff()
    {
        var ids = NewIds(2);
        WriteKindPack("one", [ids[0]], [ids[1]]);
        _handler.Serve(ids);
        var menu = Menu();
        menu.Packs[0].Options.Single(o => o.Id == "includePlanes").IsOn = false;

        await menu.DownloadImagesCommand.ExecuteAsync(null);

        Assert.Equal(1, menu.DownloadTotal);
        Assert.Equal("Done: 1 downloaded, 0 already saved, 0 failed", menu.DownloadMessage);
        Assert.Null(_cache.PathFor(ids[0]));
        Assert.NotNull(_cache.PathFor(ids[1]));
        Assert.DoesNotContain(_handler.Requests, u => u.ToString().Contains(ids[0]));
    }

    [Fact]
    public async Task StartMenu_DownloadOffline_ShowsMessage()
    {
        var ids = NewIds(6);
        WritePack("one", ids);
        _handler.Offline(ids);
        var menu = Menu();

        await menu.DownloadImagesCommand.ExecuteAsync(null);

        Assert.Equal(Offline, menu.DownloadMessage);
        Assert.Equal(6, menu.DownloadFailed);
        Assert.Equal("6 / 6 · 6 failed (last: Scryfall couldn't be reached)", menu.DownloadProgressText);
        Assert.False(menu.IsDownloading);
    }

    [Fact]
    public async Task StartMenu_DownloadSomeFail_ShowsLastError()
    {
        var ids = NewIds(3);
        WritePack("one", ids);
        _handler.Serve(ids[0], ids[1]); // ids[2] is unknown to the fake: 404
        var menu = Menu();
        var progressTexts = new List<string>();
        menu.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StartMenuViewModel.DownloadProgressText)) progressTexts.Add(menu.DownloadProgressText);
        };

        await menu.DownloadImagesCommand.ExecuteAsync(null);

        Assert.Contains("3 / 3 · 1 failed (last: Scryfall returned 404)", progressTexts);
        Assert.Equal("3 / 3 · 1 failed (last: Scryfall returned 404)", menu.DownloadProgressText);
        Assert.Equal("Done: 2 downloaded, 0 already saved, 1 failed (last: Scryfall returned 404)", menu.DownloadMessage);
    }

    [Fact]
    public async Task StartMenu_DownloadProgressThrows_StillFinishes()
    {
        var ids = NewIds(2);
        WritePack("one", ids);
        _handler.Serve(ids);
        var dispatcher = new QueuedDispatcher();
        var menu = Menu(dispatcher);
        // A throwing progress subscriber must not abort the download or escape the queued UI dispatcher.
        menu.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StartMenuViewModel.DownloadDone) && menu.DownloadDone > 0)
                throw new InvalidOperationException("boom");
        };

        var task = menu.DownloadImagesCommand.ExecuteAsync(null);
        var deadline = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            dispatcher.RunAll();
            if (deadline.Elapsed > TimeSpan.FromSeconds(10))
                Assert.Fail($"Download didn't finish within 10s: IsDownloading={menu.IsDownloading}, pending={dispatcher.Pending}, " +
                    $"message={menu.DownloadMessage}, task={task.Status}");
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }
        dispatcher.RunAll();
        await task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.False(menu.IsDownloading);
        Assert.Equal("Done: 2 downloaded, 0 already saved, 0 failed", menu.DownloadMessage);
        Assert.True(menu.DownloadImagesCommand.CanExecute(null));
        Assert.False(menu.CancelDownloadCommand.CanExecute(null));
    }

    [Fact]
    public async Task StartMenu_DownloadMessageSubscriberThrows_ThrottledQueuedDispatcherStillFinishes()
    {
        var ids = NewIds(2);
        WritePack("one", ids);
        _handler.Serve(ids);
        var dispatcher = new QueuedDispatcher();
        var menu = Menu(dispatcher);
        menu.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StartMenuViewModel.DownloadMessage))
                throw new InvalidOperationException("boom");
        };

        var task = menu.DownloadImagesCommand.ExecuteAsync(null);
        var deadline = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            // Throttled UI thread: one queued callback per turn instead of draining the whole queue at once.
            if (!dispatcher.RunOne())
                await Task.Delay(1, TestContext.Current.CancellationToken);
            if (deadline.Elapsed > TimeSpan.FromSeconds(10))
                Assert.Fail($"Download didn't finish within 10s: IsDownloading={menu.IsDownloading}, pending={dispatcher.Pending}, " +
                    $"message={menu.DownloadMessage}, task={task.Status}");
        }
        await task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.False(menu.IsDownloading);
        Assert.True(menu.DownloadImagesCommand.CanExecute(null));
        Assert.False(menu.CancelDownloadCommand.CanExecute(null));
        Assert.Equal("Done: 2 downloaded, 0 already saved, 0 failed", menu.DownloadMessage);
    }

    [Fact]
    public async Task StartMenu_DownloadDispatcherPostThrows_StillFinishesAndCanDownloadAgain()
    {
        var ids = NewIds(2);
        WritePack("one", ids);
        _handler.Serve(ids);
        var dispatcher = new ThrowingDispatcher();
        var menu = Menu(dispatcher);

        var task = menu.DownloadImagesCommand.ExecuteAsync(null);
        await task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.False(menu.IsDownloading);
        Assert.True(menu.DownloadImagesCommand.CanExecute(null));
        Assert.False(menu.CancelDownloadCommand.CanExecute(null));

        // The previous cancellation source was cleared/disposed: another run must also finish.
        var again = menu.DownloadImagesCommand.ExecuteAsync(null);
        await again.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.False(menu.IsDownloading);
        Assert.True(dispatcher.Posts > 0);
    }

    [Fact]
    public async Task StartMenu_DownloadCancel()
    {
        var ids = NewIds(2);
        WritePack("one", ids);
        _handler.Hold(ids);
        var menu = Menu();
        Assert.False(menu.CancelDownloadCommand.CanExecute(null));

        var run = menu.DownloadImagesCommand.ExecuteAsync(null);
        await _handler.Entered.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.True(menu.IsDownloading);
        Assert.Equal(2, menu.DownloadTotal);
        Assert.False(menu.DownloadImagesCommand.CanExecute(null));
        Assert.True(menu.CancelDownloadCommand.CanExecute(null));

        menu.CancelDownloadCommand.Execute(null);
        await run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.False(menu.IsDownloading);
        Assert.Equal(2, menu.DownloadTotal);
        Assert.Equal("Download cancelled", menu.DownloadMessage);
        Assert.Null(_cache.PathFor(ids[0]));
        Assert.True(menu.DownloadImagesCommand.CanExecute(null));
    }

    // ---- Image cache ----

    [Fact]
    public void ImageCache_UseScryfall_PrefersCachedScryfallImage_OffUsesPackImage()
    {
        var ids = NewIds(2);
        WritePack("one", ids);
        _cache.Store(ids[0], FakeScryfallHandler.Jpeg);
        var catalog = _f.Services().Catalog;
        var cards = catalog.Find("one")!.Cards;

        var on = NewCache(catalog, useScryfall: true);
        var off = NewCache(catalog, useScryfall: false);

        Assert.Equal(_cache.PathFor(ids[0]), ((FakeBitmap)on.Get(cards[0])).Path);
        Assert.EndsWith("c.jpg", ((FakeBitmap)on.Get(cards[1])).Path); // not downloaded yet: the pack's image
        Assert.EndsWith("c.jpg", ((FakeBitmap)off.Get(cards[0])).Path);
    }

    [Fact]
    public void ImageCache_Invalidate_ReloadsCardsWithThatId_AndRaisesImageChanged()
    {
        var ids = NewIds(2);
        WritePack("one", ids);
        var catalog = _f.Services().Catalog;
        var cards = catalog.Find("one")!.Cards;
        var cache = NewCache(catalog, useScryfall: true);
        var before0 = (FakeBitmap)cache.Get(cards[0]);
        var before1 = (FakeBitmap)cache.Get(cards[1]);
        var changed = new List<string>();
        cache.ImageChanged += changed.Add;

        _cache.Store(ids[0], FakeScryfallHandler.Jpeg);
        cache.Invalidate(ids[0].ToUpperInvariant());

        Assert.Equal([cards[0].Id], changed);
        Assert.True(before0.Disposed);
        Assert.Equal(_cache.PathFor(ids[0]), ((FakeBitmap)cache.Get(cards[0])).Path);
        Assert.Same(before1, cache.Get(cards[1]));
        Assert.False(before1.Disposed);
    }

    [Fact]
    public void ImageCache_Invalidate_SettingOff_DoesNothing()
    {
        var ids = NewIds(1);
        WritePack("one", ids);
        var catalog = _f.Services().Catalog;
        var cache = NewCache(catalog, useScryfall: false);
        var before = cache.Get(catalog.Find("one")!.Cards[0]);
        var changed = new List<string>();
        cache.ImageChanged += changed.Add;

        cache.Invalidate(ids[0]);

        Assert.Empty(changed);
        Assert.Same(before, cache.Get(catalog.Find("one")!.Cards[0]));
    }

    [Fact]
    public void ImageCache_AfterDispose_InvalidateRaisesNothing()
    {
        var ids = NewIds(1);
        WritePack("one", ids);
        var catalog = _f.Services().Catalog;
        var cache = NewCache(catalog, useScryfall: true);
        cache.Get(catalog.Find("one")!.Cards[0]);
        var changed = new List<string>();
        cache.ImageChanged += changed.Add;

        cache.Dispose();
        cache.Invalidate(ids[0]);

        Assert.Empty(changed);
    }

    // ---- Main window ----

    private sealed class DisposableImages(bool useScryfall) : IImageSource, IDisposable
    {
        public bool UseScryfall { get; } = useScryfall;
        public bool Disposed { get; private set; }
        public object Get(CardDef card) => "img:" + card.Id;
        public event Action<string>? ImageChanged { add { } remove { } }
        public void Dispose() => Disposed = true;
    }

    private static void Leave(MainWindowViewModel main)
    {
        var board = (BoardViewModel)main.Current;
        board.MenuCommand.Execute(null);
        board.Overlay!.Buttons.Single(b => b.Label == "Leave").Command.Execute(null);
    }

    [Fact]
    public void MainWindow_ImageCacheKeyedOnSetting()
    {
        WritePack("one", NewIds(2));
        var made = new List<DisposableImages>();
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, useScryfall) =>
        {
            made.Add(new DisposableImages(useScryfall));
            return made[^1];
        }, _downloader, new QueuedDispatcher());
        var menu = new StartMenuViewModel(_f.Services(), _f.Links, main.ShowGame, _f.User, new SystemRandom(1), _downloader, new InlineDispatcher());
        main.ShowMenu(menu);

        menu.NewGameCommand.Execute(null);
        Leave(main);
        menu.NewGameCommand.Execute(null);
        Assert.Single(made); // same catalog and setting: reused
        Assert.False(made[0].UseScryfall);
        Leave(main);

        menu.UseScryfallImages = true;
        menu.NewGameCommand.Execute(null);
        Assert.Equal(2, made.Count); // setting flipped: a different cache
        Assert.True(made[1].UseScryfall);
        Assert.True(made[0].Disposed);
        Assert.False(made[1].Disposed);
        Leave(main);

        menu.UseScryfallImages = false;
        menu.NewGameCommand.Execute(null);
        Assert.Equal(3, made.Count);
        Assert.False(made[2].UseScryfall);
        Assert.True(made[1].Disposed);
        main.Dispose();
    }

    private (MainWindowViewModel Main, StartMenuViewModel Menu, QueuedDispatcher Ui) ScryfallOnGame(string[] ids)
    {
        WritePack("one", ids);
        _f.Store = new StartMenuFixture.FakeStore(new UserSettings { UseScryfallImages = true });
        var ui = new QueuedDispatcher();
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, NewCache, _downloader, ui);
        var menu = new StartMenuViewModel(_f.Services(), _f.Links, main.ShowGame, _f.User, new SystemRandom(1), _downloader, ui);
        main.ShowMenu(menu);
        return (main, menu, ui);
    }

    [Fact]
    public async Task Game_WithScryfallOn_StartsBackgroundDownload_GameStartsImmediately()
    {
        var ids = NewIds(5);
        _handler.Hold(ids);
        var (main, menu, ui) = ScryfallOnGame(ids);

        menu.NewGameCommand.Execute(null);

        var board = Assert.IsType<BoardViewModel>(main.Current); // shown while Scryfall hasn't answered
        var download = main.BackgroundDownload;
        Assert.NotNull(download);
        await _handler.Entered.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.False(download.IsCompleted);
        var before = board.Cells.Where(c => c.Tiles.Count > 0).ToDictionary(c => c.Coord, c => c.Tiles[0].Image);
        Assert.All(before.Values, image => Assert.EndsWith("c.jpg", ((FakeBitmap)image).Path));

        _handler.Release();
        var summary = await download.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(5, summary.Downloaded);

        ui.RunAll(); // the "image stored" notifications reach the UI thread
        foreach (var cell in board.Cells.Where(c => c.Tiles.Count > 0))
        {
            var image = (FakeBitmap)cell.Tiles[0].Image;
            Assert.StartsWith(_cacheDir, image.Path);
            Assert.True(((FakeBitmap)before[cell.Coord]).Disposed);
        }
        main.Dispose();
    }

    [Fact]
    public void Game_WithScryfallOff_NoBackgroundDownload()
    {
        var ids = NewIds(5);
        WritePack("one", ids);
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, NewCache, _downloader, new QueuedDispatcher());
        var menu = new StartMenuViewModel(_f.Services(), _f.Links, main.ShowGame, _f.User, new SystemRandom(1));
        main.ShowMenu(menu);

        menu.NewGameCommand.Execute(null);

        Assert.Null(main.BackgroundDownload);
        Assert.Empty(_handler.Requests);
        main.Dispose();
    }

    [Fact]
    public async Task LeavingBoard_CancelsBackgroundDownload()
    {
        var ids = NewIds(5);
        _handler.Hold(ids);
        var (main, menu, _) = ScryfallOnGame(ids);
        menu.NewGameCommand.Execute(null);
        var download = main.BackgroundDownload!;
        await _handler.Entered.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Leave(main);

        var summary = await download.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.True(summary.Cancelled);
        Assert.Equal(0, summary.Downloaded);
        Assert.Same(menu, main.Current);
        main.Dispose();
    }

    [Fact]
    public async Task ClosingWindow_CancelsBackgroundDownload()
    {
        var ids = NewIds(5);
        _handler.Hold(ids);
        var (main, menu, _) = ScryfallOnGame(ids);
        menu.NewGameCommand.Execute(null);
        var download = main.BackgroundDownload!;
        await _handler.Entered.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        main.Dispose();

        Assert.True((await download.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).Cancelled);
    }

    [Fact]
    public async Task BackgroundDownload_CancelAndDisposeRace_NoExceptionAndCompletes()
    {
        for (var iteration = 0; iteration < 5; iteration++)
        {
            var ids = NewIds(3);
            WritePack("one", ids);
            _f.Store = new StartMenuFixture.FakeStore(new UserSettings { UseScryfallImages = true });
            var handler = new FakeScryfallHandler().Hold(ids);
            var downloader = new ScryfallDownloader(new ScryfallClient(handler, new RequestGate(TimeSpan.Zero, TimeProvider.System)), _cache);
            var ui = new QueuedDispatcher();
            var main = new MainWindowViewModel(new FakeClock(), _f.Links, NewCache, downloader, ui);
            var menu = new StartMenuViewModel(_f.Services(), _f.Links, main.ShowGame, _f.User, new SystemRandom(1), downloader, ui);
            main.ShowMenu(menu);
            menu.NewGameCommand.Execute(null);
            var download = main.BackgroundDownload!;
            await handler.Entered.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

            var errors = new ConcurrentBag<Exception>();
            var cancel = Task.Run(() =>
            {
                try { main.Dispose(); }
                catch (Exception ex) { errors.Add(ex); }
            }, TestContext.Current.CancellationToken);
            var release = Task.Run(() =>
            {
                try { handler.Release(); }
                catch (Exception ex) { errors.Add(ex); }
            }, TestContext.Current.CancellationToken);
            await Task.WhenAll(cancel, release).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            var summary = await download.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            ui.RunAll();

            Assert.Empty(errors);
            Assert.NotNull(summary);
        }
    }

    // ---- Board ----

    /// <summary>Each card's image is a new object after <see cref="Change"/>; counts subscribers.</summary>
    private sealed class ChangingImages : IImageSource
    {
        private readonly Dictionary<string, int> _versions = [];
        private Action<string>? _changed;
        public int Subscribers { get; private set; }

        public object Get(CardDef card) => $"img:{card.Id}:{_versions.GetValueOrDefault(card.Id)}";

        public event Action<string>? ImageChanged
        {
            add { _changed += value; Subscribers++; }
            remove { _changed -= value; Subscribers--; }
        }

        public void Change(string cardId)
        {
            _versions[cardId] = _versions.GetValueOrDefault(cardId) + 1;
            _changed?.Invoke(cardId);
        }
    }

    [Fact]
    public void Board_ImageChanged_RefreshesTilesOnly()
    {
        var game = TestGames.Create(TestCards.Planes(5), start: true);
        var images = new ChangingImages();
        var board = new BoardViewModel(game, images, new FakeClock(), _f.Links, () => { });
        board.CellCommand.Execute(Coord.Origin);
        var zoom = Assert.IsType<ZoomOverlay>(board.Overlay);
        var origin = board.Cells.Single(c => c.Coord == Coord.Origin);
        var originImage = origin.Tiles[0].Image;

        // A card that isn't zoomed: its cell changes, the zoom is left alone.
        var north = board.Cells.First(c => c.Cards.Count > 0 && c.Coord != Coord.Origin);
        images.Change(north.Cards[0].Id);
        Assert.Same(zoom, board.Overlay);
        Assert.Equal($"img:{north.Cards[0].Id}:1", north.Tiles[0].Image);
        Assert.Same(originImage, origin.Tiles[0].Image);

        // The zoomed card: its cell and the open zoom show the new image; nothing else is touched.
        var others = board.Cells.Where(c => c.Coord != Coord.Origin).ToDictionary(c => c.Coord, c => c.Tiles);
        images.Change("t:P0");

        Assert.NotEqual(originImage, origin.Tiles[0].Image);
        Assert.Equal("img:t:P0:1", origin.Tiles[0].Image);
        var stillZoomed = Assert.IsType<ZoomOverlay>(board.Overlay);
        Assert.Equal("img:t:P0:1", Assert.Single(stillZoomed.Items).Image);
        foreach (var cell in board.Cells.Where(c => c.Coord != Coord.Origin))
            Assert.Same(others[cell.Coord], cell.Tiles);
    }

    [Fact]
    public void Board_Dispose_StopsListening()
    {
        var images = new ChangingImages();
        var board = new BoardViewModel(TestGames.Create(TestCards.Planes(5), start: true), images, new FakeClock(), _f.Links, () => { });
        Assert.Equal(1, images.Subscribers);
        board.Dispose();
        Assert.Equal(0, images.Subscribers);
    }

    [Fact]
    public void Board_ReleasesCacheImagesNoLongerDisplayed_KeepsVisibleCells()
    {
        var ids = NewIds(7);
        var cards = string.Join(", ", Enumerable.Range(0, ids.Length).Select(i => i == 0
            ? $$"""{ "id": "c{{i}}", "name": "C{{i}}", "kind": "plane", "image": "c.jpg", "scryfallId": "{{ids[i]}}", "behaviours": [ { "type": "chaosRevealResolve", "count": 2 } ] }"""
            : $$"""{ "id": "c{{i}}", "name": "C{{i}}", "kind": "plane", "image": "c.jpg", "scryfallId": "{{ids[i]}}" }"""));
        _f.WritePack(_f.BuiltIn, "one", StartMenuFixture.Pack("one", cards: cards));
        File.WriteAllText(Path.Combine(_f.BuiltIn, "one", "c.jpg"), "x");
        var catalog = _f.Services().Catalog;
        var game = TestGames.Create(catalog.Find("one")!.Cards, start: true);
        var board = new BoardViewModel(game, NewCache(catalog, useScryfall: false), new FakeClock(), _f.Links, () => { });

        board.ChaosCommand.Execute(null);
        var reveal = Assert.IsType<RevealOverlay>(board.Overlay);
        var revealedImages = reveal.Cards.Select(c => Assert.IsType<FakeBitmap>(c.Image)).ToList();
        Assert.Equal(2, revealedImages.Count);
        Assert.All(revealedImages, b => Assert.False(b.Disposed));

        board.ChooseCommand.Execute("done");

        Assert.Null(board.Overlay);
        Assert.All(revealedImages, b => Assert.True(b.Disposed)); // deck cards no longer shown were released
        Assert.All(board.Cells.Where(c => c.Tiles.Count > 0),
            c => Assert.False(Assert.IsType<FakeBitmap>(c.Tiles[0].Image).Disposed)); // visible cells stay cached
    }

    [Fact]
    public void MainWindow_LeavingBoard_DisposesIt()
    {
        WritePack("one", NewIds(5));
        var images = new ChangingImages();
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => images);
        var menu = new StartMenuViewModel(_f.Services(), _f.Links, main.ShowGame, _f.User, new SystemRandom(1));
        main.ShowMenu(menu);
        menu.NewGameCommand.Execute(null);
        Assert.Equal(1, images.Subscribers);

        Leave(main);

        Assert.Equal(0, images.Subscribers);
    }
}
