using System.Globalization;
using System.Collections.ObjectModel;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EternitiesMap.App.Presentation;
using EternitiesMap.App.Services;
using EternitiesMap.Core;
using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Packs;
using EternitiesMap.Packs.Images;
using EternitiesMap.Packs.Settings;

namespace EternitiesMap.App.ViewModels;

public sealed record PhenomenonModeOption(PhenomenonMode Mode, string Label);

/// <summary>A choice in the language picker; an empty <paramref name="Code"/> follows the operating system.</summary>
public sealed record LanguageOption(string Code, string Label);

/// <summary>
/// The start menu (spec §8.3). Every settings change is saved at once; a failed save shows a banner and the
/// app keeps going with the in-memory settings. New Game builds the deck and the game and hands it to
/// <c>startGame</c>; any refusal shows its reason in <see cref="Banner"/> and stays on the menu.
/// </summary>
public sealed partial class StartMenuViewModel : ViewModelBase
{
    public static IReadOnlyList<string> TabNames =>
    [
        Strings.StartMenu_TabGameModes, Strings.StartMenu_TabSettings, Strings.StartMenu_TabPhenomena,
        Strings.StartMenu_TabCardSets, Strings.StartMenu_TabPlayers, Strings.StartMenu_TabCredits,
    ];

    private readonly AppServices _services;
    private readonly ILinkOpener _links;
    private readonly Action<Game, AppServices, IReadOnlyList<GameEvent>> _startGame;
    private readonly string _userPacksDir;
    private readonly ScryfallDownloader? _downloader;
    private readonly IUiDispatcher _dispatcher;
    private bool _loading;
    private bool _creating;

    /// <summary>The save error currently in <see cref="Banner"/>, so a later successful save or a reload knows whether to touch it.</summary>
    private string? _saveError;

    /// <summary>The startup-warnings summary; a successful save resets transient banner messages back to it.</summary>
    private string? _startupBanner;

    /// <summary>Incremented by every banner update so an awaited failure can't overwrite a newer banner.</summary>
    private int _bannerVersion;

    private void SetBanner(string? value)
    {
        _bannerVersion++;
        Banner = value;
    }

    // Also count banners assigned directly (outside SetBanner) as newer updates.
    partial void OnBannerChanged(string? value) => _bannerVersion++;

    /// <param name="userPacksDir">The mods folder (normally <see cref="AppPaths.UserPacks"/>), opened by "Open mods folder".</param>
    /// <param name="random">Used for "random first player".</param>
    /// <param name="downloader">Used by "Download images now"; null disables it.</param>
    /// <param name="dispatcher">Brings download progress onto the UI thread.</param>
    public StartMenuViewModel(AppServices services, ILinkOpener links, Action<Game, AppServices, IReadOnlyList<GameEvent>> startGame,
        string userPacksDir, IRandom random, ScryfallDownloader? downloader = null, IUiDispatcher? dispatcher = null)
    {
        _services = services;
        _links = links;
        _startGame = startGame;
        _userPacksDir = userPacksDir;
        _downloader = downloader;
        _dispatcher = dispatcher ?? new AvaloniaUiDispatcher();
        Players = new PlayerSetupViewModel(random);
        RefreshImageCacheText();
        PhenomenonModes =
        [
            new(PhenomenonMode.Off, Strings.Phenomena_Off),
            new(PhenomenonMode.Classic, Strings.Phenomena_Classic),
            new(PhenomenonMode.Official, Strings.Phenomena_Official),
            new(PhenomenonMode.OnMap, Strings.Phenomena_OnMap),
        ];

        Languages = [new("", Strings.Language_System), .. UiLanguage.Supported.Select(c => new LanguageOption(c, UiLanguage.Label(c)))];

        _loading = true;
        var g = services.Settings.Game;
        KeepDistantPlanes = !g.CullDistantPlanes;
        DistanceReset = g.DistanceReset;
        PreTranslateReset = g.PreTranslateReset;
        ResetOnReturn = g.ResetOnReturn;
        PhenomenonMode = g.PhenomenonMode;
        WalkChance = g.PhenomenonWalkChance;
        HellrideChance = g.PhenomenonHellrideChance;
        UseScryfallImages = services.Settings.UseScryfallImages;
        MovingStars = services.Settings.MovingStars;
        TwinklingStars = services.Settings.TwinklingStars;
        _loading = false;

        LoadPacks();
        SetBanner(_startupBanner = StartupSummary(services.StartupWarnings));
    }

    /// <summary>Inverse of <see cref="GameSettings.CullDistantPlanes"/>.</summary>
    [ObservableProperty]
    private bool _keepDistantPlanes;

    [ObservableProperty]
    private bool _distanceReset;

    [ObservableProperty]
    private bool _preTranslateReset;

    [ObservableProperty]
    private bool _resetOnReturn;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowChanceSliders), nameof(SelectedPhenomenonMode))]
    private PhenomenonMode _phenomenonMode;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WalkChanceText))]
    private int _walkChance;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HellrideChanceText))]
    private int _hellrideChance;

    /// <summary>Spec §9: prefer downloaded Scryfall images over the bundled ones (saved at once).</summary>
    [ObservableProperty]
    private bool _useScryfallImages;

    /// <summary>The board's stars drift with pan, zoom and planeswalks (saved at once).</summary>
    [ObservableProperty]
    private bool _movingStars;

    /// <summary>Stars twinkle at random; the view disables it while the stars don't move (saved at once).</summary>
    [ObservableProperty]
    private bool _twinklingStars;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDownloadProgress))]
    [NotifyCanExecuteChangedFor(nameof(DownloadImagesCommand), nameof(CancelDownloadCommand))]
    private bool _isDownloading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DownloadProgressText))]
    private int _downloadDone;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DownloadProgressText))]
    private int _downloadTotal;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DownloadProgressText))]
    private int _downloadFailed;

    /// <summary>Why the most recent image failed; shown with the failure count.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DownloadProgressText))]
    private string? _downloadLastError;

    /// <summary>The outcome of the last download (offline, cancelled or the totals); null before one has finished.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDownloadMessage))]
    private string? _downloadMessage;

    /// <summary>True from the first download on (the progress bar and counts stay visible afterwards).</summary>
    [ObservableProperty]
    private bool _hasDownloadProgress;

    public bool HasDownloadMessage => DownloadMessage is not null;

    /// <summary>"Downloaded images: 17 MB" — what the Scryfall cache holds on disk; null without a downloader.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImageCache))]
    private string? _imageCacheText;

    public bool HasImageCache => ImageCacheText is not null;

    private void RefreshImageCacheText()
    {
        if (_downloader is null) return;
        var bytes = _downloader.Cache.SizeBytes();
        var megabytes = bytes / (1024.0 * 1024.0);
        var limit = ScryfallDiskCache.DefaultMaxBytes / (1024 * 1024);
        var size = megabytes < 0.1 ? Strings.Cache_UnderSize : Megabytes(megabytes);
        ImageCacheText = bytes == 0
            ? Strings.Cache_None
            : string.Format(Strings.Cache_Size, size, limit);
        ClearImageCacheCommand.NotifyCanExecuteChanged();
    }

    /// <summary>A size in the UI language's number style ("1.5 MB", "1,5 MB").</summary>
    internal static string Megabytes(double megabytes) =>
        string.Format(CultureInfo.CurrentUICulture, Strings.Cache_Megabytes, megabytes);

    partial void OnIsDownloadingChanged(bool value)
    {
        RefreshImageCacheText();
        OnPropertyChanged(nameof(CanChangeLanguage));
    }

    private bool CanClearImageCache() => _downloader is not null && !IsDownloading && _downloader.Cache.SizeBytes() > 0;

    /// <summary>Deletes the downloaded Scryfall images; bundled images are untouched and anything needed is fetched again.</summary>
    [RelayCommand(CanExecute = nameof(CanClearImageCache))]
    private void ClearImageCache()
    {
        if (_downloader is null || IsDownloading) return;
        var removed = _downloader.Cache.Clear();
        DownloadMessage = Plural.Format(removed, Strings.Cache_Removed_One, Strings.Cache_Removed_Other);
        RefreshImageCacheText();
    }

    public string DownloadProgressText => DownloadFailed > 0 && DownloadLastError is { } last
        ? string.Format(Strings.Download_ProgressLast, DownloadDone, DownloadTotal, DownloadFailed, last)
        : string.Format(Strings.Download_Progress, DownloadDone, DownloadTotal, DownloadFailed);

    private string Outcome(DownloadSummary summary) => summary.Failed > 0 && DownloadLastError is { } last
        ? string.Format(Strings.Download_DoneLast, summary.Downloaded, summary.AlreadyCached, summary.Failed, last)
        : string.Format(Strings.Download_Done, summary.Downloaded, summary.AlreadyCached, summary.Failed);

    private CancellationTokenSource? _downloadCts;

    partial void OnUseScryfallImagesChanged(bool value)
    {
        Update(s => s with { UseScryfallImages = value });
        DownloadImagesCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Downloading is part of the Scryfall opt-in: nothing is fetched while the setting is off.</summary>
    private bool CanDownloadImages() => _downloader is not null && !IsDownloading && UseScryfallImages;

    /// <summary>
    /// Fetches the missing Scryfall images of every card in the enabled card sets (planes and phenomena, option-gated
    /// cards whose option is on). Runs off the UI thread; progress and the outcome come back through the dispatcher. Never throws.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanDownloadImages))]
    private async Task DownloadImages()
    {
        if (_downloader is null || IsDownloading || !UseScryfallImages) return;
        var cards = DeckAssembler.EnabledCards(_services.Catalog, _services.Resolve());
        var cts = _downloadCts = new CancellationTokenSource();
        IsDownloading = true;
        HasDownloadProgress = true;
        DownloadMessage = null;
        (DownloadDone, DownloadTotal, DownloadFailed, DownloadLastError) = (0, 0, 0, null);

        var progress = new DispatchedProgress(_dispatcher,
            p => (DownloadDone, DownloadTotal, DownloadFailed, DownloadLastError) = (p.Done, p.Total, p.Failed, p.LastError));
        var downloader = _downloader;
        DownloadSummary? summary = null;
        string? crash = null;
        try
        {
            summary = await Task.Run(() => downloader.DownloadMissingAsync(cards, progress, cts.Token));
        }
        catch (Exception ex)
        {
            // The downloader itself never throws, but a progress subscriber can; the menu must not stay "downloading".
            crash = string.Format(Strings.Download_Crashed, ex.Message);
        }
        finally
        {
            await FinalizeDownloadAsync(cts, crash ?? summary!.Message ?? (summary.Cancelled
                ? Strings.Download_Cancelled
                : Outcome(summary)));
        }
    }

    /// <summary>
    /// Publishes the final message on the UI thread and always clears the downloading state, even when a
    /// PropertyChanged subscriber or the dispatcher itself throws, so the awaiting command always completes.
    /// </summary>
    private async Task FinalizeDownloadAsync(CancellationTokenSource cts, string message)
    {
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finalized = 0;

        void Complete()
        {
            if (Interlocked.Exchange(ref finalized, 1) != 0) return;
            try
            {
                if (ReferenceEquals(_downloadCts, cts)) _downloadCts = null;
                try { cts.Dispose(); }
                catch (Exception) { }
            }
            finally
            {
                try { IsDownloading = false; }
                catch (Exception) { /* a throwing subscriber must not keep the button disabled */ }
                finished.TrySetResult();
            }
        }

        try
        {
            _dispatcher.Post(() =>
            {
                try
                {
                    try { DownloadMessage = message; }
                    catch (Exception) { /* a throwing subscriber must not stop finalization */ }
                }
                finally
                {
                    Complete();
                }
            });
        }
        catch (Exception)
        {
            // The dispatcher refused the work (or is shutting down): finalize directly so the task still completes.
            Complete();
        }
        // Not ConfigureAwait(false): the command must finish (and re-enable its button) on the UI thread.
        await finished.Task;
    }

    [RelayCommand(CanExecute = nameof(IsDownloading))]
    private void CancelDownload() => _downloadCts?.Cancel();

    /// <summary>Reports progress on the UI thread.</summary>
    private sealed class DispatchedProgress(IUiDispatcher dispatcher, Action<DownloadProgress> apply) : IProgress<DownloadProgress>
    {
        // Guard the UI subscriber: on a queued dispatcher a throwing binding would escape asynchronously and could
        // abort the rest of the posted work.
        public void Report(DownloadProgress value)
        {
            try
            {
                dispatcher.Post(() =>
                {
                    try { apply(value); }
                    catch (Exception) { }
                });
            }
            catch (Exception) { /* a failing dispatcher must not abort the download */ }
        }
    }

    /// <summary>The services this menu uses (for crash reports).</summary>
    internal AppServices Services => _services;

    /// <summary>Shows an error card over the window (set by the main window); null: the banner alone.</summary>
    public Action<ErrorCard, string?>? ShowError { get; set; }

    /// <summary>How many cards a new game would deal with the current card sets, options and phenomenon mode.</summary>
    [ObservableProperty]
    private string _deckSummary = "";

    private void RefreshDeckSummary() =>
        DeckSummary = DeckPreview.For(DeckAssembler.EnabledCards(_services.Catalog, _services.Resolve()),
            _services.Settings.Game.PhenomenonMode);

    /// <summary>Save error, New Game refusal or startup-warnings summary; null when there is nothing to say.</summary>
    [ObservableProperty]
    private string? _banner;

    /// <summary>Pack load failures ("folder: error"), shown at the top of "Card sets".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFailures))]
    private IReadOnlyList<string> _failures = [];

    public bool HasFailures => Failures.Count > 0;

    public bool ShowChanceSliders => PhenomenonMode == PhenomenonMode.Classic;
    public string WalkChanceText => string.Format(Strings.Phenomena_WalkChance, WalkChance);
    public string HellrideChanceText => string.Format(Strings.Phenomena_HellrideChance, HellrideChance);

    public IReadOnlyList<PhenomenonModeOption> PhenomenonModes { get; }

    /// <summary>Combo-box view of <see cref="PhenomenonMode"/>.</summary>
    public PhenomenonModeOption SelectedPhenomenonMode
    {
        get => PhenomenonModes.First(m => m.Mode == PhenomenonMode);
        set
        {
            if (value is not null) PhenomenonMode = value.Mode;
        }
    }

    public ObservableCollection<PackItemViewModel> Packs { get; } = [];

    public PlayerSetupViewModel Players { get; }

    public string Credits { get; } = ReadCredits();

    partial void OnKeepDistantPlanesChanged(bool value) => UpdateGame(g => g with { CullDistantPlanes = !value });
    partial void OnDistanceResetChanged(bool value) => UpdateGame(g => g with { DistanceReset = value });
    partial void OnPreTranslateResetChanged(bool value) => UpdateGame(g => g with { PreTranslateReset = value });
    partial void OnResetOnReturnChanged(bool value) => UpdateGame(g => g with { ResetOnReturn = value });
    partial void OnMovingStarsChanged(bool value) => Update(s => s with { MovingStars = value });
    partial void OnTwinklingStarsChanged(bool value) => Update(s => s with { TwinklingStars = value });
    partial void OnPhenomenonModeChanged(PhenomenonMode value) => UpdateGame(g => g with { PhenomenonMode = value });

    partial void OnWalkChanceChanged(int value) =>
        UpdateGame(g => g with { PhenomenonWalkChance = Math.Clamp(value, 0, 100) });

    partial void OnHellrideChanceChanged(int value) =>
        UpdateGame(g => g with { PhenomenonHellrideChance = Math.Clamp(value, 0, 100) });

    public IReadOnlyList<LanguageOption> Languages { get; }

    /// <summary>
    /// The saved language. A saved code this build doesn't have shows as "System default" and stays saved until
    /// the players pick something else.
    /// </summary>
    public LanguageOption SelectedLanguage
    {
        get => Languages.FirstOrDefault(l => l.Code.Equals(_services.Settings.Language, StringComparison.OrdinalIgnoreCase))
            ?? Languages[0];
        set
        {
            if (value is null || value == SelectedLanguage || IsDownloading) return;
            Update(s => s with { Language = value.Code });
            UiLanguage.Apply(UiLanguage.Resolve(value.Code, UiLanguage.OperatingSystem));
            // Posted: the rebuild replaces the very view whose combo box is still raising this change.
            _dispatcher.Post(() => LanguageChanged?.Invoke());
        }
    }

    /// <summary>The language was changed and every text this menu holds is stale (set by the main window).</summary>
    public Action? LanguageChanged { get; set; }

    /// <summary>A download reports into this menu, so the menu isn't replaced while one runs.</summary>
    public bool CanChangeLanguage => !IsDownloading;

    /// <summary>The open tab (<see cref="TabNames"/>), kept when the menu is rebuilt.</summary>
    [ObservableProperty]
    private int _selectedTab;

    /// <summary>Carries over what isn't saved in the settings: the players, the open tab and a failed save.</summary>
    internal void ContinueFrom(StartMenuViewModel previous)
    {
        foreach (var player in previous.Players.Names) Players.Names.Add(new PlayerNameViewModel(player.Name));
        Players.NewName = previous.Players.NewName;
        SelectedTab = previous.SelectedTab;
        if (previous._saveError is { } error) SetBanner(_saveError = error);
    }

    private void UpdateGame(Func<GameSettings, GameSettings> change) => Update(s => s with { Game = change(s.Game) });

    /// <summary>Applies the change to the current settings and saves; a failed save shows its reason.</summary>
    private void Update(Func<UserSettings, UserSettings> change)
    {
        if (_loading) return;
        var error = _services.Save(change(_services.Settings));
        RefreshDeckSummary();
        if (error is not null)
        {
            _saveError = error;
            SetBanner(error);
        }
        else
        {
            // A successful save clears a stale save or transient banner (e.g. a failed link launch), keeping startup warnings.
            _saveError = null;
            SetBanner(_startupBanner);
        }
    }

    private bool CanNewGame() => !_creating;

    [RelayCommand(CanExecute = nameof(CanNewGame))]
    private void NewGame()
    {
        if (_creating) return;
        _creating = true;
        NewGameCommand.NotifyCanExecuteChanged();
        var started = false;
        try
        {
            started = TryStartGame();
        }
        // See BoardViewModel.Run: a click-driven command may bypass the dispatcher's unhandled-exception event.
        // Whatever failed, no game was started (the engine puts a failed start back, and the board replaces the menu
        // only once it is built), so this is "Multiverse Degradation Detected" on the menu, not a broken game.
        catch (Exception ex) when (CrashReporter.Current?.Raise(ErrorCards.MajorLogic, ex,
            $"{ex.Message} — the game couldn't be started, and nothing was changed. You can try again; if it keeps failing, turning card sets off one at a time may show which one causes it. Please report it.") == true) { }
        finally
        {
            // After a successful start this menu is being replaced; it stays disabled so a second click can't start another game.
            if (!started)
            {
                _creating = false;
                NewGameCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>Called when the players leave a game and come back to this menu.</summary>
    public void ReturnedFromGame()
    {
        _creating = false;
        NewGameCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Test seam: builds the game from the menu's own factory; tests replace it to make construction fail.</summary>
    internal Func<Func<Game>, Game> CreateGame { get; set; } = create => create();

    private bool TryStartGame()
    {
        var resolved = _services.Resolve();
        var deck = DeckAssembler.Assemble(_services.Catalog, resolved);
        if (deck.Reason is not null)
        {
            SetBanner(deck.Reason);
            ShowError?.Invoke(ErrorCards.Get(ErrorCards.NoPlanes), deck.ReasonInEnglish);
            return false;
        }
        if (Players.Validation is { } invalid)
        {
            SetBanner(invalid);
            return false;
        }

        Game game;
        ActionResult start;
        BehaviourFailedException? failedCard = null;
        try
        {
            game = CreateGame(() => new Game(deck.Cards, _services.Settings.Game, new SystemRandom(),
                BehaviourRegistry.CreateDefault(), resolved, Players.ForGame()));
            start = StartSwitchingOffFailingCards(game, out failedCard);
        }
        // Only what the engine itself calls a setup problem; any other exception is a bug and goes to the crash reporter.
        catch (GameSetupException ex)
        {
            SetBanner(string.Format(Strings.StartMenu_CantStartBecause, ex.Message));
            return false;
        }
        if (!start.Ok)
        {
            SetBanner(start.Reason ?? Strings.StartMenu_CantStart);
            return false;
        }
        // Started: a refusal or startup summary is stale when the players come back; a failed save still matters.
        _startupBanner = null;
        SetBanner(_saveError);
        try { _startGame(game, _services, start.Events); }
        catch when (failedCard is not null)
        {
            // Showing the board failed too: that error is reported by whoever catches it, so the card's must be here.
            CrashReporter.Current?.Report(failedCard, fatal: false);
            throw;
        }
        // The game is on the board, the failed card switched off wherever the shuffle put it: say so over the board.
        if (failedCard is not null && StandIns.For(game, failedCard.Card) is { } standIn)
            CrashReporter.Current?.Raise(standIn.Id, failedCard,
                StandIns.Details(failedCard, standIn, starting: true, alsoFailed: game.Quarantined.Where(c => c.Id != failedCard.Card.Id).ToList()));
        return true;
    }

    /// <summary>How many cards may fail while starting before the start is given up as a bug of its own.</summary>
    internal const int MaxFailedCardsAtStart = 3;

    /// <summary>
    /// Starts the game. A card whose behaviour throws while starting is switched off by the engine (the start is put
    /// back), so starting again gets past it; otherwise every New Game would hit the same card. After
    /// <see cref="MaxFailedCardsAtStart"/> such cards the failure propagates. <paramref name="lastFailure"/> is the
    /// last card that was switched off, to tell the players about.
    /// </summary>
    private static ActionResult StartSwitchingOffFailingCards(Game game, out BehaviourFailedException? lastFailure)
    {
        lastFailure = null;
        // Bounded by its own count, not only by the engine's list of switched-off cards: this runs on the UI thread.
        for (var attempt = 0; ; attempt++)
        {
            try { return game.Start(); }
            catch (BehaviourFailedException failure)
            {
                // Every failure gets a report: earlier ones here, the last one with the card that is shown for it
                // (its stand-in, see TryStartGame; or, when giving up, by whoever catches it).
                if (lastFailure is not null) CrashReporter.Current?.Report(lastFailure, fatal: false);
                lastFailure = failure;
                if (attempt >= MaxFailedCardsAtStart || game.Quarantined.Count > MaxFailedCardsAtStart) throw;
            }
        }
    }

    /// <summary>Creates the mods folder if needed and opens it in the file manager; a failure shows in <see cref="Banner"/>.</summary>
    [RelayCommand]
    private async Task OpenModsFolder()
    {
        string path;
        try
        {
            path = Path.GetFullPath(_userPacksDir);
            Directory.CreateDirectory(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            SetBanner(string.Format(Strings.StartMenu_CantOpenModsBecause, ex.Message));
            return;
        }
        var bannerVersion = _bannerVersion;
        if (!await _links.OpenFolderAsync(path) && bannerVersion == _bannerVersion)
            SetBanner(Strings.StartMenu_CantOpenMods);
    }

    [RelayCommand]
    private void ReloadPacks()
    {
        _services.Reload();
        // Into the app log like the warnings at start-up, so a crash report shows what the last reload complained of.
        if (CrashReporter.Current?.AppLog is { } appLog)
        {
            appLog.Write($"Card sets reloaded: {_services.StartupWarnings.Count} warning(s)");
            foreach (var warning in _services.LogWarnings) appLog.Write("Reload warning: " + warning);
        }
        LoadPacks();
        _startupBanner = StartupSummary(_services.StartupWarnings);
        // A settings save error stays visible until a save succeeds.
        SetBanner(_saveError ?? _startupBanner);
    }

    private void LoadPacks()
    {
        var resolved = _services.Resolve();
        Packs.Clear();
        foreach (var entry in _services.Catalog.Packs)
            Packs.Add(new PackItemViewModel(entry, _services.Settings, resolved, Update));
        Failures = _services.Catalog.Failures.Select(f => $"{f.Folder}: {f.Error}").ToList();
        RefreshDeckSummary();
    }

    private static string? StartupSummary(IReadOnlyList<string> warnings) => warnings.Count switch
    {
        0 => null,
        1 => warnings[0],
        _ => string.Format(Strings.StartMenu_MoreWarnings, warnings[0], warnings.Count - 1),
    };

    private static string ReadCredits()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("EternitiesMap.App.credits.txt");
        if (stream is null) return "";
        using var reader = new StreamReader(stream);
        // The version is shown here because a GUI build has no console to print --version to on Windows.
        return $"Eternities Map {CrashLog.AppVersion}\n\n{reader.ReadToEnd()}";
    }
}
