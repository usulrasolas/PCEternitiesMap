using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Logging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EternitiesMap.App.Services;
using EternitiesMap.App.Tests.TestSupport;
using EternitiesMap.App.Tests.ViewModels;
using EternitiesMap.App.ViewModels;
using EternitiesMap.App.Views;
using EternitiesMap.Core;
using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Geometry;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Core.State;
using EternitiesMap.Packs;
using EternitiesMap.Packs.Images;

namespace EternitiesMap.App.Tests.Screenshots;

/// <summary>
/// Renders the real app stack (built-in packs, real images, real card-back placeholder) at several window
/// sizes and saves PNGs to <c>artifacts/screenshots/</c> for visual review. Not a pixel-comparison test:
/// it only asserts that each file was written and is not trivially small.
/// </summary>
[Trait("Category", "Screenshots")]
public sealed class ScreenshotTests
{
    private static readonly string Root = FindRoot();
    private static readonly string OutDir = Path.Combine(Root, "artifacts", "screenshots");
    private static readonly string[] Players = ["Alex", "Sam", "Jo", "Priya"];

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "EternitiesMap2.sln"))) return dir.FullName;
        throw new InvalidOperationException("Repository root (EternitiesMap2.sln) not found above " + AppContext.BaseDirectory);
    }

    /// <summary>The real stack: built-in packs, an empty user folder, in-memory settings, real bitmap loading.</summary>
    internal sealed class Stack : IDisposable
    {
        private readonly string _userDir = Path.Combine(Path.GetTempPath(), "emap-shots-" + Guid.NewGuid().ToString("N"));
        public AppServices Services { get; }
        public MainWindowViewModel Main { get; }
        public MainWindow Window { get; }
        public StartMenuViewModel Menu { get; }

        public Stack(Func<string, string>? remapImagePath = null)
        {
            Directory.CreateDirectory(_userDir);
            Services = AppServices.Load(Path.Combine(Root, "packs"), _userDir, new StartMenuFixture.FakeStore());
            var cardBack = BitmapLoader.CardBack();
            Main = new MainWindowViewModel(new FakeClock(), new StartMenuFixture.FakeLinks(),
                (catalog, _) => new ImageCache(catalog, path => BitmapLoader.Load(remapImagePath?.Invoke(path) ?? path, BitmapLoader.MaxCardWidth), cardBack,
                    message => Logger.TryGet(LogEventLevel.Warning, "Images")?.Log(null, message)));
            Window = new MainWindow { DataContext = Main };
            Menu = new StartMenuViewModel(Services, new StartMenuFixture.FakeLinks(), Main.ShowGame, _userDir, new SystemRandom(7));
            foreach (var name in Players) { Menu.Players.NewName = name; Menu.Players.AddCommand.Execute(null); }
            Main.ShowMenu(Menu);
        }

        /// <summary>
        /// Builds the game like New Game does (assembled deck of the built-in packs) but with a reproducible deck:
        /// the deck is shuffled here with <c>SystemRandom(7)</c> and <paramref name="first"/> (a card id) is moved
        /// to the top, then the engine gets a random that keeps that order, so the first card lands at the origin.
        /// (StartMenuViewModel creates its own unseeded <c>SystemRandom</c> for the game, which can't be injected.)
        /// </summary>
        public Game StartGame(string? first = null)
        {
            var deck = DeckAssembler.Assemble(Services.Catalog, Services.Resolve()).Cards.ToList();
            var seeded = new SystemRandom(7);
            for (var i = deck.Count - 1; i > 0; i--)
            {
                var j = seeded.NextInt(i + 1);
                (deck[i], deck[j]) = (deck[j], deck[i]);
            }
            if (first is not null)
            {
                var card = deck.Single(c => c.Id == first);
                deck.Remove(card);
                deck.Insert(0, card);
            }
            var game = new Game(deck, Services.Settings.Game, new StableRandom(), BehaviourRegistry.CreateDefault(),
                Services.Resolve(), Players);
            var start = game.Start();
            Assert.True(start.Ok, start.Reason);
            Main.ShowGame(game, Services, start.Events);
            return game;
        }

        public BoardViewModel Board => (BoardViewModel)Main.Current;

        public void Dispose()
        {
            Window.Close();
            Main.Dispose();
            if (Directory.Exists(_userDir)) Directory.Delete(_userDir, true);
        }
    }

    internal static void Capture(Window window, string name, int width, int height)
    {
        window.Width = width;
        window.Height = height;
        window.Show();
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
        var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No frame rendered");
        Directory.CreateDirectory(OutDir);
        var path = Path.Combine(OutDir, $"{name}_{width}x{height}.png");
        frame.Save(path, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        Assert.True(File.Exists(path), path);
        Assert.True(new FileInfo(path).Length > 10 * 1024, $"{path} is only {new FileInfo(path).Length} bytes");
        using var saved = new Avalonia.Media.Imaging.Bitmap(path);
        Assert.Equal(new PixelSize(width, height), saved.PixelSize);
    }

    /// <summary>All error cards in a grid on the void backdrop (design preview).</summary>
    [AvaloniaFact]
    public void ErrorCards_Gallery()
    {
        var grid = new Avalonia.Controls.Primitives.UniformGrid { Columns = 4, Margin = new Avalonia.Thickness(24) };
        foreach (var card in EternitiesMap.App.Presentation.ErrorCards.All)
            grid.Children.Add(new EternitiesMap.App.Controls.ErrorCardView { DataContext = card, Margin = new Avalonia.Thickness(14) });
        var window = new Window { Content = new Panel { Children = { new EternitiesMap.App.Controls.VoidBackdrop(), grid } } };
        Capture(window, "error-cards", 2400, 1300);
    }

    [AvaloniaFact]
    public void ErrorCard_Single()
    {
        var card = new EternitiesMap.App.Controls.ErrorCardView
        {
            DataContext = EternitiesMap.App.Presentation.ErrorCards.Get("invalid-plane"), Margin = new Avalonia.Thickness(60),
        };
        var window = new Window { Content = new Panel { Children = { new EternitiesMap.App.Controls.VoidBackdrop(), card } } };
        Capture(window, "error-card-single", 1280, 960);
    }

    [AvaloniaFact]
    public void ErrorCard_OverStartMenu()
    {
        using var s = new Stack();
        s.Main.ShowNotice(EternitiesMap.App.Presentation.ErrorCards.Get("no-planes"),
            "No cards are enabled — turn on at least one card set");
        Capture(s.Window, "error-empty-world", 1920, 1080);
    }

    [AvaloniaFact]
    public void StartMenu_CardSets()
    {
        using var s = new Stack();
        s.Window.Show();
        Dispatcher.UIThread.RunJobs();
        s.Window.UpdateLayout();
        s.Window.GetVisualDescendants().OfType<TabControl>().First().SelectedIndex = 3;
        Capture(s.Window, "start-menu-card-sets", 1920, 1080);
    }

    /// <summary>The Card sets tab with the Scryfall option on and a download in progress (state set directly: no network).</summary>
    [AvaloniaFact]
    public void StartMenu_Scryfall()
    {
        using var s = new Stack();
        s.Menu.UseScryfallImages = true;
        s.Menu.HasDownloadProgress = true;
        s.Menu.IsDownloading = true;
        (s.Menu.DownloadDone, s.Menu.DownloadTotal, s.Menu.DownloadFailed) = (42, 120, 3);
        s.Window.Show();
        Dispatcher.UIThread.RunJobs();
        s.Window.UpdateLayout();
        s.Window.GetVisualDescendants().OfType<TabControl>().First().SelectedIndex = 3;
        Capture(s.Window, "start-menu-scryfall", 1920, 1080);
    }

    [AvaloniaFact]
    public void Board_Idle_1920()
    {
        using var s = new Stack();
        s.StartGame();
        Capture(s.Window, "board-idle", 1920, 1080);
    }

    [AvaloniaFact]
    public void Board_Choosing()
    {
        using var s = new Stack();
        s.StartGame();
        s.Board.PlaneswalkCommand.Execute(null);
        Capture(s.Window, "board-choosing", 1920, 1080);
    }

    [AvaloniaFact]
    public void Board_Idle_1280()
    {
        using var s = new Stack();
        s.StartGame();
        Capture(s.Window, "board-idle", 1280, 720);
    }

    [AvaloniaFact]
    public void Board_Idle_4K()
    {
        using var s = new Stack();
        s.StartGame();
        Capture(s.Window, "board-idle", 3840, 2160);
    }

    [AvaloniaFact]
    public void Board_Portrait()
    {
        using var s = new Stack();
        s.StartGame();
        Capture(s.Window, "board-portrait", 1080, 1920);
    }

    [AvaloniaFact]
    public void Board_RevealOverlay()
    {
        using var s = new Stack();
        var game = s.StartGame("pca:pools-of-becoming");
        Assert.Equal("pca:pools-of-becoming", game.State.Map[Coord.Origin][0].Id);
        s.Board.ChaosCommand.Execute(null);
        Assert.NotNull(s.Board.Overlay);
        Capture(s.Window, "board-reveal-overlay", 1920, 1080);
    }

    [AvaloniaFact]
    public void Board_Modal()
    {
        using var s = new Stack();
        var game = s.StartGame("pca:mount-keralia");
        Assert.Equal("pca:mount-keralia", game.State.Map[Coord.Origin][0].Id);
        Assert.True(game.AdjustCounter("pca:mount-keralia", 3).Ok);
        s.Board.PlaneswalkCommand.Execute(null);
        var target = ((ChoosingWalkTarget)game.State.Pending!).Targets.First();
        s.Board.CellCommand.Execute(target);
        Assert.NotNull(s.Board.Modal);
        Capture(s.Window, "board-modal", 1920, 1080);
    }

    /// <summary>
    /// Scryfall stores Planechase cards portrait (rotated 90° counter-clockwise, title up the left edge). The centre
    /// card's image is swapped for such a file; the loader must show it upright.
    /// </summary>
    [AvaloniaFact]
    public void Board_ScryfallPortraitImage()
    {
        const string first = "pca:mount-keralia";
        var dir = Path.Combine(Path.GetTempPath(), "emap-portrait-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var portrait = Path.Combine(dir, "scryfall-portrait.png");
            WriteScryfallStylePortrait(portrait, 672, 936);
            string? target = null;
            using var s = new Stack(path => path == target ? portrait : path);
            var card = DeckAssembler.Assemble(s.Services.Catalog, s.Services.Resolve()).Cards.Single(c => c.Id == first);
            target = new LocalImageResolver(s.Services.Catalog).Resolve(card);
            Assert.NotNull(target);
            s.StartGame(first);
            Capture(s.Window, "board-scryfall-rotated", 1920, 1080);
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>A landscape card drawn the way Scryfall stores it: rotated 90° CCW, so "TITLE" runs up the left edge.</summary>
    private static void WriteScryfallStylePortrait(string path, int w, int h)
    {
        using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(w, h));
        using (var ctx = bitmap.CreateDrawingContext(true))
        {
            ctx.DrawRectangle(Avalonia.Media.Brushes.SteelBlue, null, new Rect(0, 0, w, h));
            ctx.DrawRectangle(Avalonia.Media.Brushes.Gold, null, new Rect(0, 0, 90, h));
            var text = new Avalonia.Media.FormattedText("TITLE  Mount Keralia", System.Globalization.CultureInfo.InvariantCulture,
                Avalonia.Media.FlowDirection.LeftToRight, Avalonia.Media.Typeface.Default, 56, Avalonia.Media.Brushes.Black);
            // Text reads bottom-to-top along the left edge (rotated 90° CCW).
            using (ctx.PushTransform(new Matrix(0, -1, 1, 0, 15, h - 20)))
                ctx.DrawText(text, new Point(0, 0));
        }
        bitmap.Save(path, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }
}
