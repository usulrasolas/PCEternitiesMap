using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EternitiesMap.App.Controls;
using EternitiesMap.App.Layout;
using EternitiesMap.App.Presentation;
using EternitiesMap.App.Services;
using EternitiesMap.App.Tests.TestSupport;
using EternitiesMap.App.Tests.ViewModels;
using EternitiesMap.App.ViewModels;
using EternitiesMap.App.Views;
using EternitiesMap.Core;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Geometry;
using EternitiesMap.Core.State;
using static EternitiesMap.App.Tests.TestSupport.TestCards;

namespace EternitiesMap.App.Tests.Views;

public class BoardViewTests
{
    private static readonly Coord East = new(1, 0);
    private const double Eps = 0.5;
    private readonly FakeClock _clock = new();
    private readonly StartMenuFixture.FakeLinks _links = new();

    private static Game Started(CardDef? origin = null, IReadOnlyList<string>? players = null) =>
        TestGames.Create([origin ?? Plane("P0"), .. Planes(12, from: 1)], players: players, start: true);

    private BoardViewModel Board(Game game, IImageSource? images = null, IReadOnlyList<GameEvent>? initial = null) =>
        new(game, images ?? new FakeImages(), _clock, _links, () => { }, initial);

    private static (Window Window, BoardView View) Show(BoardViewModel vm, double width = 1920, double height = 1080)
    {
        var view = new BoardView { DataContext = vm };
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        window.UpdateLayout();
        return (window, view);
    }

    [AvaloniaFact]
    public void ChaosButton_ShowsTheChaosSymbol_BesideItsLabel()
    {
        var (_, view) = Show(Board(Started()));
        var chaos = Named<Button>(view, "ChaosButton");
        var path = chaos.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single();
        Assert.True(Application.Current!.TryFindResource("ChaosSymbol", out var symbol));
        Assert.Same(symbol, path.Data);
        Assert.True(path.Bounds.Width > 4 && path.Bounds.Height > 4, $"symbol bounds {path.Bounds}");
        Assert.Contains(chaos.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Chaos");
        Assert.True(path.Bounds.Right <= chaos.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Chaos").Bounds.Left + 0.1
                    || path.TranslatePoint(default, chaos)!.Value.X < chaos.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Chaos").TranslatePoint(default, chaos)!.Value.X);
    }

    [AvaloniaFact]
    public void PlaneswalkButton_ShowsThePlaneswalkerSymbol_BesideItsLabel_HiddenOnCancel_SameHeightAsChaos()
    {
        var vm = Board(Started());
        var (window, view) = Show(vm);
        var button = Named<Button>(view, "PlaneswalkButton");
        var path = button.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single();
        Assert.True(Application.Current!.TryFindResource("PlaneswalkerSymbol", out var symbol));
        Assert.Same(symbol, path.Data);
        Assert.True(path.Bounds.Width > 4 && path.Bounds.Height > 4, $"symbol bounds {path.Bounds}");
        var label = button.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Planeswalk");
        Assert.True(path.TranslatePoint(default, button)!.Value.X < label.TranslatePoint(default, button)!.Value.X);
        var chaosPath = Named<Button>(view, "ChaosButton").GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single();
        Assert.Equal(chaosPath.Bounds.Height, path.Bounds.Height, 0.5);

        vm.PlaneswalkCommand.Execute(null);
        window.UpdateLayout();
        Assert.Equal("Cancel", button.Content);
        Assert.False(button.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single().IsVisible);
    }

    private static Rect BoundsIn(Visual control, Visual root) =>
        new(control.TranslatePoint(default, root) ?? throw new InvalidOperationException("not in tree"), control.Bounds.Size);

    /// <summary>Like <see cref="BoundsIn"/>, but includes render transforms (zoom/pan on the board surface).</summary>
    private static Rect VisualRect(Visual control, Visual root)
    {
        var topLeft = control.TranslatePoint(default, root) ?? throw new InvalidOperationException("not in tree");
        var bottomRight = control.TranslatePoint(new Point(control.Bounds.Width, control.Bounds.Height), root)
                          ?? throw new InvalidOperationException("not in tree");
        return new Rect(topLeft, bottomRight);
    }

    private static Point Centre(Visual control, Visual root) => BoundsIn(control, root).Center;

    /// <summary>The geometry DiamondPanel uses: BoardLayout for the window, inside the theme's outer margin (Space.Outer).</summary>
    private static ScreenLayout ExpectedLayout(double width, double height) =>
        BoardLayout.Compute(width, height, DiamondPanel.TopBarsHeight(width, height),
            DiamondPanel.ScaledInset(Token<double>("Space.Outer"), height));

    private static T Token<T>(string key) =>
        Application.Current!.TryGetResource(key, Application.Current.ActualThemeVariant, out var v) && v is T t
            ? t : throw new InvalidOperationException($"Theme token {key} missing");

    private static List<CardView> Cards(Visual view) => view.GetVisualDescendants().OfType<CardView>().ToList();

    private static CardView CardAt(Visual view, Coord at) =>
        Cards(view).Single(c => ((CellViewModel)c.DataContext!).Coord == at);

    private static T Named<T>(Visual view, string name) where T : Control =>
        view.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static void Click(Window window, Point at)
    {
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        window.UpdateLayout();
    }

    private static BoardViewport Viewport(BoardView view) => Named<BoardViewport>(view, "BoardViewport");

    private static void Wheel(Window window, Point at, double notches)
    {
        window.MouseWheel(at, new Vector(0, notches), RawInputModifiers.None);
        window.UpdateLayout();
    }

    private static void Drag(Window window, Point from, Vector by)
    {
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(from + by, RawInputModifiers.LeftMouseButton);
        window.MouseUp(from + by, MouseButton.Left);
        window.UpdateLayout();
    }

    private static Rect Union(IReadOnlyList<Rect> rects) => new(
        rects.Min(r => r.X), rects.Min(r => r.Y),
        rects.Max(r => r.Right) - rects.Min(r => r.X), rects.Max(r => r.Bottom) - rects.Min(r => r.Y));

    private static void AssertRectEqual(Rect expected, Rect actual, string what = "")
    {
        Assert.True(Math.Abs(expected.X - actual.X) < Eps && Math.Abs(expected.Y - actual.Y) < Eps
                    && Math.Abs(expected.Width - actual.Width) < Eps && Math.Abs(expected.Height - actual.Height) < Eps,
            $"{what}: expected {expected}, got {actual}");
    }

    private static void Key(Window window, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, PhysicalKey.None, null);
        window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        window.UpdateLayout();
    }

    private static bool Inside(Rect inner, Rect outer) =>
        inner.X >= outer.X - Eps && inner.Y >= outer.Y - Eps && inner.Right <= outer.Right + Eps && inner.Bottom <= outer.Bottom + Eps;

    private static readonly string[] MainButtons = ["PlaneswalkButton", "ChaosButton", "UndoButton", "LogButton", "MenuButton", "ResetViewButton"];

    [AvaloniaTheory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    [InlineData(3840, 2160)]
    [InlineData(2560, 1080)]
    [InlineData(800, 600)]
    [InlineData(1080, 1920)]
    public void Board_AllCellsInsideWindow_NoOverlap(double width, double height)
    {
        var (window, view) = Show(Board(Started()), width, height);
        Assert.Equal(new Size(width, height), window.ClientSize);
        var screen = new Rect(0, 0, width, height);

        var cards = Cards(view);
        Assert.Equal(25, cards.Count);
        var rects = cards.Select(c => BoundsIn(c, window)).ToList();
        Assert.All(rects, r => Assert.True(Inside(r, screen), $"{r} outside {screen}"));
        var boardArea = ExpectedLayout(width, height).Board; // the window minus the outer margin and the panels
        Assert.All(rects, r => Assert.True(Inside(r, boardArea), $"{r} outside the board area {boardArea}"));
        for (var i = 0; i < rects.Count; i++)
            for (var j = i + 1; j < rects.Count; j++)
            {
                var overlap = rects[i].Intersect(rects[j]);
                Assert.True(overlap.Width < Eps || overlap.Height < Eps, $"{rects[i]} overlaps {rects[j]}");
            }

        // One source of geometry: the cells are exactly where BoardLayout puts them.
        var layout = ExpectedLayout(width, height);
        foreach (var card in cards)
        {
            var expected = layout.Cells.Single(c => c.Cell == ((CellViewModel)card.DataContext!).Coord);
            var actual = BoundsIn(card, window);
            Assert.Equal(expected.X, actual.X, 0.5);
            Assert.Equal(expected.Y, actual.Y, 0.5);
            Assert.Equal(expected.Width, actual.Width, 0.5);
            Assert.Equal(expected.Height, actual.Height, 0.5);
        }

        // Controls stay reachable.
        foreach (var name in MainButtons)
        {
            var button = Named<Button>(view, name);
            Assert.True(button.IsEffectivelyVisible, name);
            Assert.True(Inside(BoundsIn(button, window), screen), $"{name} at {BoundsIn(button, window)} outside {screen}");
        }
    }

    [AvaloniaFact]
    public void Board_Resize_RelayoutsCells()
    {
        var (window, view) = Show(Board(Started()), 1920, 1080);
        var before = BoundsIn(CardAt(view, Coord.Origin), window);

        window.Width = 1280;
        window.Height = 720;
        Dispatcher.UIThread.RunJobs(); // the headless window applies the new size on the dispatcher
        window.UpdateLayout();
        Assert.Equal(new Size(1280, 720), window.ClientSize);

        var after = BoundsIn(CardAt(view, Coord.Origin), window);
        Assert.True(after.Width < before.Width && after.Height < before.Height, $"{before} -> {after}");
        var screen = new Rect(0, 0, 1280, 720);
        Assert.All(Cards(view), c => Assert.True(Inside(BoundsIn(c, window), screen)));
        Assert.Equal(ExpectedLayout(1280, 720).CellWidth, after.Width, 0.5);
    }

    [AvaloniaFact]
    public void Board_TextScalesWithWindow()
    {
        var small = Show(Board(Started()), 1280, 720).View;
        var large = Show(Board(Started()), 3840, 2160).View;
        var status = (Named<TextBlock>(small, "StatusText").FontSize, Named<TextBlock>(large, "StatusText").FontSize);
        Assert.True(status.Item2 > 2 * status.Item1, $"{status}");
        var button = (Named<Button>(small, "PlaneswalkButton").Bounds.Height, Named<Button>(large, "PlaneswalkButton").Bounds.Height);
        Assert.True(button.Item1 >= 48 * 720 / 1080.0 - Eps, $"touch target {button.Item1}");
        Assert.True(button.Item2 >= 48 * 2 - Eps, $"touch target {button.Item2}");
    }

    [AvaloniaFact]
    public void Board_StatusLine_ShowsStatusText()
    {
        var vm = Board(Started());
        var (window, view) = Show(vm);
        var status = Named<TextBlock>(view, "StatusText");
        var cancel = Named<Button>(view, "StatusCancelButton");
        Assert.Equal("Planeswalk or roll Chaos (tap a card to see it larger)", status.Text);
        Assert.False(cancel.IsEffectivelyVisible);

        vm.PlaneswalkCommand.Execute(null);
        window.UpdateLayout();
        Assert.Equal("Planeswalk: tap a glowing plane (diagonals = hellride)", status.Text);
        Assert.True(cancel.IsEffectivelyVisible);
        Assert.Equal("Cancel", Named<Button>(view, "PlaneswalkButton").Content);

        Click(window, Centre(cancel, window));
        Assert.False(vm.IsChoosingWalkTarget);
        Assert.Equal("Planeswalk or roll Chaos (tap a card to see it larger)", status.Text);
    }

    [AvaloniaTheory]
    [InlineData(1080, 1920, false)]
    [InlineData(1080, 1920, true)]
    [InlineData(1280, 720, true)]
    public void Board_StatusLine_WrapsInsteadOfTrimming(double width, double height, bool tracker)
    {
        var vm = Board(Started(players: tracker ? ["Ann", "Bob"] : null));
        var (window, view) = Show(vm, width, height);
        var status = Named<TextBlock>(view, "StatusText");

        var lines = status.TextLayout.TextLines;
        Assert.All(lines, l => Assert.False(l.HasCollapsed, $"status trimmed: \"{status.Text}\" in {status.Bounds}, {lines.Count} lines, bar {BoundsIn((Visual)status.Parent!, window)}"));
        Assert.True(lines.Sum(l => l.Length) >= vm.Status.Length, "text missing"); // the last line counts the end of paragraph
        Assert.InRange(lines.Count, 1, 2);
        Assert.True(status.Bounds.Height >= status.TextLayout.Height - Eps, $"{status.Bounds.Height} < {status.TextLayout.Height}: clipped");
        var bar = BoundsIn(Named<TextBlock>(view, "StatusText").FindAncestorOfType<Border>()!, window);
        Assert.True(Inside(BoundsIn(status, window), bar), $"status at {BoundsIn(status, window)} outside its bar {bar}");
    }

    [AvaloniaFact]
    public void Board_ClickTarget_Walks()
    {
        var game = Started();
        var vm = Board(game);
        var (window, view) = Show(vm);
        Click(window, Centre(Named<Button>(view, "PlaneswalkButton"), window));
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);

        Click(window, Centre(CardAt(view, East), window));

        Assert.Null(game.State.Pending);
        Assert.Equal("P3", Assert.Single(game.State.Map[Coord.Origin]).Name);
        Assert.Contains("Planeswalked to P3", vm.Toasts.Visible.Select(m => m.Text));
    }

    [AvaloniaFact]
    public void Board_ClickIdleCell_ZoomsIt_OverlayCentredWithinWindow()
    {
        var vm = Board(Started());
        var (window, view) = Show(vm, 1280, 720);

        Click(window, Centre(CardAt(view, East), window));

        Assert.IsType<ZoomOverlay>(vm.Overlay);
        var panel = Named<Border>(view, "OverlayPanel");
        var rect = BoundsIn(panel, window);
        Assert.True(rect.Width <= 0.9 * 1280 + Eps && rect.Height <= 0.9 * 720 + Eps, $"{rect}");
        Assert.Equal(640, rect.Center.X, 1.0);
        Assert.Equal(360, rect.Center.Y, 1.0);
        var image = Named<Border>(view, "OverlayCardFrame");
        Assert.Equal(BoardLayout.PlaneAspect, image.Bounds.Width / image.Bounds.Height, 0.02);
        Assert.True(Inside(BoundsIn(image, window), rect));

        Click(window, Centre(view.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Close"), window));
        Assert.Null(vm.Overlay);
    }

    [AvaloniaFact]
    public void Board_RevealOverlay_DoneButtonResolves()
    {
        var game = Started(Plane("Pools", null, B("chaosRevealResolve", ("count", "2"))));
        var vm = Board(game);
        var (window, view) = Show(vm);
        Click(window, Centre(Named<Button>(view, "ChaosButton"), window));
        Assert.IsType<RevealOverlay>(vm.Overlay);
        Assert.Equal(2, view.GetVisualDescendants().OfType<Border>().Count(b => b.Name == "OverlayCardFrame"));
        // Inert overlay cards are not keyboard focus stops.
        Assert.All(view.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("card")),
            b => Assert.False(b.Focusable));

        Click(window, Centre(view.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Done"), window));

        Assert.Null(vm.Overlay);
        Assert.Null(game.State.Pending);
    }

    [AvaloniaFact]
    public void Board_RevealOverlay_UndoButtonRestoresPreviousChoice()
    {
        // Merged planes: Scry's choice comes first, then Reveal's. Undo on the Reveal overlay brings back the Scry.
        var merge = Phen("Merge", B("phenomenonMergePlanes"));
        var settings = new GameSettings { PhenomenonMode = PhenomenonMode.Classic, PhenomenonWalkChance = 100, PhenomenonHellrideChance = 0 };
        var scry = Plane("A", null, B("chaosScryTop", ("count", "1")));
        var reveal = Plane("B", null, B("chaosRevealResolve", ("count", "1")));
        var game = TestGames.Create([.. Planes(5), scry, reveal, .. Planes(6, from: 7), merge], settings, start: true);
        var vm = Board(game);
        vm.PlaneswalkCommand.Execute(null);
        vm.CellCommand.Execute(East);
        vm.ChooseCommand.Execute("continue");
        vm.ChaosCommand.Execute(null);
        Assert.IsType<ScryOverlay>(vm.Overlay);
        vm.ChooseCommand.Execute("top");
        Assert.IsType<RevealOverlay>(vm.Overlay);
        var (window, view) = Show(vm);

        var overlay = view.GetVisualDescendants().OfType<OverlayView>().Single();
        Click(window, Centre(overlay.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Undo"), window));

        var restored = Assert.IsType<ScryTop>(game.State.Pending);
        var shown = Assert.IsType<ScryOverlay>(vm.Overlay);
        Assert.Equal(restored.Card.Name, Assert.Single(shown.Cards).Name);
        Assert.Equal(vm.Status, shown.Title);
        Assert.Contains("Undid: Choice", vm.Toasts.Visible.Select(m => m.Text));
        Assert.Contains(overlay.GetVisualDescendants().OfType<Button>(), b => b.Content as string == "Keep on top" && b.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void Board_PickOverlay_TapACard_ChosenOnTopAndWalkResumes()
    {
        var pick = Phen("Interplanar Tunnel", B("phenomenonPickToTop", ("reveal", "3")));
        var settings = new GameSettings { PhenomenonMode = PhenomenonMode.Classic, PhenomenonWalkChance = 100, PhenomenonHellrideChance = 0 };
        var game = TestGames.Create([.. Planes(12), pick], settings, start: true);
        var vm = Board(game);
        var (window, view) = Show(vm);
        Click(window, Centre(Named<Button>(view, "PlaneswalkButton"), window));
        Click(window, Centre(CardAt(view, East), window));

        var pending = Assert.IsType<PickOne>(game.State.Pending);
        var overlay = Assert.IsType<PickOverlay>(vm.Overlay);
        Assert.Equal(pending.Options.Select(c => c.Name), overlay.Cards.Select(c => c.Name));
        Assert.All(overlay.Cards, c => Assert.True(c.IsPickable));
        var cardButtons = view.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("card")).ToList();
        Assert.Equal(overlay.Cards.Select(c => c.Name), cardButtons.Select(AutomationProperties.GetName));
        Assert.All(cardButtons, b => Assert.True(b.Focusable));
        Assert.Equal(["Undo"], overlay.Buttons.Select(b => b.Label));
        Assert.Equal("Interplanar Tunnel: Choose the plane to put on top of the planar deck", overlay.Title);
        var frames = view.GetVisualDescendants().OfType<Border>().Where(b => b.Name == "OverlayCardFrame").ToList();
        Assert.Equal(3, frames.Count);

        var chosen = pending.Options[1];
        Click(window, Centre(frames[1], window));

        Assert.Null(game.State.Pending);
        Assert.Null(vm.Overlay);
        Assert.Equal("P3", Assert.Single(game.State.Map[Coord.Origin]).Name); // the walk resumed
        Assert.Contains($"{chosen.Name} put on top of the planar deck", vm.Toasts.Log.Select(m => m.Text));
        // On top, so it is the first plane drawn when the walk fills in the new neighbours.
        Assert.Contains(game.State.Map.Values.SelectMany(c => c), c => c.Name == chosen.Name);
    }

    [AvaloniaFact]
    public void Board_NextTurn_UpkeepCounter_ToastAndBadge()
    {
        var game = Started(Plane("Clock Tower", "time", B("counterOnUpkeep", ("amount", "1"))), players: ["Ann", "Bob"]);
        var vm = Board(game);
        var (window, view) = Show(vm);
        // Ann's upkeep ran when the game started.
        Assert.Equal("1 time", ((CellViewModel)CardAt(view, Coord.Origin).DataContext!).Badge);

        Click(window, Centre(Named<Button>(view, "NextTurnButton"), window));

        Assert.Equal("Bob", game.State.Turns!.Active);
        Assert.Contains("Clock Tower: 2 time", vm.Toasts.Visible.Select(m => m.Text));
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Clock Tower: 2 time" && t.FindAncestorOfType<ToastHost>() is not null);
        var cell = CardAt(view, Coord.Origin);
        Assert.Equal("2 time", ((CellViewModel)cell.DataContext!).Badge);
        Assert.Contains(cell.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "2 time" && t.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void Board_ModalBlocksBoard()
    {
        var game = Started();
        var vm = Board(game, initial: [new Reminder(Plane("P0"), "Read this first", true)]);
        var (window, view) = Show(vm);

        var modal = Named<Border>(view, "ModalLayer");
        Assert.True(modal.IsEffectivelyVisible);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Read this first" && t.IsEffectivelyVisible);
        foreach (var name in new[] { "PlaneswalkButton", "ChaosButton", "MenuButton" })
            Assert.False(Named<Button>(view, name).IsEffectivelyEnabled, name);

        Click(window, Centre(CardAt(view, East), window)); // under the modal
        Key(window, Avalonia.Input.Key.C); // board shortcuts are refused (Space/Enter would acknowledge)
        Assert.Equal("Read this first", vm.Modal?.Text);
        Assert.Null(vm.Overlay);
        Assert.Null(game.State.Pending);

        Click(window, Centre(Named<Button>(view, "ModalOkButton"), window));
        Assert.Null(vm.Modal);
        Assert.False(modal.IsEffectivelyVisible);
        Assert.True(Named<Button>(view, "PlaneswalkButton").IsEffectivelyEnabled);
    }

    [AvaloniaFact]
    public void Board_ModalScrim_LetsTheBoardShowThrough()
    {
        var vm = Board(Started(), initial: [new Reminder(Plane("P0"), "Read this first", true)]);
        var (_, view) = Show(vm);
        var scrim = Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(Named<Border>(view, "ModalLayer").Background);
        Assert.InRange(scrim.Color.A / 255.0 * scrim.Opacity, 0.55, 0.65);
        var overlay = view.GetVisualDescendants().OfType<OverlayView>().Single();
        Assert.Same(Named<Border>(view, "ModalLayer").Background, overlay.Background);
    }

    [AvaloniaFact]
    public void Board_PortraitPanelsAtBottom()
    {
        var (window, view) = Show(Board(Started()), 1080, 1920);
        var lowestCell = Cards(view).Max(c => BoundsIn(c, window).Bottom);
        foreach (var name in MainButtons)
        {
            var rect = BoundsIn(Named<Button>(view, name), window);
            Assert.True(rect.Top >= lowestCell - Eps, $"{name} at {rect} is not below the board ({lowestCell})");
            Assert.True(Inside(rect, new Rect(0, 0, 1080, 1920)), $"{name} at {rect}");
        }
        Assert.Contains("portrait", view.Classes);
    }

    [AvaloniaFact]
    public void Board_PortraitPersistentPhenomena_SideItemsUseRightPanelShare()
    {
        var vm = Board(Started());
        var (window, view) = Show(vm, 1080, 1920);
        var full = (double)view.Resources["SideItemWidth"]!;
        vm.PersistentPhenomena = [Phen("Storm")];
        window.UpdateLayout();

        var layout = ExpectedLayout(1080, 1920);
        var ui = 1920.0 / 1080.0;
        var expected = Math.Max(48 * ui,
            (layout.BottomBar.Width * (1 - DiamondPanel.PortraitLeftShare) - 3 * 24) / 3);
        var narrowed = (double)view.Resources["SideItemWidth"]!;
        Assert.True(narrowed < full, $"side items should shrink when the left panel appears ({narrowed} vs {full})");
        Assert.Equal(expected, narrowed, 0.5);
    }

    [AvaloniaFact]
    public void Board_PortraitPersistentPhenomena_ThreeSideItemsPerRow_NoVerticalOverflow()
    {
        var vm = Board(Started(Plane("P0", "scroll")));
        var (window, view) = Show(vm, 1080, 1920);
        vm.PersistentPhenomena = [Phen("Storm")];
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        // The first three side buttons (Planeswalk, Chaos, Undo) share one row even with the left panel taking
        // its share of the bottom bar; the pill/counter row wraps below.
        var first = BoundsIn(Named<Button>(view, "PlaneswalkButton"), window);
        var second = BoundsIn(Named<Button>(view, "ChaosButton"), window);
        var third = BoundsIn(Named<Button>(view, "UndoButton"), window);
        Assert.Equal(first.Top, second.Top, 1.0);
        Assert.Equal(first.Top, third.Top, 1.0);
        Assert.True(first.Right <= second.Left + Eps, $"{first} overlaps {second}");
        Assert.True(second.Right <= third.Left + Eps, $"{second} overlaps {third}");
        var fourth = BoundsIn(Named<Button>(view, "LogButton"), window);
        Assert.True(fourth.Top >= first.Bottom - Eps, $"fourth item {fourth} should wrap below the first row {first}");

        var rightPanel = view.GetVisualDescendants().OfType<Control>()
            .Single(c => c.Parent is DiamondPanel && DiamondPanel.GetRegion(c) == DiamondRegion.RightPanel);
        var scroll = Assert.IsType<ScrollViewer>(rightPanel.GetVisualDescendants().OfType<ScrollViewer>().First());
        Assert.True(scroll.Extent.Height <= scroll.Viewport.Height + Eps,
            $"bottom bar overflows vertically: extent {scroll.Extent.Height}, viewport {scroll.Viewport.Height}");
        var counterLabel = Named<TextBlock>(view, "CounterLabel");
        Assert.True(counterLabel.IsEffectivelyVisible);
        Assert.Equal("P0 · scroll", counterLabel.Inlines!.Text);
    }

    /// <summary>The visual contract of choosing a walk target, stated in theme tokens (Theme.axaml), not numbers.</summary>
    [AvaloniaFact]
    public void Board_ChoosingWalk_TargetsGlow_OthersDim()
    {
        var vm = Board(Started());
        var (window, view) = Show(vm, 1920, 1080);
        Assert.All(Cards(view), c => Assert.Equal(1.0, c.Opacity));

        vm.PlaneswalkCommand.Execute(null);
        window.UpdateLayout();

        var target = CardAt(view, East);
        var hellride = CardAt(view, new Coord(1, 1));
        var other = CardAt(view, new Coord(2, 0));
        var dim = Token<double>("Opacity.Dim");
        Assert.Equal(1.0, target.Opacity);
        Assert.Equal(1.0, hellride.Opacity);
        Assert.Equal(dim, other.Opacity, 3);
        Assert.Equal(dim, CardAt(view, Coord.Origin).Opacity, 3);

        // Walk targets glow gold, hellride targets violet, everything else has neither.
        var walk = Named<Border>(target, "Frame").BoxShadow;
        var hell = Named<Border>(hellride, "Frame").BoxShadow;
        Assert.Equal(Token<Avalonia.Media.Color>("Glow.Walk.Color"), walk[0].Color);
        Assert.Equal(Token<Avalonia.Media.Color>("Glow.Hellride.Color"), hell[0].Color);
        Assert.NotEqual(walk[0].Color, hell[0].Color);
        Assert.Equal(Resource<Avalonia.Media.BoxShadows>(view, "Glow.Walk"), walk);
        Assert.Equal(Resource<Avalonia.Media.BoxShadows>(view, "Glow.Hellride"), hell);
        Assert.True(walk[0].Blur > 0 && walk[0].Spread > 0);
        var otherFrame = Named<Border>(other, "Frame").BoxShadow;
        Assert.DoesNotContain(Enumerable.Range(0, otherFrame.Count).Select(i => otherFrame[i].Color), c => c == walk[0].Color || c == hell[0].Color);

        // The thin edge repeats the glow colour (an opaque, bright line even where the halo is hidden by a neighbour).
        Assert.Same(Token<object>("Glow.Walk.Edge"), Named<Border>(target, "Glow").BorderBrush);
        Assert.Same(Token<object>("Glow.Hellride.Edge"), Named<Border>(hellride, "Glow").BorderBrush);
        Assert.NotEqual(Named<Border>(other, "Glow").BorderBrush, Named<Border>(target, "Glow").BorderBrush);

        // Glow size follows the window: twice the blur at 2160p.
        var big = Show(vm, 3840, 2160).View;
        Assert.Equal(2 * walk[0].Blur, Named<Border>(CardAt(big, East), "Frame").BoxShadow[0].Blur, 2);
    }

    /// <summary>Keyboard focus on an overlay / modal button is visible: the gold focus glow (touch/mouse focus is not).</summary>
    [AvaloniaFact]
    public void Board_ModalOkButton_FocusShowsGoldGlow()
    {
        var vm = Board(Started(), initial: [new Reminder(Plane("P0"), "Read this first", true)]);
        var (window, view) = Show(vm);
        var ok = Named<Button>(view, "ModalOkButton");
        ok.Focus(Avalonia.Input.NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var presenter = ok.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First(p => p.Name == "PART_ContentPresenter");
        Assert.Equal(Token<Avalonia.Media.BoxShadows>("Glow.Focus"), presenter.BoxShadow);
        Assert.Same(Token<Avalonia.Media.IBrush>("Gold.Bright"), presenter.BorderBrush);
    }

    /// <summary>Cards float inside the window: nothing (cells, panels) touches the window edge, and the margins are even.</summary>
    [AvaloniaTheory]
    [InlineData(1920, 1080)]
    [InlineData(1080, 1920)]
    [InlineData(3840, 2160)]
    public void Board_KeepsAnOuterMarginToTheWindowEdge(double width, double height)
    {
        const double Px = 1;
        var vm = Board(Started(Plane("P0", "scroll"), players: ["Ann", "Bob"]));
        var (window, view) = Show(vm, width, height);
        for (var i = 0; i < 3; i++) vm.ShowReason($"Toast {i}");
        vm.ToggleLogCommand.Execute(null);
        window.UpdateLayout();
        var inset = DiamondPanel.ScaledInset(Token<double>("Space.Outer"), height);
        Assert.True(inset >= 8, $"inset {inset}");
        var cells = Cards(view).Select(c => BoundsIn(c, window)).ToList();
        var regions = view.GetVisualDescendants().OfType<Control>()
            .Where(c => c.Parent is DiamondPanel && c.IsEffectivelyVisible && DiamondPanel.GetRegion(c) is DiamondRegion.TopBars or DiamondRegion.LeftPanel or DiamondRegion.RightPanel)
            .ToDictionary(c => DiamondPanel.GetRegion(c), c => BoundsIn(c, window));
        var toasts = view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("toast")).Select(t => BoundsIn(t, window)).ToList();
        Assert.Equal(3, toasts.Count);
        var drawer = view.GetVisualDescendants().OfType<LogDrawer>().Single();
        Assert.True(drawer.IsEffectivelyVisible);
        var named = new[] { "PlaneswalkButton", "StatusText" }.Select(n => BoundsIn(Named<Control>(view, n), window));
        foreach (var r in cells.Concat(regions.Values).Concat(toasts).Concat(named).Append(BoundsIn(drawer, window)))
            // Layout rounding snaps a control's position and size separately (each by ≤ 0.5 px), so an edge may drift by ≤ 1 px.
            Assert.True(r.Left >= inset - Px && r.Top >= inset - Px && r.Right <= width - inset + Px && r.Bottom <= height - inset + Px,
                $"{r} is closer than {inset} px to the window edge");
        // Even margins: the outermost content is the same distance from opposite window edges.
        var all = cells.Concat(regions.Values).ToList();
        Assert.InRange(all.Min(r => r.Left) - (width - all.Max(r => r.Right)), -Px, Px);
        Assert.InRange(all.Min(r => r.Top) - (height - all.Max(r => r.Bottom)), -Px, Px);
        if (width < height) // portrait: the diamond itself is centred left-right
            Assert.Equal(cells.Min(r => r.Left), width - cells.Max(r => r.Right), 1);
    }

    /// <summary>Layering: overlay over the board, toasts over the overlay (its actions raise them), the modal over everything.</summary>
    [AvaloniaFact]
    public void Board_Toasts_AboveOverlay_BelowModal()
    {
        var vm = Board(Started());
        var (window, view) = Show(vm);
        Key(window, Avalonia.Input.Key.C);
        Assert.IsType<ZoomOverlay>(vm.Overlay);
        vm.ShowReason("Raised while the overlay is open");
        window.UpdateLayout();

        var overlay = view.GetVisualDescendants().OfType<OverlayView>().Single();
        var toastHost = view.GetVisualDescendants().OfType<ToastHost>().Single();
        var modal = Named<Border>(view, "ModalLayer");
        Assert.True(overlay.IsEffectivelyVisible && toastHost.IsEffectivelyVisible);
        var content = Named<Panel>(view, "BoardContent");
        var root = Assert.IsType<Panel>(content.Parent);
        int Order(Panel parent, Visual v) { while (v.GetVisualParent() != parent) v = v.GetVisualParent()!; return parent.Children.IndexOf((Control)v); }
        Assert.All(root.Children, c => Assert.Equal(0, c.ZIndex));
        Assert.True(Order(content, toastHost) > Order(content, overlay), "toasts must paint above the overlay");
        Assert.True(root.Children.IndexOf(content) < root.Children.IndexOf(modal), "the modal must paint above the content and toasts");
        // The toast stays in the board area and never takes clicks meant for the overlay.
        var toast = BoundsIn(view.GetVisualDescendants().OfType<Border>()
            .Single(b => b.Classes.Contains("toast") && b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Raised while the overlay is open")), window);
        Assert.True(Inside(toast, ExpectedLayout(1920, 1080).Board), $"toast {toast} outside the board area");
        Assert.False(toastHost.IsHitTestVisible);
    }

    private static T Resource<T>(Control view, string key) =>
        view.TryFindResource(key, view.ActualThemeVariant, out var v) && v is T t
            ? t : throw new InvalidOperationException($"{key} missing");

    [AvaloniaFact]
    public void Board_Keyboard_Shortcuts()
    {
        var game = Started(players: ["Ann", "Bob"]);
        var vm = Board(game);
        var (window, _) = Show(vm);

        Key(window, Avalonia.Input.Key.Space);
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
        Key(window, Avalonia.Input.Key.Space);
        Assert.Null(game.State.Pending);
        Key(window, Avalonia.Input.Key.Space);
        Key(window, Avalonia.Input.Key.Escape);
        Assert.Null(game.State.Pending);

        Key(window, Avalonia.Input.Key.C);
        Assert.IsType<ZoomOverlay>(vm.Overlay); // P0 has no automated chaos
        Key(window, Avalonia.Input.Key.Escape);
        Assert.Null(vm.Overlay);

        Key(window, Avalonia.Input.Key.N);
        Assert.Equal("Bob", game.State.Turns!.Active);

        Key(window, Avalonia.Input.Key.Z, RawInputModifiers.Control);
        Assert.Equal("Ann", game.State.Turns!.Active);
        Assert.Contains("Undid: Next turn", vm.Toasts.Visible.Select(m => m.Text));

        Key(window, Avalonia.Input.Key.F11);
        Assert.Equal(WindowState.FullScreen, window.WindowState);
        Key(window, Avalonia.Input.Key.F11);
        Assert.Equal(WindowState.Normal, window.WindowState);
    }

    [AvaloniaFact]
    public void Board_Keyboard_ArrowsSelectTarget_EnterWalks()
    {
        var game = Started(players: ["Ann", "Bob"]);
        var vm = Board(game);
        var (window, view) = Show(vm);

        Key(window, Avalonia.Input.Key.Space);
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
        Assert.Null(vm.KeyboardTarget);
        Key(window, Avalonia.Input.Key.Right);
        Assert.Equal(East, vm.KeyboardTarget);
        Assert.Contains("focus", CardAt(view, East).Classes);
        Assert.Equal(1.0, CardAt(view, East).Opacity);

        Key(window, Avalonia.Input.Key.Enter);
        Assert.Null(game.State.Pending);
        Assert.Equal("P3", game.State.Active.Single().Name); // east was the P3 neighbour
        Assert.Null(vm.KeyboardTarget);
    }

    [AvaloniaFact]
    public void Board_Space_OnFocusedButtonOrMenuItem_PressesItNotPlaneswalk()
    {
        var game = Started(players: ["Ann", "Bob"]);
        var vm = Board(game);
        var (window, view) = Show(vm);

        vm.CellCommand.Execute(East); // zoom: its Close button can take the focus
        window.UpdateLayout();
        var close = view.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Close");
        Assert.True(close.Focus());
        Key(window, Avalonia.Input.Key.Space);
        Assert.Null(game.State.Pending); // no planeswalk
        Assert.Null(vm.Overlay); // the focused button was pressed

        var strip = view.GetVisualDescendants().OfType<TrackerStrip>().Single();
        var bob = strip.GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter as string == "Bob");
        window.MouseDown(Centre(bob, window), MouseButton.Right);
        window.MouseUp(Centre(bob, window), MouseButton.Right);
        Dispatcher.UIThread.RunJobs();
        var item = strip.PlayerMenu!.Items.Cast<MenuItem>().First();
        Assert.True(item.Focus());
        Assert.True(item.IsFocused);
        Key(window, Avalonia.Input.Key.Space);
        Assert.Null(game.State.Pending);
        strip.PlayerMenu!.Close();

        // Focus on something that isn't a button: Space still planeswalks.
        view.Focusable = true;
        Assert.True(view.Focus());
        Key(window, Avalonia.Input.Key.Space);
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
    }

    [AvaloniaFact]
    public void Board_MouseClickOnMainButton_LeavesSpaceToPlaneswalk()
    {
        var game = Started(Plane("P0", "scroll", B("counterOnChaos", ("amount", "1"))), players: ["Ann", "Bob"]);
        var vm = Board(game);
        var (window, view) = Show(vm);

        Click(window, Centre(Named<Button>(view, "ChaosButton"), window));
        Assert.Equal(1, vm.ActiveCounters[0].Value);
        Assert.Null(vm.Overlay);

        Key(window, Avalonia.Input.Key.Space);

        Assert.IsType<ChoosingWalkTarget>(game.State.Pending); // Space planeswalked
        Assert.Equal(1, vm.ActiveCounters[0].Value); // and didn't roll Chaos again
        Key(window, Avalonia.Input.Key.Escape);

        // The board's main buttons never take keyboard focus; tracker and overlay/modal buttons do.
        var strip = view.GetVisualDescendants().OfType<TrackerStrip>().Single();
        var boardButtons = MainButtons.Append("StatusCancelButton").Select(n => Named<Button>(view, n))
            .Concat(view.GetVisualDescendants().OfType<Button>().Where(b => b.Content as string is "+" or "−"))
            .ToList();
        Assert.Equal(9, boardButtons.Count);
        Assert.All(boardButtons, b => Assert.False(b.Focusable, b.Name ?? b.Content?.ToString() ?? b.CommandParameter?.ToString()));
        var trackerButtons = new[] { Named<Button>(strip, "NextTurnButton"), Named<Button>(strip, "ExtraTurnButton") }
            .Concat(strip.GetVisualDescendants().OfType<Button>().Where(b => b.CommandParameter is "Ann" or "Bob"))
            .ToList();
        Assert.Equal(4, trackerButtons.Count);
        Assert.All(trackerButtons, b => Assert.True(b.Focusable, b.Name ?? b.Content?.ToString() ?? b.CommandParameter?.ToString()));
        Assert.True(Named<Button>(view, "ModalOkButton").Focusable);
    }

    [AvaloniaFact]
    public void Board_CardView_KeyboardFocus_EnterAndSpaceZoomCard()
    {
        var game = Started();
        var vm = Board(game);
        var (window, view) = Show(vm);

        var east = CardAt(view, East);
        Assert.True(east.Focusable);
        Assert.True(east.Focus(NavigationMethod.Tab));
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.True(east.IsFocused);
        Assert.Contains(":focus-visible", east.Classes);
        var glow = Named<Border>(east, "Glow");
        Assert.Equal(new Thickness(3), glow.BorderThickness);
        Assert.Same(Token<Avalonia.Media.IBrush>("Gold.Bright"), glow.BorderBrush);

        Key(window, Avalonia.Input.Key.Enter);
        Assert.IsType<ZoomOverlay>(vm.Overlay);
        Assert.Null(game.State.Pending);
        Key(window, Avalonia.Input.Key.Escape);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(vm.Overlay);

        var origin = CardAt(view, Coord.Origin);
        Assert.True(origin.Focus(NavigationMethod.Tab));
        Dispatcher.UIThread.RunJobs();
        Assert.True(origin.IsFocused);
        Key(window, Avalonia.Input.Key.Space);
        Assert.IsType<ZoomOverlay>(vm.Overlay); // Space zoomed the focused card instead of planeswalking
        Assert.Null(game.State.Pending);
        Key(window, Avalonia.Input.Key.Escape);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(vm.Overlay);

        // Clicking a card that opens the zoom overlay leaves the focus on the overlay's button.
        Click(window, Centre(east, window));
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.IsType<ZoomOverlay>(vm.Overlay);
        var overlay = view.GetVisualDescendants().OfType<OverlayView>().Single();
        var focused = Assert.IsType<Button>(window.FocusManager?.GetFocusedElement());
        Assert.Same(overlay, focused.FindAncestorOfType<OverlayView>());
        Key(window, Avalonia.Input.Key.Escape);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(vm.Overlay);

        // Clicking an empty cell does not leave focus on its card: Space still planeswalks.
        var empty = CardAt(view, new Coord(2, 0));
        Click(window, Centre(empty, window));
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.True(view.IsFocused);
        Key(window, Avalonia.Input.Key.Space);
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
    }

    [AvaloniaFact]
    public void Board_TrackerMouseClick_NextTurn_LeavesSpaceToPlaneswalk()
    {
        var game = Started(players: ["Ann", "Bob"]);
        var vm = Board(game);
        var (window, view) = Show(vm);
        var strip = view.GetVisualDescendants().OfType<TrackerStrip>().Single();
        var next = Named<Button>(strip, "NextTurnButton");

        Click(window, Centre(next, window));
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.Equal("Bob", game.State.Turns!.Active);
        Assert.True(view.IsFocused);
        Assert.Same(view, window.FocusManager?.GetFocusedElement());

        Key(window, Avalonia.Input.Key.Space);
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending); // Space planeswalked
        Assert.Equal("Bob", game.State.Turns!.Active); // and did not advance the turn again
    }

    [AvaloniaFact]
    public void Board_TrackerKeyboard_ButtonsActivate()
    {
        var game = Started(players: ["Ann", "Bob"]);
        var vm = Board(game);
        var (window, view) = Show(vm);
        var strip = view.GetVisualDescendants().OfType<TrackerStrip>().Single();
        Button Player(string name) => strip.GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter as string == name);

        var next = Named<Button>(strip, "NextTurnButton");
        Assert.True(next.Focusable);
        Assert.True(next.Focus());
        Key(window, Avalonia.Input.Key.Space);
        Assert.Equal("Bob", game.State.Turns!.Active);
        Assert.Null(game.State.Pending); // Space pressed the focused button, not Planeswalk
        Assert.True(next.IsFocused); // keyboard activation does not move focus to the board

        var extra = Named<Button>(strip, "ExtraTurnButton");
        Assert.True(extra.Focusable);
        Assert.True(extra.Focus());
        Key(window, Avalonia.Input.Key.Space);
        Assert.Equal("Bob", game.State.Turns!.NextOverride);
        Assert.Null(game.State.Pending);
        Assert.True(extra.IsFocused);

        var ann = Player("Ann");
        Assert.True(ann.Focusable);
        Assert.True(ann.Focus());
        Key(window, Avalonia.Input.Key.Space);
        Assert.Equal("Ann", game.State.Turns!.Active);
        Assert.Null(game.State.Pending);
    }

    [AvaloniaFact]
    public void Board_TrackerKeyboard_PlayerContextMenu_OpensAndExecutes()
    {
        var game = Started(players: ["Ann", "Bob"]);
        var vm = Board(game);
        var (window, view) = Show(vm);
        var strip = view.GetVisualDescendants().OfType<TrackerStrip>().Single();
        Button Player(string name) => strip.GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter as string == name);

        var ann = Player("Ann");
        Assert.True(ann.Focus());
        Key(window, Avalonia.Input.Key.F10, RawInputModifiers.Shift);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var menu = Assert.IsType<ContextMenu>(strip.PlayerMenu);
        Assert.True(menu.IsOpen);
        var items = menu.Items.Cast<MenuItem>().ToList();
        Assert.Equal(["Takes the next turn", "Remove from the game"], items.Select(i => i.Header as string));
        Assert.All(items, i => Assert.Equal("Ann", i.CommandParameter));
        Assert.True(items[0].IsFocused);

        items[0].Command!.Execute(items[0].CommandParameter);
        menu.Close();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.Equal("Ann", game.State.Turns!.NextOverride);

        // The keyboard menu shortcut opens the same menu for another player.
        var bob = Player("Bob");
        Assert.True(bob.Focus());
        Key(window, Avalonia.Input.Key.F10, RawInputModifiers.Shift);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var appsMenu = Assert.IsType<ContextMenu>(strip.PlayerMenu);
        Assert.True(appsMenu.IsOpen);
        var bobItems = appsMenu.Items.Cast<MenuItem>().ToList();
        Assert.Equal(["Takes the next turn", "Remove from the game"], bobItems.Select(i => i.Header as string));
        Assert.All(bobItems, i => Assert.Equal("Bob", i.CommandParameter));
        Assert.True(bobItems[0].IsFocused);
        appsMenu.Close();
    }

    [AvaloniaTheory]
    [InlineData(1080, 1920)]
    [InlineData(1920, 1080)]
    public void Board_CounterValue_OneLineBetweenButtons(double width, double height)
    {
        var vm = Board(Started(Plane("P0", "scroll")));
        var (_, view) = Show(vm, width, height);
        var label = Named<TextBlock>(view, "CounterLabel");
        var value = Named<TextBlock>(view, "CounterValue");
        Assert.Equal("P0 · scroll", label.Inlines!.Text);
        Assert.Equal("0", value.Text);
        Assert.Single(value.TextLayout.TextLines);
        var minus = BoundsIn(view.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "−"), view);
        var plus = BoundsIn(view.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "+"), view);
        var shown = BoundsIn(value, view);
        Assert.True(shown.Left >= minus.Right - Eps && shown.Right <= plus.Left + Eps, $"{shown} not between {minus} and {plus}");
        Assert.Equal(minus.Center.Y, shown.Center.Y, 1.0);
        Assert.True(BoundsIn(label, view).Bottom <= minus.Top + Eps, "the label sits above the value row");
    }

    [AvaloniaFact]
    public void Board_DisabledButton_TooltipAndTapShowReason()
    {
        var vm = Board(Started());
        var (window, view) = Show(vm);
        var undo = Named<Button>(view, "UndoButton");
        Assert.False(undo.IsEffectivelyEnabled);
        Assert.Equal("Nothing to undo", ToolTip.GetTip(undo));

        Click(window, Centre(undo, window));

        Assert.Equal(new PlayerMessage("Nothing to undo", MessageKind.Warning), vm.Toasts.Visible.Last());

        Click(window, Centre(Named<Button>(view, "ChaosButton"), window)); // enabled: no reason toast, it acts
        Assert.Null(ToolTip.GetTip(Named<Button>(view, "ChaosButton")));
        Assert.IsType<ZoomOverlay>(vm.Overlay);
    }

    [AvaloniaFact]
    public void Board_Toasts_BottomRight_MaxThree()
    {
        var vm = Board(Started());
        var (window, view) = Show(vm, 1920, 1080);
        for (var i = 0; i < 5; i++) vm.ShowReason("Message " + i);
        window.UpdateLayout();

        var toasts = view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("toast")).ToList();
        Assert.Equal(3, toasts.Count);
        foreach (var toast in toasts)
        {
            var rect = BoundsIn(toast, window);
            Assert.True(rect.Left > 1920 / 2.0 && rect.Top > 1080 / 2.0, $"{rect} not bottom-right");
            Assert.True(Inside(rect, new Rect(0, 0, 1920, 1080)));
        }
        var texts = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.FindAncestorOfType<ToastHost>() is not null)
            .Select(t => t.Text).ToList();
        Assert.Equal(["Message 2", "Message 3", "Message 4"], texts);
    }

    [AvaloniaTheory]
    [InlineData(1080, 1920)]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    public void Board_Toasts_NeverCoverPanelButtons(double width, double height)
    {
        var vm = Board(Started(Plane("P0", "scroll"), players: ["Ann", "Bob"]));
        var (window, view) = Show(vm, width, height);
        for (var i = 0; i < 3; i++) vm.ShowReason($"A fairly long warning message number {i} that wraps onto a second line");
        window.UpdateLayout();

        var toasts = view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("toast")).ToList();
        Assert.Equal(3, toasts.Count);
        var panels = view.GetVisualDescendants().OfType<Control>()
            .Where(c => DiamondPanel.GetRegion(c) is DiamondRegion.TopBars or DiamondRegion.LeftPanel or DiamondRegion.RightPanel
                        && c.Parent is DiamondPanel);
        var buttons = panels.SelectMany(p => p.GetVisualDescendants().OfType<Button>()).Where(b => b.IsEffectivelyVisible).ToList();
        Assert.Contains(buttons, b => b.Name == "PlaneswalkButton");
        Assert.Contains(buttons, b => b.Content as string == "+");
        var newest = BoundsIn(toasts[^1], window);
        var area = ExpectedLayout(width, height).Board;
        Assert.True(newest.Bottom >= area.Bottom - 40, $"newest toast {newest} not at the bottom of {area}");
        foreach (var toast in toasts)
        {
            var rect = BoundsIn(toast, window);
            Assert.True(Inside(rect, new Rect(0, 0, width, height)), $"{rect} off screen");
            // Their own region: the bottom-right of the board area (in portrait, just above the bottom bar).
            Assert.True(Inside(rect, area), $"toast {rect} outside the board area {area}");
            Assert.True(rect.Right >= area.Right - 40, $"toast {rect} not right-aligned in {area}");
            foreach (var button in buttons)
            {
                var overlap = rect.Intersect(BoundsIn(button, window));
                Assert.True(overlap.Width < Eps || overlap.Height < Eps,
                    $"toast {rect} covers {button.Name ?? button.Content as string} at {BoundsIn(button, window)}");
            }
        }
    }

    private sealed class ThrowsOnChaos : EternitiesMap.Core.Behaviours.IBehaviour
    {
        public void OnChaos(EternitiesMap.Core.Behaviours.IBehaviourContext ctx, CardDef self) => throw new InvalidOperationException("bug");
    }

    /// <summary>A started game whose starting plane P0 has already failed and been switched off by the engine.</summary>
    private static Game WithASwitchedOffCard()
    {
        var registry = EternitiesMap.Core.Behaviours.BehaviourRegistry.CreateDefault();
        registry.Register("throwsOnChaos", _ => new ThrowsOnChaos());
        var game = new Game([Plane("P0", null, B("throwsOnChaos")), .. Planes(12, from: 1)],
            new GameSettings { PhenomenonMode = PhenomenonMode.Off }, new StableRandom(), registry, new NoPackSettings());
        Assert.True(game.Start().Ok);
        Assert.Throws<EternitiesMap.Core.Behaviours.BehaviourFailedException>(() => game.RollChaos());
        return game;
    }

    [AvaloniaFact]
    public void Board_SwitchedOffCard_IsDrawnAsItsStandInErrorCard_InItsCell_AndWhenZoomed()
    {
        var vm = Board(WithASwitchedOffCard());
        var (window, view) = Show(vm);

        var cell = view.GetVisualDescendants().OfType<CardView>().Single(c => ((CellViewModel)c.DataContext!).Coord == Coord.Origin);
        var standIn = cell.GetVisualDescendants().OfType<ErrorCardView>().Single();
        Assert.True(standIn.IsEffectivelyVisible);
        Assert.Equal("Betwixt The Aether Itself", ((EternitiesMap.App.Presentation.ErrorCard)standIn.DataContext!).Name);
        // It fills the cell like a card image would, and stays inside it.
        var cellBounds = BoundsIn(cell, window);
        var bounds = BoundsIn(standIn, window);
        Assert.True(bounds.Width > cellBounds.Width * 0.8 && bounds.Height > cellBounds.Height * 0.8, $"stand-in {bounds} in cell {cellBounds}");
        Assert.True(cellBounds.Inflate(1).Contains(bounds), $"stand-in {bounds} leaves cell {cellBounds}");
        Assert.DoesNotContain(cell.GetVisualDescendants().OfType<Image>(), i => i.IsEffectivelyVisible);
        // Ordinary cards have no error card in them.
        var other = view.GetVisualDescendants().OfType<CardView>().First(c => ((CellViewModel)c.DataContext!).Cards.Any(d => d.Id == "t:P1"));
        Assert.DoesNotContain(other.GetVisualDescendants().OfType<ErrorCardView>(), e => e.IsEffectivelyVisible);
        Assert.Contains(other.GetVisualDescendants().OfType<Image>(), i => i.IsEffectivelyVisible);

        vm.CellCommand.Execute(Coord.Origin); // zoom
        window.UpdateLayout();
        var overlay = view.GetVisualDescendants().OfType<OverlayView>().Single();
        var zoomed = overlay.GetVisualDescendants().OfType<ErrorCardView>().Single(e => e.IsEffectivelyVisible);
        Assert.True(zoomed.Bounds.Width > bounds.Width * 2, $"zoomed stand-in {zoomed.Bounds} vs cell {bounds}");
    }

    [AvaloniaFact]
    public void Board_LogDrawer_ShowsLogNewestFirst()
    {
        var vm = Board(Started());
        var (window, view) = Show(vm);
        vm.ShowReason("First");
        vm.ShowReason("Second");
        var drawer = view.GetVisualDescendants().OfType<LogDrawer>().Single();
        Assert.False(drawer.IsEffectivelyVisible);

        Click(window, Centre(Named<Button>(view, "LogButton"), window));

        Assert.True(drawer.IsEffectivelyVisible);
        var texts = drawer.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).Where(t => t is "First" or "Second");
        Assert.Equal(["Second", "First"], texts);
    }

    [AvaloniaFact]
    public void Board_PlaceholderImage_ShowsCardName()
    {
        var vm = Board(Started(), new FakeImages("t:P3"));
        var (_, view) = Show(vm);

        TextBlock? NameOn(CardView card) => card.GetVisualDescendants().OfType<TextBlock>()
            .SingleOrDefault(t => t.Name == "PlaceholderName" && t.IsEffectivelyVisible);
        Assert.Equal("P3", NameOn(CardAt(view, East))?.Text);
        Assert.Null(NameOn(CardAt(view, Coord.Origin)));
    }

    [AvaloniaFact]
    public void Board_MergedCell_ShowsBothCardsSideBySide()
    {
        var merge = Phen("Merge", B("phenomenonMergePlanes"));
        var settings = new GameSettings { PhenomenonMode = PhenomenonMode.Classic, PhenomenonWalkChance = 100, PhenomenonHellrideChance = 0 };
        var game = TestGames.Create([.. Planes(5), Plane("A"), Plane("B"), .. Planes(6, from: 7), merge], settings, start: true);
        var vm = Board(game, new FakeImages("t:A", "t:B"));
        vm.PlaneswalkCommand.Execute(null);
        vm.CellCommand.Execute(East);
        vm.ChooseCommand.Execute("continue");
        var (window, view) = Show(vm);

        var centre = CardAt(view, Coord.Origin);
        var tiles = centre.GetVisualDescendants().OfType<Border>().Where(b => b.Name == "Tile").Select(t => BoundsIn(t, window)).ToList();
        Assert.Equal(2, tiles.Count);
        Assert.True(tiles[0].Right <= tiles[1].Left + Eps, $"{tiles[0]} / {tiles[1]}");
        Assert.Equal(tiles[0].Width, tiles[1].Width, 0.5);
    }

    [AvaloniaFact]
    public void Board_TrackerStrip_HiddenWithoutPlayers_ShownWithPlayers()
    {
        var (_, plain) = Show(Board(Started()));
        Assert.False(plain.GetVisualDescendants().OfType<TrackerStrip>().Single().IsEffectivelyVisible);

        var game = Started(players: ["Ann", "Bob"]);
        var vm = Board(game);
        var (window, view) = Show(vm);
        var strip = view.GetVisualDescendants().OfType<TrackerStrip>().Single();
        Assert.True(strip.IsEffectivelyVisible);
        Assert.Contains(strip.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Bob");

        Click(window, Centre(Named<Button>(strip, "NextTurnButton"), window));
        Assert.Equal("Bob", game.State.Turns!.Active);
        Click(window, Centre(Named<Button>(strip, "ExtraTurnButton"), window));
        Assert.Equal("Bob", game.State.Turns!.NextOverride);

        // Tap a name: they become active. Its context menu: extra turn / remove (the tooltip says how to open it).
        Button Ann() => strip.GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter as string == "Ann");
        Assert.Equal("Right-click or long-press for more", ToolTip.GetTip(Ann()));
        Click(window, Centre(Ann(), window));
        Assert.Equal("Ann", game.State.Turns!.Active);
        var ann = Ann(); // the strip re-reads the players after every action
        List<MenuItem> MenuFor(Button player)
        {
            window.MouseDown(Centre(player, window), MouseButton.Right);
            window.MouseUp(Centre(player, window), MouseButton.Right);
            var menu = strip.PlayerMenu!;
            Assert.True(menu.IsOpen);
            Assert.Null(player.ContextMenu); // built fresh on every request, never left on the button
            return menu.Items.Cast<MenuItem>().ToList();
        }
        var bobItems = MenuFor(strip.GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter as string == "Bob"));
        Assert.All(bobItems, i => Assert.Equal("Bob", i.CommandParameter));
        strip.PlayerMenu!.Close();

        var items = MenuFor(ann);
        Assert.Equal(["Takes the next turn", "Remove from the game"], items.Select(i => i.Header as string));
        Assert.All(items, i => Assert.Equal("Ann", i.CommandParameter));
        items[1].Command!.Execute(items[1].CommandParameter);
        strip.PlayerMenu!.Close();
        Assert.Equal(["Bob"], game.State.Turns!.Players);
    }

    [AvaloniaFact]
    public void Board_EmptyCell_IsNotFocusableOrTabStop_AndSpaceStillPlaneswalks()
    {
        var game = Started();
        var vm = Board(game);
        var (window, view) = Show(vm);
        var empty = CardAt(view, new Coord(2, 0));
        var filled = CardAt(view, East);
        Assert.False(empty.Focusable);
        Assert.False(empty.IsTabStop);
        Assert.True(filled.Focusable);
        Assert.True(filled.IsTabStop);

        // Even if focus is forced onto the empty cell, Space must fall through to the board shortcut.
        empty.Focusable = true;
        Assert.True(empty.Focus(NavigationMethod.Tab));
        Assert.True(empty.IsFocused);
        Key(window, Avalonia.Input.Key.Space);
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
        Assert.Null(vm.Overlay);
    }

    [AvaloniaFact]
    public void CardView_AccessibleName_TracksCardsAndListsMergedNames()
    {
        var cell = new CellViewModel(new Coord(2, 0));
        var card = new CardView { DataContext = cell };
        var window = new Window { Width = 800, Height = 600, Content = card };
        window.Show();
        window.UpdateLayout();
        Assert.Equal("Empty slot", AutomationProperties.GetName(card));
        Assert.False(card.Focusable);

        cell.Cards = [Plane("One")];
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.Equal("One", AutomationProperties.GetName(card));
        Assert.True(card.Focusable);

        cell.Cards = [Plane("One"), Plane("Two")];
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.Equal("One and Two", AutomationProperties.GetName(card));

        // What the glow and badge show sighted players is spoken too.
        cell.IsTarget = true;
        cell.Badge = "3 scroll";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("One and Two, walk target, 3 scroll", AutomationProperties.GetName(card));
        cell.IsTarget = false;
        cell.Badge = null;
        cell.IsActive = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("One and Two, current plane", AutomationProperties.GetName(card));
        cell.IsActive = false;

        cell.Cards = [];
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.Equal("Empty slot", AutomationProperties.GetName(card));
        Assert.False(card.Focusable);
    }

    [AvaloniaFact]
    public void Board_Modal_OkFocused_SpaceAndEnterAcknowledge()
    {
        var game = Started();
        var vm = Board(game, initial: [new Reminder(Plane("P0"), "First", true), new Reminder(Plane("P0"), "Second", true)]);
        var (window, view) = Show(vm);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Named<Button>(view, "ModalOkButton").IsFocused);

        Key(window, Avalonia.Input.Key.Space);
        Assert.Equal("Second", vm.Modal?.Text);
        Assert.Null(game.State.Pending); // Space acknowledged instead of planeswalking

        _clock.Advance(TimeSpan.FromMilliseconds(300)); // the acknowledgement guard ignores a second press within 300 ms
        Key(window, Avalonia.Input.Key.Enter);
        Assert.Null(vm.Modal);
        Assert.Null(game.State.Pending);
        Assert.Single(vm.Toasts.Log, m => m.Text == "First");

        // A modal opened later by an action also takes the focus.
        BehaviourDef leave = B("onLeaveReminder", ("message", "Bye"), ("onlyIfCounters", "false"), ("resetAfter", "false"));
        var game2 = Started(Plane("Mount", null, leave));
        var vm2 = Board(game2);
        var (window2, view2) = Show(vm2);
        Key(window2, Avalonia.Input.Key.Space);
        Click(window2, Centre(CardAt(view2, East), window2));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Bye", vm2.Modal?.Text);
        Assert.True(Named<Button>(view2, "ModalOkButton").IsFocused);
    }

    [AvaloniaFact]
    public void Board_DisabledCounterButtons_TooltipAndTapShowReason()
    {
        var vm = Board(Started(Plane("P0", "scroll")));
        var (window, view) = Show(vm);
        Button Plus() => view.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "+");
        Assert.Null(ToolTip.GetTip(Plus()));

        vm.PlaneswalkCommand.Execute(null); // pending: counters can't change
        window.UpdateLayout();

        Assert.False(Plus().IsEffectivelyEnabled);
        Assert.Equal("Finish the current step first", ToolTip.GetTip(Plus()));
        Click(window, Centre(Plus(), window));
        Assert.Equal(new PlayerMessage("Finish the current step first", MessageKind.Warning), vm.Toasts.Visible.Last());
        Assert.Equal(0, vm.ActiveCounters[0].Value);

        // Idle zoom overlay counter buttons are enabled and use the same explain wrapper.
        vm.PlaneswalkCommand.Execute(null);
        vm.CellCommand.Execute(Coord.Origin);
        window.UpdateLayout();
        var overlay = view.GetVisualDescendants().OfType<OverlayView>().Single();
        var zoomButtons = overlay.GetVisualDescendants().OfType<Button>().Where(b => b.Content as string is "+" or "−").ToList();
        Assert.Equal(2, zoomButtons.Count);
        Assert.All(zoomButtons, b =>
        {
            Assert.True(b.IsEffectivelyEnabled);
            Assert.Contains("explain", ((Border)b.Parent!).Classes);
        });
    }

    [AvaloniaFact]
    public void Board_TrackerDisabledPlayerButtons_ShowReasonAndTooltip()
    {
        var game = Started(players: ["Ann", "Bob"]);
        var vm = Board(game);
        var (window, view) = Show(vm);

        vm.PlaneswalkCommand.Execute(null); // pending: tracker actions are disabled
        window.UpdateLayout();
        var strip = view.GetVisualDescendants().OfType<TrackerStrip>().Single();
        var ann = strip.GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter as string == "Ann");

        Assert.False(ann.IsEffectivelyEnabled);
        Assert.Equal("Finish the current step first", ToolTip.GetTip(ann));
        Click(window, Centre(ann, window));
        Assert.Equal(new PlayerMessage("Finish the current step first", MessageKind.Warning), vm.Toasts.Visible.Last());

        vm.PlaneswalkCommand.Execute(null); // cancel: enabled again, tooltip returns to the menu hint
        window.UpdateLayout();
        ann = strip.GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter as string == "Ann");
        Assert.True(ann.IsEffectivelyEnabled);
        Assert.Equal("Right-click or long-press for more", ToolTip.GetTip(ann));
    }

    [AvaloniaFact]
    public void Board_ZoomOverlayBehindModal_CounterButtonsDisabledWithReason()
    {
        var card = Plane("P0", "scroll");
        var vm = Board(Started(card), initial: [new ChaosRolled(card, false), new Reminder(card, "Wait", true)]);
        var (window, view) = Show(vm);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        Assert.IsType<ZoomOverlay>(vm.Overlay);
        Assert.NotNull(vm.Modal);
        var overlay = view.GetVisualDescendants().OfType<OverlayView>().Single();
        var zoomButtons = overlay.GetVisualDescendants().OfType<Button>().Where(b => b.Content as string is "+" or "−").ToList();
        Assert.Equal(2, zoomButtons.Count);
        Assert.All(zoomButtons, b =>
        {
            Assert.False(b.IsEffectivelyEnabled);
            Assert.Equal(BoardViewModel.AcknowledgeFirst, ToolTip.GetTip(b));
            Assert.Contains("explain", ((Border)b.Parent!).Classes);
        });
    }

    // ---- Board zoom and pan (issue #68) ----

    [AvaloniaFact]
    public void Board_WheelZoom_ScalesCells_AndClamps()
    {
        var (window, view) = Show(Board(Started()), 1920, 1080);
        var viewport = Viewport(view);
        var origin = CardAt(view, Coord.Origin);
        var fit = VisualRect(origin, window);
        var boardCentre = VisualRect(viewport, window).Center;

        Wheel(window, boardCentre, 1);

        Assert.True(viewport.Zoom > 1, $"zoom {viewport.Zoom}");
        var zoomed = VisualRect(origin, window);
        Assert.Equal(fit.Width * viewport.Zoom, zoomed.Width, 1.0);
        Assert.Equal(fit.Height * viewport.Zoom, zoomed.Height, 1.0);
        Assert.True(zoomed.Width > fit.Width + Eps && zoomed.Height > fit.Height + Eps, $"{fit} -> {zoomed}");

        Wheel(window, boardCentre, 50);
        Assert.Equal(BoardViewport.MaxZoom, viewport.Zoom, 3);
        Wheel(window, boardCentre, -100);
        Assert.Equal(BoardViewport.MinZoom, viewport.Zoom, 3);
        AssertRectEqual(fit, VisualRect(origin, window), "reset by zooming out");
        Assert.Equal(0, viewport.Pan.X, 3);
        Assert.Equal(0, viewport.Pan.Y, 3);
    }

    [AvaloniaFact]
    public void Board_WheelZoom_KeepsThePointUnderTheCursorFixed()
    {
        var (window, view) = Show(Board(Started()), 1920, 1080);
        var viewport = Viewport(view);
        var boardCentre = VisualRect(viewport, window).Center;
        Wheel(window, boardCentre, 2); // zoom in around the centre so the next zoom has room to pan

        var card = CardAt(view, East);
        var before = VisualRect(card, window);
        var pointer = new Point(before.X + 0.7 * before.Width, before.Y + 0.35 * before.Height);
        var relBefore = new Point((pointer.X - before.X) / before.Width, (pointer.Y - before.Y) / before.Height);

        Wheel(window, pointer, 1);

        var after = VisualRect(card, window);
        Assert.True(viewport.Zoom > 1.3, $"zoom {viewport.Zoom}");
        var relAfter = new Point((pointer.X - after.X) / after.Width, (pointer.Y - after.Y) / after.Height);
        Assert.Equal(relBefore.X, relAfter.X, 0.02);
        Assert.Equal(relBefore.Y, relAfter.Y, 0.02);
    }

    [AvaloniaFact]
    public void Board_DragPansZoomedBoard_AndClickWithoutDragStillActivatesCell()
    {
        var vm = Board(Started());
        var (window, view) = Show(vm, 1920, 1080);
        var viewport = Viewport(view);
        Wheel(window, VisualRect(viewport, window).Center, 4);
        Assert.True(viewport.Zoom > 1.3, $"zoom {viewport.Zoom}");

        var origin = CardAt(view, Coord.Origin);
        var before = VisualRect(origin, window);
        var delta = new Vector(40, 25);
        Drag(window, before.Center, delta);

        var after = VisualRect(origin, window);
        Assert.Equal(before.X + delta.X, after.X, 1.0);
        Assert.Equal(before.Y + delta.Y, after.Y, 1.0);
        Assert.Null(vm.Overlay); // a drag is not a tap
        Assert.False(vm.IsChoosingWalkTarget);

        Click(window, after.Center);

        Assert.IsType<ZoomOverlay>(vm.Overlay); // a click without drag still activates the cell
    }

    [AvaloniaFact]
    public void Board_WalkTargetClick_WorksWhileZoomedAndPanned()
    {
        var game = Started();
        var vm = Board(game);
        var (window, view) = Show(vm, 1920, 1080);
        var viewport = Viewport(view);
        var viewportRect = VisualRect(viewport, window);
        Wheel(window, viewportRect.Center, 3);

        var east = CardAt(view, East);
        var before = VisualRect(east, window);
        var delta = new Vector(-30, -15);
        Drag(window, before.Center, delta);
        var moved = VisualRect(east, window);
        Assert.Equal(before.X + delta.X, moved.X, 1.0);
        Assert.Equal(before.Y + delta.Y, moved.Y, 1.0);
        Assert.True(Inside(moved, viewportRect), $"target {moved} outside board area {viewportRect}");

        Click(window, Centre(Named<Button>(view, "PlaneswalkButton"), window));
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
        Click(window, moved.Center);

        Assert.Null(game.State.Pending);
        Assert.Equal("P3", Assert.Single(game.State.Map[Coord.Origin]).Name);
        Assert.Contains("Planeswalked to P3", vm.Toasts.Visible.Select(m => m.Text));
    }

    [AvaloniaFact]
    public void Board_ResetControlAndShortcut_RestoreFitLayout()
    {
        var (window, view) = Show(Board(Started()), 1920, 1080);
        var viewport = Viewport(view);
        var layout = ExpectedLayout(1920, 1080);
        var origin = CardAt(view, Coord.Origin);
        var fit = VisualRect(origin, window);
        var reset = Named<Button>(view, "ResetViewButton");
        Assert.True(reset.IsEffectivelyVisible);
        Assert.True(Inside(VisualRect(reset, window), new Rect(0, 0, 1920, 1080)));

        Wheel(window, VisualRect(viewport, window).Center, 4);
        Drag(window, VisualRect(viewport, window).Center, new Vector(30, 20));
        Assert.True(viewport.Zoom > 1.3, $"zoom {viewport.Zoom}");
        Assert.True(Math.Abs(viewport.Pan.X) > Eps || Math.Abs(viewport.Pan.Y) > Eps, $"pan {viewport.Pan}");

        Click(window, Centre(reset, window));

        Assert.Equal(BoardViewport.MinZoom, viewport.Zoom, 6);
        Assert.Equal(0, viewport.Pan.X, 6);
        Assert.Equal(0, viewport.Pan.Y, 6);
        AssertRectEqual(fit, VisualRect(origin, window), "reset button");
        Assert.Equal(layout.CellWidth, VisualRect(origin, window).Width, 0.5);

        Wheel(window, VisualRect(viewport, window).Center, 4);
        Assert.True(viewport.Zoom > 1.3);
        Key(window, Avalonia.Input.Key.R);

        Assert.Equal(BoardViewport.MinZoom, viewport.Zoom, 6);
        Assert.Equal(0, viewport.Pan.X, 6);
        Assert.Equal(0, viewport.Pan.Y, 6);
        AssertRectEqual(fit, VisualRect(origin, window), "R shortcut");
    }

    [AvaloniaFact]
    public void Board_ZoomPan_OnlyMovesCells_ClippedToBoardArea_PanelsToastsOverlayFixed()
    {
        var vm = Board(Started(players: ["Ann", "Bob"]));
        var (window, view) = Show(vm, 1920, 1080);
        var viewport = Viewport(view);
        var boardArea = ExpectedLayout(1920, 1080).Board;
        var viewportRect = VisualRect(viewport, window);
        Assert.True(viewport.ClipToBounds);
        Assert.True(Inside(viewportRect, boardArea) && Inside(boardArea, viewportRect), $"viewport {viewportRect} vs board {boardArea}");
        Assert.All(Cards(view), c => Assert.True(c.GetVisualAncestors().Contains(viewport), "card outside board viewport"));

        vm.ShowReason("Stay put");
        window.UpdateLayout();
        var panels = view.GetVisualDescendants().OfType<Control>()
            .Where(c => c.Parent is DiamondPanel && DiamondPanel.GetRegion(c) is DiamondRegion.TopBars or DiamondRegion.LeftPanel or DiamondRegion.RightPanel)
            .ToDictionary(c => c, c => VisualRect(c, window));
        Assert.NotEmpty(panels);
        var toast = view.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("toast"));
        var toastBefore = VisualRect(toast, window);

        Wheel(window, viewportRect.Center, 4);
        var originCard = CardAt(view, Coord.Origin);
        var eastCard = CardAt(view, East);
        var gap = new Point((VisualRect(originCard, window).Right + VisualRect(eastCard, window).Left) / 2,
            VisualRect(originCard, window).Center.Y);
        var panBefore = viewport.Pan;
        Drag(window, gap, new Vector(30, 20)); // drag on the board background (gap between cells)
        Assert.True(Math.Abs(viewport.Pan.X - panBefore.X) > Eps || Math.Abs(viewport.Pan.Y - panBefore.Y) > Eps,
            $"drag on the background did not pan: {panBefore} -> {viewport.Pan}");
        Assert.True(viewport.Zoom > 1.3, $"zoom {viewport.Zoom}");
        foreach (var (control, before) in panels)
            AssertRectEqual(before, VisualRect(control, window), $"panel {DiamondPanel.GetRegion(control)}");
        AssertRectEqual(toastBefore, VisualRect(toast, window), "toast");

        // Zoomed cells extend past the board area (and are clipped by the viewport).
        Assert.True(Cards(view).Any(c => !Inside(VisualRect(c, window), boardArea)), "zoomed cells should reach the board edge");

        // The overlay still sits centred over the whole window, unaffected by the board transform.
        Click(window, VisualRect(CardAt(view, Coord.Origin), window).Center);
        Assert.IsType<ZoomOverlay>(vm.Overlay);
        var overlay = VisualRect(Named<Border>(view, "OverlayPanel"), window);
        Assert.Equal(960, overlay.Center.X, 1.0);
        Assert.Equal(540, overlay.Center.Y, 1.0);
    }

    [AvaloniaTheory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    [InlineData(1080, 1920)]
    [InlineData(3840, 2160)]
    public void Board_ZoomAtWindowSizes_ClampsAndStaysInBoardArea(double width, double height)
    {
        var (window, view) = Show(Board(Started()), width, height);
        var viewport = Viewport(view);
        var layout = ExpectedLayout(width, height);
        var viewportRect = VisualRect(viewport, window);
        Assert.True(Inside(viewportRect, layout.Board) && Inside(layout.Board, viewportRect), $"viewport {viewportRect} vs board {layout.Board}");
        var origin = CardAt(view, Coord.Origin);
        var fit = VisualRect(origin, window);

        Wheel(window, viewportRect.Center, 50);

        Assert.Equal(BoardViewport.MaxZoom, viewport.Zoom, 3);
        var zoomed = VisualRect(origin, window);
        Assert.Equal(layout.CellWidth * BoardViewport.MaxZoom, zoomed.Width, 1.0);
        Assert.Equal(layout.CellHeight * BoardViewport.MaxZoom, zoomed.Height, 1.0);
        // The clamped grid still covers the board area: no card can be lost off-screen.
        var grid = Union(Cards(view).Select(c => VisualRect(c, window)).ToList());
        Assert.True(grid.X <= viewportRect.X + Eps && grid.Y <= viewportRect.Y + Eps
                    && grid.Right >= viewportRect.Right - Eps && grid.Bottom >= viewportRect.Bottom - Eps,
            $"grid {grid} does not cover viewport {viewportRect} at {width}x{height}");

        Key(window, Avalonia.Input.Key.R);
        Assert.Equal(BoardViewport.MinZoom, viewport.Zoom, 6);
        AssertRectEqual(fit, VisualRect(origin, window), "reset");
    }

    [AvaloniaFact]
    public void Board_ResizeWhileZoomed_ClampsView_NewBoardResets()
    {
        var (window, view) = Show(Board(Started()), 1920, 1080);
        var viewport = Viewport(view);
        Wheel(window, VisualRect(viewport, window).Center, 5);
        Drag(window, VisualRect(viewport, window).Center, new Vector(-300, -50));
        var zoom = viewport.Zoom;
        Assert.True(zoom > 1.5, $"zoom {zoom}");
        Assert.True(Math.Abs(viewport.Pan.X) > Eps, $"pan {viewport.Pan}");

        window.Width = 1280;
        window.Height = 720;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.Equal(new Size(1280, 720), window.ClientSize);
        Assert.Equal(zoom, viewport.Zoom, 6);
        var viewportRect = VisualRect(viewport, window);
        var boardArea = ExpectedLayout(1280, 720).Board;
        Assert.True(Inside(viewportRect, boardArea) && Inside(boardArea, viewportRect), $"viewport {viewportRect} vs board {boardArea}");
        var grid = Union(Cards(view).Select(c => VisualRect(c, window)).ToList());
        Assert.True(grid.X <= viewportRect.X + Eps && grid.Y <= viewportRect.Y + Eps
                    && grid.Right >= viewportRect.Right - Eps && grid.Bottom >= viewportRect.Bottom - Eps,
            $"grid {grid} does not cover viewport {viewportRect} after resize");

        // A new game/board starts fit to the current window.
        view.DataContext = Board(Started());
        window.UpdateLayout();
        Assert.Equal(BoardViewport.MinZoom, viewport.Zoom, 6);
        Assert.Equal(0, viewport.Pan.X, 6);
        Assert.Equal(0, viewport.Pan.Y, 6);
        var layout = ExpectedLayout(1280, 720);
        var expected = layout.Cells.Single(c => c.Cell == Coord.Origin);
        var origin = VisualRect(CardAt(view, Coord.Origin), window);
        Assert.Equal(expected.X, origin.X, 0.5);
        Assert.Equal(expected.Y, origin.Y, 0.5);
        Assert.Equal(expected.Width, origin.Width, 0.5);
        Assert.Equal(expected.Height, origin.Height, 0.5);
    }

    [AvaloniaFact]
    public void Board_PinchZoom_UsesCumulativeScale_AnchorsAndClamps()
    {
        var (window, view) = Show(Board(Started()), 1920, 1080);
        var viewport = Viewport(view);
        Assert.Single(viewport.GestureRecognizers);
        var board = VisualRect(viewport, window);
        var origin = new Point(board.Width * 0.55, board.Height * 0.45);

        viewport.RaiseEvent(new PinchEventArgs(1.5, origin));
        window.UpdateLayout();
        Assert.Equal(1.5, viewport.Zoom, 3);
        var card = CardAt(view, East);
        var at = new Point(board.X + origin.X, board.Y + origin.Y);
        var before = VisualRect(card, window);
        var relBefore = new Point((at.X - before.X) / before.Width, (at.Y - before.Y) / before.Height);

        // Scale is cumulative from the start of the pinch, not incremental.
        viewport.RaiseEvent(new PinchEventArgs(2.0, origin));
        window.UpdateLayout();
        Assert.Equal(2.0, viewport.Zoom, 3);
        var after = VisualRect(card, window);
        var relAfter = new Point((at.X - after.X) / after.Width, (at.Y - after.Y) / after.Height);
        Assert.Equal(relBefore.X, relAfter.X, 0.02);
        Assert.Equal(relBefore.Y, relAfter.Y, 0.02);

        viewport.RaiseEvent(new PinchEventArgs(100.0, origin));
        Assert.Equal(BoardViewport.MaxZoom, viewport.Zoom, 3);
        viewport.RaiseEvent(new PinchEndedEventArgs());
        viewport.RaiseEvent(new PinchEventArgs(0.01, origin));
        Assert.Equal(BoardViewport.MinZoom, viewport.Zoom, 3);
        Assert.Equal(0, viewport.Pan.X, 6);
        Assert.Equal(0, viewport.Pan.Y, 6);
    }

    [AvaloniaFact]
    public void Board_PinchTouch_TwoFingersZoomBoard()
    {
        var (window, view) = Show(Board(Started()), 1920, 1080);
        var viewport = Viewport(view);
        var centre = VisualRect(viewport, window).Center;
        using var first = window.TouchBegin(centre + new Vector(-50, 0));
        using var second = window.TouchBegin(centre + new Vector(50, 0));
        window.UpdateLayout();

        window.TouchMove(first, centre + new Vector(-100, 0));
        window.TouchMove(second, centre + new Vector(100, 0));
        window.UpdateLayout();

        Assert.True(viewport.Zoom > 1.5, $"zoom {viewport.Zoom}");
        window.TouchEnd(first, centre + new Vector(-100, 0));
        window.TouchEnd(second, centre + new Vector(100, 0));
        window.UpdateLayout();
        Assert.Null(((BoardViewModel)view.DataContext!).Overlay); // a pinch is not a tap
    }

    [AvaloniaFact]
    public void Board_NonCounterCard_NoCounterControlsInSidePanelOrZoom()
    {
        var vm = Board(Started(Plane("Plain") with { ScryfallId = "abc" }));
        var (window, view) = Show(vm);

        Assert.DoesNotContain(view.GetVisualDescendants().OfType<TextBlock>(),
            t => t.Name == "CounterLabel" && t.IsEffectivelyVisible);
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<Button>(),
            b => (b.Content as string is "+" or "−") && b.IsEffectivelyVisible);

        Click(window, Centre(CardAt(view, Coord.Origin), window));
        Assert.IsType<ZoomOverlay>(vm.Overlay);
        window.UpdateLayout();
        var overlay = view.GetVisualDescendants().OfType<OverlayView>().Single();
        Assert.DoesNotContain(overlay.GetVisualDescendants().OfType<Button>(),
            b => (b.Content as string is "+" or "−") && b.IsEffectivelyVisible);
        Assert.DoesNotContain(overlay.GetVisualDescendants().OfType<StackPanel>(),
            s => s.Name == "ZoomCounterRow" && s.IsEffectivelyVisible);
        Assert.Contains(overlay.GetVisualDescendants().OfType<Button>(),
            b => b.Content as string == "Card details" && b.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void Board_CounterCard_ShowsControlsInSidePanelAndZoom()
    {
        var vm = Board(Started(Plane("Scrolls", "scroll")));
        var (window, view) = Show(vm);

        var label = Named<TextBlock>(view, "CounterLabel");
        Assert.Equal("Scrolls · scroll", label.Inlines!.Text);
        Assert.Contains(view.GetVisualDescendants().OfType<Button>(),
            b => (b.Content as string is "+" or "−") && b.IsEffectivelyVisible);

        Click(window, Centre(CardAt(view, Coord.Origin), window));
        window.UpdateLayout();
        var overlay = view.GetVisualDescendants().OfType<OverlayView>().Single();
        Assert.Single(overlay.GetVisualDescendants().OfType<StackPanel>(),
            s => s.Name == "ZoomCounterRow" && s.IsEffectivelyVisible);
        var zoomButtons = overlay.GetVisualDescendants().OfType<Button>()
            .Where(b => (b.Content as string is "+" or "−") && b.IsEffectivelyVisible).ToList();
        Assert.Equal(2, zoomButtons.Count);
    }

    [AvaloniaFact]
    public void Board_MergedCell_MixedCards_OnlyCounterCardHasControls()
    {
        var merge = Phen("Merge", B("phenomenonMergePlanes"));
        var settings = new GameSettings { PhenomenonMode = PhenomenonMode.Classic, PhenomenonWalkChance = 100, PhenomenonHellrideChance = 0 };
        var game = TestGames.Create([.. Planes(5), Plane("A", "scroll"), Plane("B"), .. Planes(6, from: 7), merge], settings, start: true);
        var vm = Board(game, new FakeImages("t:A", "t:B"));
        vm.PlaneswalkCommand.Execute(null);
        vm.CellCommand.Execute(East);
        vm.ChooseCommand.Execute("continue");
        var (window, view) = Show(vm);

        var label = Assert.Single(view.GetVisualDescendants().OfType<TextBlock>(),
            t => t.Name == "CounterLabel" && t.IsEffectivelyVisible);
        Assert.Equal("A · scroll", label.Inlines!.Text);

        Click(window, Centre(CardAt(view, Coord.Origin), window));
        Assert.IsType<ZoomOverlay>(vm.Overlay);
        window.UpdateLayout();
        var overlay = view.GetVisualDescendants().OfType<OverlayView>().Single();
        Assert.Single(overlay.GetVisualDescendants().OfType<StackPanel>(),
            s => s.Name == "ZoomCounterRow" && s.IsEffectivelyVisible);
        var zoomButtons = overlay.GetVisualDescendants().OfType<Button>()
            .Where(b => (b.Content as string is "+" or "−") && b.IsEffectivelyVisible).ToList();
        Assert.Equal(2, zoomButtons.Count);
    }

    [AvaloniaFact]
    public void Board_ZoomOverlay_BlocksBoardShortcuts_EscapeCloses()
    {
        var game = Started(players: ["Ann", "Bob"]);
        var vm = Board(game);
        var (window, view) = Show(vm);
        var viewport = Viewport(view);
        Wheel(window, VisualRect(viewport, window).Center, 3);
        var zoom = viewport.Zoom;
        var pan = viewport.Pan;
        Assert.True(zoom > 1.3, $"zoom {zoom}");

        Key(window, Avalonia.Input.Key.C); // P0 has no automated chaos: opens the zoom overlay
        var overlay = Assert.IsType<ZoomOverlay>(vm.Overlay);
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        // Focused overlay buttons still take Space normally; move the focus away so Space tests the blocked shortcut.
        view.Focusable = true;
        Assert.True(view.Focus());

        var active = game.State.Turns!.Active;
        Key(window, Avalonia.Input.Key.C);
        Assert.Same(overlay, vm.Overlay);
        Key(window, Avalonia.Input.Key.N);
        Assert.Equal(active, game.State.Turns.Active);
        Key(window, Avalonia.Input.Key.Space);
        Assert.Null(game.State.Pending);
        Assert.Same(overlay, vm.Overlay);
        Key(window, Avalonia.Input.Key.Z, RawInputModifiers.Control);
        Assert.Equal(active, game.State.Turns.Active);
        Key(window, Avalonia.Input.Key.R);
        Assert.Equal(zoom, viewport.Zoom, 3);
        Assert.Equal(pan.X, viewport.Pan.X, 3);
        Assert.Equal(pan.Y, viewport.Pan.Y, 3);
        Key(window, Avalonia.Input.Key.L);
        Assert.False(vm.IsLogOpen);
        Key(window, Avalonia.Input.Key.M);
        Assert.Same(overlay, vm.Overlay);

        Key(window, Avalonia.Input.Key.Escape);
        Assert.Null(vm.Overlay);
    }

    [AvaloniaFact]
    public void Board_RShortcut_BlockedWhileModalOrConfirmOpen()
    {
        var game = Started();
        var vm = Board(game, initial: [new Reminder(Plane("P0"), "Read this first", true)]);
        var (window, view) = Show(vm);
        var viewport = Viewport(view);
        viewport.ZoomAt(new Point(400, 300), 3);
        window.UpdateLayout();
        var zoom = viewport.Zoom;
        var pan = viewport.Pan;
        Assert.True(zoom > 1.5 && (Math.Abs(pan.X) > 0.5 || Math.Abs(pan.Y) > 0.5), $"zoom {zoom} pan {pan}");

        Key(window, Avalonia.Input.Key.R);
        Assert.Equal(zoom, viewport.Zoom, 3);
        Assert.Equal(pan.X, viewport.Pan.X, 3);
        Assert.Equal(pan.Y, viewport.Pan.Y, 3);
        Assert.NotNull(vm.Modal);

        Key(window, Avalonia.Input.Key.Enter); // acknowledges the modal
        Assert.Null(vm.Modal);

        vm.MenuCommand.Execute(null);
        window.UpdateLayout();
        Assert.IsType<ConfirmOverlay>(vm.Overlay);
        Key(window, Avalonia.Input.Key.R);
        Assert.Equal(zoom, viewport.Zoom, 3);
        Assert.Equal(pan.X, viewport.Pan.X, 3);
        Assert.Equal(pan.Y, viewport.Pan.Y, 3);
        Assert.IsType<ConfirmOverlay>(vm.Overlay);

        Key(window, Avalonia.Input.Key.Escape);
        Assert.Null(vm.Overlay);
    }

    [AvaloniaFact]
    public void Board_Overlay_FocusesButton_AndKeepsFocusAcrossCounterRebuild()
    {
        var vm = Board(Started(Plane("P0", "scroll")));
        var (window, view) = Show(vm);

        vm.CellCommand.Execute(Coord.Origin);
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var overlay = view.GetVisualDescendants().OfType<OverlayView>().Single();
        Assert.Equal(KeyboardNavigationMode.Cycle, KeyboardNavigation.GetTabNavigation(overlay));
        var focused = Assert.IsType<Button>(window.FocusManager?.GetFocusedElement());
        Assert.Same(overlay, focused.FindAncestorOfType<OverlayView>());

        var plus = overlay.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "+");
        Assert.True(plus.Focus());
        Click(window, Centre(plus, window));
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        Assert.Equal(1, vm.ActiveCounters[0].Value);
        var rebuilt = view.GetVisualDescendants().OfType<OverlayView>().Single();
        var kept = Assert.IsType<Button>(window.FocusManager?.GetFocusedElement());
        Assert.Same(rebuilt, kept.FindAncestorOfType<OverlayView>());
        Assert.Equal("+", kept.Content as string);
    }

    [AvaloniaFact]
    public void Board_ZoomOverlay_CounterButton_KeyboardIncrements_AndKeepsFocus()
    {
        var vm = Board(Started(Plane("P0", "scroll")));
        var (window, view) = Show(vm);

        var card = CardAt(view, Coord.Origin);
        Assert.True(card.Focus(NavigationMethod.Tab));
        Key(window, Avalonia.Input.Key.Enter);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.IsType<ZoomOverlay>(vm.Overlay);

        var overlay = view.GetVisualDescendants().OfType<OverlayView>().Single();
        var plus = overlay.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "+");
        Assert.True(plus.Focus());
        Assert.True(plus.IsFocused);
        Key(window, Avalonia.Input.Key.Space);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        Assert.Equal(1, vm.ActiveCounters[0].Value);
        var rebuilt = view.GetVisualDescendants().OfType<OverlayView>().Single();
        var focused = Assert.IsType<Button>(window.FocusManager?.GetFocusedElement());
        Assert.Same(rebuilt, focused.FindAncestorOfType<OverlayView>());
        Assert.Equal("+", focused.Content as string);
    }

    [AvaloniaFact]
    public void Board_ArrowTargetOffScreen_PansTargetIntoView()
    {
        var game = Started();
        var vm = Board(game);
        var (window, view) = Show(vm, 1920, 1080);
        var viewport = Viewport(view);
        var viewportRect = VisualRect(viewport, window);
        Wheel(window, viewportRect.Center, 50);
        Assert.Equal(BoardViewport.MaxZoom, viewport.Zoom, 3);
        viewport.PanBy(new Vector(-10000, -10000));
        window.UpdateLayout();
        Assert.False(Inside(VisualRect(CardAt(view, East), window), viewportRect), "target should start off-screen");

        Key(window, Avalonia.Input.Key.Space);
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
        Key(window, Avalonia.Input.Key.Right);

        Assert.Equal(East, vm.KeyboardTarget);
        var targetRect = VisualRect(CardAt(view, East), window);
        Assert.True(Inside(targetRect, viewportRect), $"selected target {targetRect} outside viewport {viewportRect}");
    }

    [AvaloniaFact]
    public void Board_F11_RestoresPreviousWindowState()
    {
        var vm = Board(Started());
        var (window, _) = Show(vm);
        Assert.Equal(WindowState.Normal, window.WindowState);

        Key(window, Avalonia.Input.Key.F11);
        Assert.Equal(WindowState.FullScreen, window.WindowState);
        Key(window, Avalonia.Input.Key.F11);
        Assert.Equal(WindowState.Normal, window.WindowState);

        window.WindowState = WindowState.Maximized;
        Assert.Equal(WindowState.Maximized, window.WindowState);
        Key(window, Avalonia.Input.Key.F11);
        Assert.Equal(WindowState.FullScreen, window.WindowState);
        Key(window, Avalonia.Input.Key.F11);
        Assert.Equal(WindowState.Maximized, window.WindowState);
    }

    [AvaloniaFact]
    public void Board_DragNearViewportEdge_ContinuesIntoRightPanel()
    {
        var vm = Board(Started());
        var (window, view) = Show(vm, 1920, 1080);
        var viewport = Viewport(view);
        var rect = VisualRect(viewport, window);
        Wheel(window, rect.Center, 50);
        Assert.Equal(BoardViewport.MaxZoom, viewport.Zoom, 3);
        var before = viewport.Pan;

        var from = new Point(rect.Right - 3, rect.Center.Y);
        var to = new Point(rect.Right + 80, rect.Center.Y + 20);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        window.MouseUp(to, MouseButton.Left);
        window.UpdateLayout();

        Assert.True(Math.Abs(viewport.Pan.X - before.X) > Eps || Math.Abs(viewport.Pan.Y - before.Y) > Eps,
            $"drag across the board edge did not pan: {before} -> {viewport.Pan}");
        Assert.Null(vm.Overlay);
        Assert.False(vm.IsChoosingWalkTarget);
    }

    [AvaloniaFact]
    public void Board_Keyboard_LTogglesLog_AndMOpensMenu()
    {
        var vm = Board(Started(players: ["Ann", "Bob"]));
        var (window, _) = Show(vm);
        Assert.False(vm.IsLogOpen);

        Key(window, Avalonia.Input.Key.L);
        Assert.True(vm.IsLogOpen);
        Key(window, Avalonia.Input.Key.L);
        Assert.False(vm.IsLogOpen);

        Key(window, Avalonia.Input.Key.M);
        Assert.IsType<ConfirmOverlay>(vm.Overlay);
        Assert.Equal(BoardViewModel.LeaveQuestion, vm.Overlay.Title);
        Key(window, Avalonia.Input.Key.Escape);
        Assert.Null(vm.Overlay);
    }

    [AvaloniaFact]
    public void Board_Modal_TabCyclesOnlyInModal_AndDisablesBoardContent()
    {
        var vm = Board(Started(), initial: [new Reminder(Plane("P0"), "Read this first", true)]);
        var (window, view) = Show(vm);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var modal = Named<Border>(view, "ModalLayer");
        var ok = Named<Button>(view, "ModalOkButton");
        Assert.True(modal.IsEffectivelyVisible);
        Assert.Equal(KeyboardNavigationMode.Cycle, KeyboardNavigation.GetTabNavigation(modal));
        Assert.False(Named<Panel>(view, "BoardContent").IsEffectivelyEnabled);
        Assert.True(ok.IsFocused, $"focused: {window.FocusManager?.GetFocusedElement()}");

        for (var i = 0; i < 4; i++)
        {
            Key(window, Avalonia.Input.Key.Tab);
            Assert.Same(ok, window.FocusManager?.GetFocusedElement());
        }
        window.KeyPress(Avalonia.Input.Key.Tab, RawInputModifiers.Shift, PhysicalKey.None, null);
        window.KeyRelease(Avalonia.Input.Key.Tab, RawInputModifiers.Shift, PhysicalKey.None, null);
        window.UpdateLayout();
        Assert.Same(ok, window.FocusManager?.GetFocusedElement());
    }

    [AvaloniaFact]
    public void Board_Modal_QueuedReplacement_RefocusesOkButton()
    {
        var vm = Board(Started(), initial:
        [
            new Reminder(Plane("P0"), "First", true),
            new Reminder(Plane("P0"), "Second", true),
        ]);
        var (window, view) = Show(vm);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var ok = Named<Button>(view, "ModalOkButton");
        Assert.Equal("First", vm.Modal?.Text);
        Assert.True(ok.IsFocused);

        Assert.True(view.Focus());
        Assert.Same(view, window.FocusManager?.GetFocusedElement());
        vm.AcknowledgeModalCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        Assert.Equal("Second", vm.Modal?.Text);
        Assert.True(ok.IsFocused);
    }

    [AvaloniaFact]
    public void Board_Modal_HeldSpaceRepeat_DoesNotPopNextModal()
    {
        var vm = Board(Started(), initial:
        [
            new Reminder(Plane("P0"), "First", true),
            new Reminder(Plane("P0"), "Second", true),
        ]);
        var (window, view) = Show(vm);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.Equal("First", vm.Modal?.Text);

        // Press and hold Space: the first key-down acknowledges First, the OS repeats arrive without a key-up.
        window.KeyPress(Avalonia.Input.Key.Space, RawInputModifiers.None, PhysicalKey.None, null);
        window.UpdateLayout();
        Assert.Equal("Second", vm.Modal?.Text);

        _clock.Advance(TimeSpan.FromSeconds(1)); // past the double-click guard: only key-repeat tracking can stop it
        window.KeyPress(Avalonia.Input.Key.Space, RawInputModifiers.None, PhysicalKey.None, null);
        window.KeyPress(Avalonia.Input.Key.Space, RawInputModifiers.None, PhysicalKey.None, null);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.Equal("Second", vm.Modal?.Text);
        Assert.NotNull(vm.Modal);

        window.KeyRelease(Avalonia.Input.Key.Space, RawInputModifiers.None, PhysicalKey.None, null);
        window.UpdateLayout();
        Assert.Equal("Second", vm.Modal?.Text);

        _clock.Advance(TimeSpan.FromSeconds(1));
        Key(window, Avalonia.Input.Key.Space);
        Assert.Null(vm.Modal);
    }

    [AvaloniaFact]
    public void Board_HeldActionKey_DoesNotRepeatTheAction()
    {
        var game = Started(players: ["Ann", "Bob", "Cy"]);
        var vm = Board(game);
        var (window, _) = Show(vm);

        // Press and hold N: the OS repeats key-downs without a key-up; only the first may advance the turn.
        for (var i = 0; i < 4; i++) window.KeyPress(Avalonia.Input.Key.N, RawInputModifiers.None, PhysicalKey.None, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Bob", game.State.Turns!.Active);
        window.KeyRelease(Avalonia.Input.Key.N, RawInputModifiers.None, PhysicalKey.None, null);

        Key(window, Avalonia.Input.Key.N); // a fresh press works again
        Assert.Equal("Cy", game.State.Turns!.Active);

        for (var i = 0; i < 3; i++) window.KeyPress(Avalonia.Input.Key.L, RawInputModifiers.None, PhysicalKey.None, null);
        Assert.True(vm.IsLogOpen);
        window.KeyRelease(Avalonia.Input.Key.L, RawInputModifiers.None, PhysicalKey.None, null);
    }

    [AvaloniaFact]
    public void Board_Keyboard_EnterOnTabFocusedWalkTarget_Walks()
    {
        var game = Started();
        var vm = Board(game);
        var (window, view) = Show(vm);

        Key(window, Avalonia.Input.Key.Space);
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
        Assert.Null(vm.KeyboardTarget); // no arrow key used
        Assert.True(CardAt(view, East).Focus(NavigationMethod.Tab));
        Key(window, Avalonia.Input.Key.Enter);
        Assert.Null(game.State.Pending);
        Assert.Equal("P3", game.State.Active.Single().Name);
    }

    [AvaloniaFact]
    public void Board_Overlay_DisablesTheBoardBehindIt_AndClosingRestoresFocus()
    {
        var game = Started(players: ["Ann", "Bob"]);
        var vm = Board(game);
        var (window, view) = Show(vm);
        var diamond = Named<DiamondPanel>(view, "Diamond");
        Assert.True(diamond.IsEffectivelyEnabled);

        Key(window, Avalonia.Input.Key.C); // P0 has no automated chaos: the zoom overlay opens
        Assert.IsType<ZoomOverlay>(vm.Overlay);
        window.UpdateLayout();
        Assert.False(diamond.IsEffectivelyEnabled);
        Assert.False(Named<Button>(view, "NextTurnButton").IsEffectivelyEnabled);
        Assert.True(Named<Panel>(view, "BoardContent").IsEffectivelyEnabled); // the overlay itself stays usable

        Key(window, Avalonia.Input.Key.Escape);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.Null(vm.Overlay);
        Assert.True(diamond.IsEffectivelyEnabled);
        Assert.NotNull(window.FocusManager?.GetFocusedElement());
        Key(window, Avalonia.Input.Key.N);
        Assert.Equal("Bob", game.State.Turns!.Active);
    }

    [AvaloniaFact]
    public void Board_Keyboard_PlusMinusZoom_ArrowsPanWhileZoomed_EscClosesTheLog()
    {
        var game = Started();
        var vm = Board(game);
        var (window, view) = Show(vm);
        var viewport = Named<BoardViewport>(view, "BoardViewport");

        var fit = viewport.Pan;
        Key(window, Avalonia.Input.Key.Left); // not zoomed in: nothing to pan
        Assert.Equal(fit, viewport.Pan);

        Key(window, Avalonia.Input.Key.OemPlus);
        Key(window, Avalonia.Input.Key.Add);
        Assert.Equal(1.25 * 1.25, viewport.Zoom, 6);
        var centred = viewport.Pan;
        Key(window, Avalonia.Input.Key.Left);
        Assert.True(viewport.Pan.X > centred.X, $"pan {viewport.Pan} should move right of {centred}");
        Key(window, Avalonia.Input.Key.Down);
        Assert.True(viewport.Pan.Y < centred.Y);

        Key(window, Avalonia.Input.Key.OemMinus);
        Key(window, Avalonia.Input.Key.Subtract);
        Key(window, Avalonia.Input.Key.OemMinus); // clamped at fit-to-window
        Assert.Equal(BoardViewport.MinZoom, viewport.Zoom);
        Assert.Null(game.State.Pending); // none of this touched the game

        Key(window, Avalonia.Input.Key.L);
        Assert.True(vm.IsLogOpen);
        Key(window, Avalonia.Input.Key.Escape);
        Assert.False(vm.IsLogOpen);
    }

    [AvaloniaFact]
    public void Board_SmallWindow_TouchTargetsKeepTheFloor()
    {
        var (_, view) = Show(Board(Started()), 1024, 600);
        var planeswalk = Named<Button>(view, "PlaneswalkButton");
        Assert.True(planeswalk.Bounds.Height >= BoardView.MinTouchTarget, $"height {planeswalk.Bounds.Height}");
    }

    [AvaloniaFact]
    public void Board_TrackerPlayerButtons_AreNamedAfterThePlayer()
    {
        var (_, view) = Show(Board(Started(players: ["Ann", "Bob"])));
        var names = view.GetVisualDescendants().OfType<Button>()
            .Where(b => b.DataContext is TrackerPlayer)
            .Select(b => AutomationProperties.GetName(b)).ToList();
        Assert.Equal(["Ann", "Bob"], names);
    }

    [AvaloniaFact]
    public void Board_Modal_DismissalRestoresOverlayDefaultOrBoardFocus()
    {
        // Modal over the bare board: focus returns to the board itself.
        var vmBoard = Board(Started(), initial: [new Reminder(Plane("P0"), "Notice", true)]);
        var (w1, v1) = Show(vmBoard);
        Dispatcher.UIThread.RunJobs();
        w1.UpdateLayout();
        Assert.True(Named<Button>(v1, "ModalOkButton").IsFocused);
        Key(w1, Avalonia.Input.Key.Enter);
        Dispatcher.UIThread.RunJobs();
        w1.UpdateLayout();
        Assert.Null(vmBoard.Modal);
        Assert.True(v1.IsFocused);
        Assert.True(Named<Panel>(v1, "BoardContent").IsEffectivelyEnabled);

        // Modal over a zoom overlay: focus goes to the overlay's safe Close button, not a counter/minus button.
        var card = Plane("P0", "scroll");
        var vmOverlay = Board(Started(card), initial: [new ChaosRolled(card, false), new Reminder(card, "Wait", true)]);
        var (w2, v2) = Show(vmOverlay);
        Dispatcher.UIThread.RunJobs();
        w2.UpdateLayout();
        Assert.NotNull(vmOverlay.Modal);
        Assert.IsType<ZoomOverlay>(vmOverlay.Overlay);
        Assert.True(Named<Button>(v2, "ModalOkButton").IsFocused);
        Key(w2, Avalonia.Input.Key.Enter);
        Dispatcher.UIThread.RunJobs();
        w2.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Assert.Null(vmOverlay.Modal);
        var overlay = v2.GetVisualDescendants().OfType<OverlayView>().Single();
        var focused = Assert.IsType<Button>(w2.FocusManager?.GetFocusedElement());
        Assert.Same(overlay, focused.FindAncestorOfType<OverlayView>());
        Assert.Equal("Close", focused.Content as string);
    }

    [AvaloniaFact]
    public void Board_ModalText_AndOverlayTitle_UseBodyFont()
    {
        var titleFont = Token<Avalonia.Media.FontFamily>("TitleFont");
        var vm = Board(Started(), initial: [new Reminder(Plane("P0"), "Read this first", true)]);
        var (window, view) = Show(vm);
        window.UpdateLayout();
        var modalText = Named<TextBlock>(view, "ModalText");
        Assert.NotEqual(titleFont, modalText.FontFamily);
        Assert.Contains("gold", modalText.Classes);
        Assert.Equal(Avalonia.Media.FontWeight.SemiBold, modalText.FontWeight);

        vm.AcknowledgeModalCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        vm.CellCommand.Execute(Coord.Origin);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var overlayTitle = Named<TextBlock>(view, "OverlayTitle");
        Assert.NotEqual(titleFont, overlayTitle.FontFamily);
        Assert.Contains("gold", overlayTitle.Classes);
        Assert.Equal(Avalonia.Media.FontWeight.SemiBold, overlayTitle.FontWeight);
    }

    [AvaloniaFact]
    public void Board_Overlay_SafeDefaultFocus_ConfirmStay_ZoomClose()
    {
        var vm = Board(Started(Plane("P0", "scroll") with { ScryfallId = "abc" }));
        var (window, view) = Show(vm);

        vm.MenuCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.IsType<ConfirmOverlay>(vm.Overlay);
        var overlay = view.GetVisualDescendants().OfType<OverlayView>().Single();
        var stay = Assert.IsType<Button>(window.FocusManager?.GetFocusedElement());
        Assert.Same(overlay, stay.FindAncestorOfType<OverlayView>());
        Assert.Equal("Stay", stay.Content as string);

        Key(window, Avalonia.Input.Key.Escape);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.Null(vm.Overlay);

        vm.CellCommand.Execute(Coord.Origin);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.IsType<ZoomOverlay>(vm.Overlay);
        overlay = view.GetVisualDescendants().OfType<OverlayView>().Single();
        var focused = Assert.IsType<Button>(window.FocusManager?.GetFocusedElement());
        Assert.Same(overlay, focused.FindAncestorOfType<OverlayView>());
        Assert.Equal("Close", focused.Content as string);
        Assert.Contains(overlay.GetVisualDescendants().OfType<Button>(), b => b.Content as string == "+" && b.Focusable);
    }

    [AvaloniaFact]
    public void Board_Overlay_MergedCounterFocus_StaysOnSecondCardAcrossCounterAndImageRebuild()
    {
        var aCard = Plane("A", "scroll");
        var bCard = Plane("B", "scroll");
        var merge = Phen("Merge", B("phenomenonMergePlanes"));
        var settings = new GameSettings { PhenomenonMode = PhenomenonMode.Classic, PhenomenonWalkChance = 100, PhenomenonHellrideChance = 0 };
        var game = TestGames.Create([.. Planes(5), aCard, bCard, .. Planes(6, from: 7), merge], settings, start: true);
        var images = new FakeImages("t:A", "t:B");
        var vm = Board(game, images);
        vm.PlaneswalkCommand.Execute(null);
        vm.CellCommand.Execute(East);
        vm.ChooseCommand.Execute("continue");
        var (window, view) = Show(vm);
        Click(window, Centre(CardAt(view, Coord.Origin), window));
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.IsType<ZoomOverlay>(vm.Overlay);

        var overlay = view.GetVisualDescendants().OfType<OverlayView>().Single();
        var plusButtons = overlay.GetVisualDescendants().OfType<Button>()
            .Where(b => b.Content as string == "+" && b.DataContext is ZoomCard).ToList();
        Assert.Equal(2, plusButtons.Count);
        var second = plusButtons.Single(b => ((ZoomCard)b.DataContext!).Card.Id == bCard.Id);
        Assert.True(second.Focus());
        Dispatcher.UIThread.RunJobs();
        Assert.True(second.IsFocused);

        Key(window, Avalonia.Input.Key.Space);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.Equal(1, vm.ActiveCounters.Single(c => c.Name == "B").Value);
        Assert.Equal(0, vm.ActiveCounters.Single(c => c.Name == "A").Value);
        var rebuilt = view.GetVisualDescendants().OfType<OverlayView>().Single();
        var focused = Assert.IsType<Button>(window.FocusManager?.GetFocusedElement());
        Assert.Same(rebuilt, focused.FindAncestorOfType<OverlayView>());
        Assert.Equal("+", focused.Content as string);
        Assert.Equal(bCard.Id, ((ZoomCard)focused.DataContext!).Card.Id);

        images.RaiseImageChanged(bCard.Id);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        rebuilt = view.GetVisualDescendants().OfType<OverlayView>().Single();
        focused = Assert.IsType<Button>(window.FocusManager?.GetFocusedElement());
        Assert.Same(rebuilt, focused.FindAncestorOfType<OverlayView>());
        Assert.Equal("+", focused.Content as string);
        Assert.Equal(bCard.Id, ((ZoomCard)focused.DataContext!).Card.Id);
        Assert.Equal(1, vm.ActiveCounters.Single(c => c.Name == "B").Value);
    }

    [AvaloniaFact]
    public void Board_Overlay_MergedCardDetailsFocus_StaysOnSameCard()
    {
        var aCard = Plane("A") with { ScryfallId = "id-a" };
        var bCard = Plane("B") with { ScryfallId = "id-b" };
        var merge = Phen("Merge", B("phenomenonMergePlanes"));
        var settings = new GameSettings { PhenomenonMode = PhenomenonMode.Classic, PhenomenonWalkChance = 100, PhenomenonHellrideChance = 0 };
        var game = TestGames.Create([.. Planes(5), aCard, bCard, .. Planes(6, from: 7), merge], settings, start: true);
        var images = new FakeImages("t:A", "t:B");
        var vm = Board(game, images);
        vm.PlaneswalkCommand.Execute(null);
        vm.CellCommand.Execute(East);
        vm.ChooseCommand.Execute("continue");
        var (window, view) = Show(vm);
        Click(window, Centre(CardAt(view, Coord.Origin), window));
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.IsType<ZoomOverlay>(vm.Overlay);

        var overlay = view.GetVisualDescendants().OfType<OverlayView>().Single();
        var details = overlay.GetVisualDescendants().OfType<Button>()
            .Where(b => b.Content as string == "Card details" && b.DataContext is ZoomCard).ToList();
        Assert.Equal(2, details.Count);
        var second = details.Single(b => ((ZoomCard)b.DataContext!).Card.Id == bCard.Id);
        Assert.True(second.Focus());
        Dispatcher.UIThread.RunJobs();
        Assert.True(second.IsFocused);

        images.RaiseImageChanged(bCard.Id);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var focused = Assert.IsType<Button>(window.FocusManager?.GetFocusedElement());
        Assert.Equal("Card details", focused.Content as string);
        Assert.Equal(bCard.Id, ((ZoomCard)focused.DataContext!).Card.Id);
    }

    [AvaloniaFact]
    public void PlaneswalkSymbol_FollowsTheState_NotTheLabelText()
    {
        var vm = Board(Started());
        var (window, view) = Show(vm);
        var button = Named<Button>(view, "PlaneswalkButton");

        vm.PlaneswalkLabel = "Cancel"; // as a translation might read while nothing is being chosen
        window.UpdateLayout();

        Assert.True(button.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single().IsVisible);
    }

    [AvaloniaTheory]
    [InlineData("stay")]
    [InlineData("close")]
    public void Overlay_DefaultButton_IsChosenById_NotByLabel(string expected)
    {
        var vm = Board(Started());
        var (window, view) = Show(vm);
        vm.Overlay = expected == "stay"
            ? new ConfirmOverlay("?", [new OverlayButton("leave", "x", vm.UndoCommand), new OverlayButton("stay", "y", vm.ToggleLogCommand)])
            : new ZoomOverlay("?", [], [new OverlayButton("other", "x", vm.ToggleLogCommand), new OverlayButton("close", "y", vm.ToggleLogCommand)]);
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var overlay = view.GetVisualDescendants().OfType<OverlayView>().Single();
        overlay.FocusDefault();
        Dispatcher.UIThread.RunJobs();

        var focused = Assert.IsType<Button>(window.FocusManager?.GetFocusedElement());
        Assert.Equal(expected, ((OverlayButton)focused.DataContext!).Id);
    }

    [AvaloniaTheory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    [InlineData(800, 600)]
    [InlineData(1080, 1920)]
    public void Board_Overlay_AllCardCountsFitWithoutHorizontalScroll(double width, double height)
    {
        var vm = Board(Started());
        var (window, view) = Show(vm, width, height);
        for (var count = 1; count <= 8; count++)
        {
            var cards = Enumerable.Range(0, count)
                .Select(i => new OverlayCard(Plane($"Card {i}"), $"img:{i}")).ToList();
            vm.Overlay = new PickOverlay("Choose the plane to put on top of the planar deck", cards,
                [new OverlayButton("undo", "Undo", vm.UndoCommand)]);
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var overlay = view.GetVisualDescendants().OfType<OverlayView>().Single();
            var scroll = Assert.IsType<ScrollViewer>(overlay.GetVisualDescendants().OfType<ScrollViewer>().First());
            var cardWidths = string.Join(",", overlay.GetVisualDescendants().OfType<Button>()
                .Where(b => b.Classes.Contains("card")).Select(b => b.Bounds.Width.ToString("F2")));
            var title = Named<TextBlock>(overlay, "OverlayTitle");
            var overlayPanel = Named<Border>(overlay, "OverlayPanel");
            Assert.True(scroll.Extent.Width <= scroll.Viewport.Width + Eps,
                $"{width}x{height}, {count} cards: extent {scroll.Extent.Width} > viewport {scroll.Viewport.Width}; "
                + $"cardW {overlay.CardWidth:F2}, buttons [{cardWidths}], panel {overlayPanel.Bounds.Width:F2}, "
                + $"title {title.Bounds.Width:F2}/{title.DesiredSize.Width:F2} max {title.MaxWidth:F2}");
            Assert.True(overlay.CardWidth > 0, $"{count} cards: card width {overlay.CardWidth}");
            var panel = Named<Border>(view, "OverlayPanel");
            var rect = BoundsIn(panel, window);
            Assert.True(Inside(rect, new Rect(0, 0, width, height)), $"panel {rect} outside {width}x{height}");
        }
    }

    [AvaloniaFact]
    public void Board_PinchZoom_ShiftedOrigin_PansWithFingers()
    {
        var (window, view) = Show(Board(Started()), 1920, 1080);
        var viewport = Viewport(view);
        var board = VisualRect(viewport, window);
        var origin = new Point(board.Width * 0.5, board.Height * 0.5);
        viewport.RaiseEvent(new PinchEventArgs(2.0, origin));
        window.UpdateLayout();
        Assert.Equal(2.0, viewport.Zoom, 3);
        var beforePan = viewport.Pan;
        var card = CardAt(view, Coord.Origin);
        var before = VisualRect(card, window);

        var shift = new Vector(30, -20);
        viewport.RaiseEvent(new PinchEventArgs(2.0, origin + shift));
        window.UpdateLayout();

        Assert.Equal(2.0, viewport.Zoom, 3);
        Assert.Equal(beforePan.X + shift.X, viewport.Pan.X, 1.0);
        Assert.Equal(beforePan.Y + shift.Y, viewport.Pan.Y, 1.0);
        var after = VisualRect(card, window);
        Assert.Equal(before.X + shift.X, after.X, 1.0);
        Assert.Equal(before.Y + shift.Y, after.Y, 1.0);
        viewport.RaiseEvent(new PinchEndedEventArgs());
    }

    private static VoidBackdrop Backdrop(BoardView view) => view.GetVisualDescendants().OfType<VoidBackdrop>().Single();

    private static void AssertShift(Vector expected, VoidBackdrop backdrop)
    {
        Assert.Equal(expected.X, backdrop.Shift.X, 1e-6);
        Assert.Equal(expected.Y, backdrop.Shift.Y, 1e-6);
    }

    private static void Walk(BoardViewModel vm, Coord to)
    {
        vm.PlaneswalkCommand.Execute(null);
        vm.CellCommand.Execute(to);
    }

    /// <summary>The screen distance between neighbouring cells at zoom 1.</summary>
    private static Vector Pitch(double width, double height)
    {
        var layout = ExpectedLayout(width, height);
        CellRect At(int x, int y) => layout.Cells.Single(c => c.Cell == new Coord(x, y));
        return new Vector(At(1, 0).X - At(0, 0).X, At(0, 0).Y - At(0, 1).Y);
    }

    [AvaloniaFact]
    public void Viewport_SkyShift_StaysWhenZoomingAboutTheCentre_AndFollowsADrag()
    {
        var (window, view) = Show(Board(Started()));
        var viewport = Viewport(view);
        var changes = 0;
        viewport.ViewChanged += () => changes++;

        viewport.ZoomAt(new Point(viewport.Bounds.Width / 2, viewport.Bounds.Height / 2), 2);
        Assert.Equal(2, viewport.Zoom, 1e-9);
        Assert.Equal(1, changes);
        Assert.Equal(0, viewport.SkyShift.X, 1e-9);
        Assert.Equal(0, viewport.SkyShift.Y, 1e-9);
        AssertShift(default, Backdrop(view));

        var pan = viewport.Pan;
        Drag(window, VisualRect(viewport, window).Center, new Vector(60, -35));
        var moved = viewport.Pan - pan;
        Assert.NotEqual(default, moved);
        Assert.Equal(moved.X, viewport.SkyShift.X, 1e-9);
        Assert.Equal(moved.Y, viewport.SkyShift.Y, 1e-9);
        AssertShift(moved, Backdrop(view)); // the sky follows
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    public void Board_Planeswalk_GlidesTheSkyAsTheCardsMove(int x, int y)
    {
        var vm = Board(Started());
        var (window, view) = Show(vm);
        var backdrop = Backdrop(view);
        var pitch = Pitch(1920, 1080);

        Walk(vm, new Coord(x, y));
        Assert.True(backdrop.IsGliding);
        backdrop.AdvanceGlide(TimeSpan.FromSeconds(1));
        AssertShift(new Vector(-x * pitch.X, y * pitch.Y), backdrop);

        vm.UndoCommand.Execute(null); // undo does not glide back
        Assert.False(backdrop.IsGliding);
        AssertShift(new Vector(-x * pitch.X, y * pitch.Y), backdrop);
        window.Close();
    }

    [AvaloniaFact]
    public void Board_MovingStarsOff_NeitherPanNorWalkMovesTheSky_ButEachGameHasANewOne()
    {
        BoardViewModel Still() => new(Started(), new FakeImages(), _clock, _links, () => { }, movingStars: false);
        var vm = Still();
        var (window, view) = Show(vm);
        var backdrop = Backdrop(view);
        var viewport = Viewport(view);

        viewport.ZoomAt(new Point(100, 100), 2);
        viewport.PanBy(new Vector(-40, -30));
        Assert.NotEqual(0, viewport.SkyShift.X, 1.0);
        Walk(vm, East);
        Assert.Equal(default, backdrop.Shift);
        Assert.False(backdrop.IsGliding);
        Assert.False(backdrop.IsFrameRequested);

        var sky = backdrop.Sky;
        view.DataContext = Still();
        Assert.NotEqual(sky.Layers[0].Stars, backdrop.Sky.Layers[0].Stars);
        Assert.Equal(default, backdrop.Shift);
        window.Close();
    }

    [AvaloniaFact]
    public void Board_SwitchedFromMovingToStillStars_NoLongerMovesTheSky()
    {
        var moving = Board(Started());
        var (window, view) = Show(moving);
        var backdrop = Backdrop(view);
        var viewport = Viewport(view);
        viewport.ZoomAt(new Point(100, 100), 2);
        Assert.NotEqual(default, backdrop.Shift);

        var still = new BoardViewModel(Started(), new FakeImages(), _clock, _links, () => { }, movingStars: false);
        view.DataContext = still;
        Assert.Equal(default, backdrop.Shift);

        viewport.ZoomAt(new Point(100, 100), 2);
        viewport.PanBy(new Vector(-40, -30));
        Assert.NotEqual(0, viewport.SkyShift.X, 1.0);
        Assert.Equal(default, backdrop.Shift);
        Walk(still, East);
        Walk(moving, East);
        Assert.False(backdrop.IsGliding);
        Assert.Equal(default, backdrop.Shift);
        window.Close();
    }

    [AvaloniaFact]
    public void Board_NewGame_HasANewUnmovedSky_AndIgnoresTheOldGame()
    {
        var old = Board(Started());
        var (window, view) = Show(old);
        var backdrop = Backdrop(view);
        Viewport(view).ZoomAt(new Point(100, 100), 2);
        Walk(old, East);
        backdrop.AdvanceGlide(TimeSpan.FromMilliseconds(200));
        Assert.True(Math.Abs(backdrop.Shift.X) > 1);
        var sky = backdrop.Sky;

        var next = Board(Started());
        view.DataContext = next;
        Assert.NotEqual(sky.Layers[0].Stars, backdrop.Sky.Layers[0].Stars);
        AssertShift(default, backdrop);
        Assert.False(backdrop.IsGliding);

        Walk(old, East);
        Assert.False(backdrop.IsGliding);
        Walk(next, East);
        backdrop.AdvanceGlide(TimeSpan.FromSeconds(1));
        AssertShift(new Vector(-Pitch(1920, 1080).X, 0), backdrop); // one step, not two
        window.Close();
    }

    [AvaloniaFact]
    public void Board_Detached_NoLongerMovesTheSky_AndFollowsAgainWhenAttached()
    {
        var vm = Board(Started());
        var (window, view) = Show(vm);
        var backdrop = Backdrop(view);
        var viewport = Viewport(view);

        window.Content = null;
        Walk(vm, East);
        viewport.ZoomAt(new Point(100, 100), 2);
        AssertShift(default, backdrop);
        Assert.False(backdrop.IsGliding);

        window.Content = view;
        window.UpdateLayout();
        AssertShift(viewport.SkyShift, backdrop);
        Assert.NotEqual(0, backdrop.Shift.X, 1.0);
        viewport.ResetView();
        Walk(vm, East);
        backdrop.AdvanceGlide(TimeSpan.FromSeconds(1));
        AssertShift(new Vector(-Pitch(1920, 1080).X, 0), backdrop); // one subscription, not two
        window.Close();
    }

    private BoardViewModel TwinklingBoard(IReadOnlyList<GameEvent>? initial = null, bool twinklingStars = true) =>
        new(Started(), new FakeImages(), _clock, _links, () => { }, initial, twinklingStars: twinklingStars);

    [AvaloniaFact]
    public void Board_StarsTwinkle_OnlyWithTheSettingOn()
    {
        var (window, view) = Show(TwinklingBoard(twinklingStars: false));
        var backdrop = Backdrop(view);
        Assert.False(backdrop.IsTwinkleTimerRunning);
        view.DataContext = TwinklingBoard();
        Assert.True(backdrop.IsTwinkleTimerRunning);
        view.DataContext = TwinklingBoard(twinklingStars: false);
        Assert.False(backdrop.IsTwinkleTimerRunning);
        view.DataContext = TwinklingBoard();
        view.DataContext = null;
        Assert.False(backdrop.IsTwinkleTimerRunning);
        window.Close();
    }

    [AvaloniaFact]
    public void Board_Twinkling_PausesForAModal()
    {
        var vm = TwinklingBoard([new Reminder(Plane("P0"), "Notice", true)]);
        var (window, view) = Show(vm);
        var backdrop = Backdrop(view);
        Assert.NotNull(vm.Modal);
        Assert.False(backdrop.IsTwinkleTimerRunning);
        vm.AcknowledgeModalCommand.Execute(null);
        Assert.Null(vm.Modal);
        Assert.True(backdrop.IsTwinkleTimerRunning);
        window.Close();
    }

    [AvaloniaFact]
    public void Board_Twinkling_PausesForAnOverlay_AndKeepsItsLitStars()
    {
        var vm = TwinklingBoard();
        var (window, view) = Show(vm);
        var backdrop = Backdrop(view);
        backdrop.NewSky(new Random(1)); // some skies have no lit star at the moment looked at
        for (var i = 0; i < 300; i++) backdrop.Twinkles.Advance(TimeSpan.FromSeconds(1.0 / 15));
        var lit = backdrop.Twinkles.Lit.ToList();
        Assert.NotEmpty(lit);

        vm.CellCommand.Execute(Coord.Origin); // zoom
        Assert.NotNull(vm.Overlay);
        Assert.False(backdrop.IsTwinkleTimerRunning);
        vm.EscapeCommand.Execute(null);
        Assert.Null(vm.Overlay);
        Assert.True(backdrop.IsTwinkleTimerRunning);
        Assert.Equal(lit, backdrop.Twinkles.Lit);
        window.Close();
    }

    [AvaloniaFact]
    public void Board_Twinkling_PausesWhileMinimised_ButNotWithoutFocus()
    {
        var (window, view) = Show(TwinklingBoard());
        var backdrop = Backdrop(view);
        window.WindowState = WindowState.Minimized;
        Assert.False(backdrop.IsTwinkleTimerRunning);
        window.WindowState = WindowState.Maximized;
        Assert.True(backdrop.IsTwinkleTimerRunning);

        var other = new Window();
        other.Show();
        other.Activate();
        Assert.False(window.IsActive);
        Assert.True(backdrop.IsTwinkleTimerRunning);
        other.Close();
        window.Close();
    }

    [AvaloniaFact]
    public void Board_Twinkling_StopsOnDetach_AndStartsAgain()
    {
        var vm = TwinklingBoard();
        var (window, view) = Show(vm);
        var backdrop = Backdrop(view);
        window.Content = null;
        Assert.False(backdrop.IsTwinkleTimerRunning);
        vm.CellCommand.Execute(Coord.Origin);
        vm.EscapeCommand.Execute(null);
        Assert.False(backdrop.IsTwinkleTimerRunning);
        window.Content = view;
        window.UpdateLayout();
        Assert.True(backdrop.IsTwinkleTimerRunning);
        window.Close();
        Assert.False(backdrop.IsTwinkleTimerRunning);
    }

    [AvaloniaFact]
    public void MainWindow_ErrorCard_PausesTheTwinkling_AndLeavingTheGameReleasesTheBoard()
    {
        var main = new MainWindowViewModel(_clock, _links, (_, _) => new FakeImages());
        var vm = TwinklingBoard();
        main.Current = vm;
        var window = new MainWindow { DataContext = main, Width = 1280, Height = 800 };
        window.Show();
        window.UpdateLayout();
        var view = window.GetVisualDescendants().OfType<BoardView>().Single();
        var backdrop = Backdrop(view);
        Assert.True(backdrop.IsTwinkleTimerRunning);

        main.ShowNotice(ErrorCards.All[0], null);
        Assert.NotNull(main.Notice);
        Assert.False(backdrop.IsTwinkleTimerRunning);
        main.Notice = null;
        Assert.True(backdrop.IsTwinkleTimerRunning);

        // One subscription each, however often the game changes; none once the board is gone.
        var boardAlone = Handlers(vm, view);
        var next = TwinklingBoard();
        main.Current = next;
        window.UpdateLayout();
        view = window.GetVisualDescendants().OfType<BoardView>().Single();
        backdrop = Backdrop(view);
        Assert.True(backdrop.IsTwinkleTimerRunning);
        Assert.Equal(1, Handlers(main, view));
        Assert.Equal(1, Handlers(window, view));
        Assert.Equal(boardAlone, Handlers(next, view));
        Assert.Equal(0, Handlers(vm, view));

        main.Current = new PlaceholderViewModel("");
        window.UpdateLayout();
        Assert.False(backdrop.IsTwinkleTimerRunning);
        Assert.Equal(0, Handlers(main, view));
        Assert.Equal(0, Handlers(window, view));
        window.Close();
        main.Dispose();
    }

    /// <summary>How many of <paramref name="source"/>'s property-changed subscriptions lead to <paramref name="view"/>.</summary>
    private static int Handlers(object source, BoardView view)
    {
        var count = 0;
        for (var type = source.GetType(); type is not null; type = type.BaseType)
            foreach (var field in type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                if (field.Name.EndsWith("propertyChanged", StringComparison.OrdinalIgnoreCase) && field.GetValue(source) is Delegate handlers)
                    count += handlers.GetInvocationList().Count(h => ReferenceEquals(h.Target, view));
        return count;
    }
}
