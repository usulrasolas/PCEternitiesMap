using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EternitiesMap.App.Presentation;
using EternitiesMap.Core.Geometry;
using EternitiesMap.App.Tests.TestSupport;
using EternitiesMap.App.Tests.ViewModels;
using EternitiesMap.App.ViewModels;
using EternitiesMap.App.Views;

namespace EternitiesMap.App.Tests.Views;

public sealed class StartMenuViewTests : IDisposable
{
    private readonly StartMenuFixture _f = new();

    public void Dispose() => _f.Dispose();

    private (Window Window, StartMenuView View) Show(StartMenuViewModel vm, double width = 1280, double height = 800)
    {
        var view = new StartMenuView { DataContext = vm };
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        return (window, view);
    }

    private static Rect BoundsIn(Control control, Visual root)
    {
        var topLeft = control.TranslatePoint(default, root) ?? throw new InvalidOperationException("not in tree");
        return new Rect(topLeft, control.Bounds.Size);
    }

    private static bool Inside(Rect inner, Rect outer) =>
        inner.X >= outer.X - 0.5 && inner.Y >= outer.Y - 0.5
        && inner.Right <= outer.Right + 0.5 && inner.Bottom <= outer.Bottom + 0.5;

    [AvaloniaFact]
    public void StartMenuView_HasSixTabs()
    {
        var (_, view) = Show(_f.Menu());
        var tabs = view.GetLogicalDescendants().OfType<TabControl>().Single();
        var headers = tabs.Items.Cast<TabItem>().Select(t => t.Header as string ?? "").ToArray();
        Assert.Equal(["Game modes", "Settings", "Phenomena", "Card sets", "Players", "Credits"], headers);
        Assert.Equal(StartMenuViewModel.TabNames, headers);
        Assert.Contains(view.GetVisualDescendants().OfType<Button>(), b => b.Content as string == "New Game");
    }

    [AvaloniaFact]
    public void StartMenuView_SharesTheBoardBackdrop()
    {
        var (_, view) = Show(_f.Menu());
        var backdrop = Assert.Single(view.GetVisualDescendants().OfType<EternitiesMap.App.Controls.VoidBackdrop>());
        Assert.True(backdrop.IsVisible && !backdrop.IsHitTestVisible);
        var root = (Panel)backdrop.Parent!;
        Assert.Equal(0, root.Children.IndexOf(backdrop)); // painted first: behind all content
        Assert.Equal(view.Bounds.Size, backdrop.Bounds.Size); // fills the view
        Assert.Contains(view.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("panel")); // the tabs sit on glass
    }

    [AvaloniaTheory]
    [InlineData(1920, 1080, 1.0)]
    [InlineData(3840, 2160, 2.0)]
    public void StartMenuView_ScalesAsAWholeAbove1080p(double width, double height, double scale)
    {
        var view = new StartMenuView { DataContext = _f.Menu() };
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        window.UpdateLayout();

        var scaler = view.GetVisualDescendants().OfType<LayoutTransformControl>().Single(c => c.Name == "Scaler");
        var applied = scaler.LayoutTransform is Avalonia.Media.ScaleTransform t ? t.ScaleX : 1.0;
        Assert.Equal(scale, applied, 6);
        var newGame = view.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "New Game");
        var onScreen = newGame.TranslatePoint(new Point(0, newGame.Bounds.Height), window)!.Value.Y
                       - newGame.TranslatePoint(default, window)!.Value.Y;
        Assert.True(onScreen >= 64 * scale - 0.5, $"New Game is {onScreen} px tall on screen");
        Assert.True(newGame.TranslatePoint(new Point(0, newGame.Bounds.Height), window)!.Value.Y <= height + 0.5);
    }

    [AvaloniaFact]
    public void StartMenuView_Buttons_ReadableAndCentred()
    {
        var vm = _f.Menu();
        vm.UseScryfallImages = true; // "Download images now" is only offered with the setting on
        var (window, view) = Show(vm);
        view.GetLogicalDescendants().OfType<TabControl>().Single().SelectedIndex = 3;
        window.UpdateLayout();

        Button Labelled(string label) => view.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == label);
        foreach (var label in new[] { "Open mods folder", "Reload card sets", "Download images now", "New Game" })
        {
            var button = Labelled(label);
            Assert.True(button.FontSize >= 16, $"{label}: font {button.FontSize}");
            Assert.True(button.Bounds.Height >= 44, $"{label}: height {button.Bounds.Height}");
            Assert.True(button.Padding.Left >= 16 && button.Padding.Top >= 8, $"{label}: padding {button.Padding}");
            var text = button.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == label);
            // Where the line is drawn (a stretched TextBlock draws its text at its top).
            var textCentre = text.TranslatePoint(new Point(0, text.Padding.Top + text.TextLayout.Height / 2), button)!.Value.Y;
            Assert.True(Math.Abs(textCentre - button.Bounds.Height / 2) <= 2, $"{label}: text centre {textCentre} in {button.Bounds.Height}");
        }
    }

    [AvaloniaFact]
    public void StartMenuView_CardSetsTab_ShowsFailuresAndWarnings()
    {
        _f.WritePack(_f.BuiltIn, "two", StartMenuFixture.Pack("two"));
        _f.WritePack(_f.User, "two", StartMenuFixture.Pack("two", defaultEnabled: false,
            cards: """{ "id": "a", "name": "A", "kind": "bogus", "scryfallId": "0000aaaa-0000-4000-8000-000000000001" }, { "id": "b", "name": "B", "kind": "plane", "scryfallId": "0000aaaa-0000-4000-8000-000000000002" }"""));
        _f.WritePack(_f.User, "broken", "{ not json");
        var vm = _f.Menu();
        var (window, view) = Show(vm);
        var tabs = view.GetLogicalDescendants().OfType<TabControl>().Single();
        tabs.SelectedIndex = 3;
        window.UpdateLayout();

        foreach (var expander in view.GetVisualDescendants().OfType<Expander>()) expander.IsExpanded = true;
        window.UpdateLayout();

        var texts = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible)
            .Select(t => t.Text ?? "").ToList();
        Assert.Contains(texts, t => t.StartsWith("broken: ", StringComparison.Ordinal));
        Assert.Contains(texts, t => t.StartsWith("two/a: ", StringComparison.Ordinal));
        Assert.Contains("Overridden by your mods folder", texts);
        Assert.Contains("Turn on to use your version", texts);
        Assert.Contains(view.GetVisualDescendants().OfType<CheckBox>(),
            c => c.Content as string == "Pack two" && c.IsChecked == false);
    }

    [AvaloniaFact]
    public void StartMenuView_CardSetsTab_NestedAndPackOptionsDisableInUi()
    {
        _f.WritePack(_f.BuiltIn, "nested", StartMenuFixture.Pack("nested", extra: """
            , "options": [
              { "id": "parent", "label": "Parent option", "default": true },
              { "id": "child", "label": "Child option", "default": true, "parent": "parent" },
              { "id": "grandchild", "label": "Grandchild option", "default": true, "parent": "child" } ]
            """));
        var vm = _f.Menu();
        var (window, view) = Show(vm);
        view.GetLogicalDescendants().OfType<TabControl>().Single().SelectedIndex = 3;
        window.UpdateLayout();

        CheckBox Box(string label) => view.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Content as string == label);
        var pack = Box("Pack nested");
        var parent = Box("Parent option");
        var child = Box("Child option");
        var grandchild = Box("Grandchild option");
        Assert.True(parent.IsEffectivelyEnabled && child.IsEffectivelyEnabled && grandchild.IsEffectivelyEnabled);

        parent.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.True(parent.IsEffectivelyEnabled);
        Assert.False(child.IsEffectivelyEnabled);
        Assert.False(grandchild.IsEffectivelyEnabled);
        Assert.True(child.IsChecked);

        parent.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.True(child.IsEffectivelyEnabled && grandchild.IsEffectivelyEnabled);
        Assert.True(child.IsChecked);

        pack.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.False(parent.IsEffectivelyEnabled);
        Assert.False(child.IsEffectivelyEnabled);
        Assert.False(grandchild.IsEffectivelyEnabled);
        Assert.True(child.IsChecked);

        pack.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.True(parent.IsEffectivelyEnabled && child.IsEffectivelyEnabled && grandchild.IsEffectivelyEnabled);
    }

    [AvaloniaFact]
    public void StartMenuView_CardSetsTab_ShowsKindOptionsForBuiltInAndUserPacks()
    {
        _f.WritePack(_f.BuiltIn, "one", StartMenuFixture.Pack("one"));
        _f.WritePack(_f.User, "mod", StartMenuFixture.Pack("mod"));
        var vm = _f.Menu();
        var (window, view) = Show(vm);
        view.GetLogicalDescendants().OfType<TabControl>().Single().SelectedIndex = 3;
        window.UpdateLayout();

        var boxes = view.GetVisualDescendants().OfType<CheckBox>()
            .Where(c => c.Content as string is "Include planes" or "Include phenomena").ToList();
        Assert.Equal(4, boxes.Count);
        Assert.All(boxes, b => Assert.True(b.IsChecked));

        var onePlanes = vm.Packs[0].Options.Single(o => o.Id == "includePlanes");
        var onePlanesBox = view.GetVisualDescendants().OfType<CheckBox>()
            .Single(c => ReferenceEquals(c.DataContext, onePlanes));
        onePlanesBox.IsChecked = false;
        Assert.False(onePlanes.IsOn);
        Assert.False(_f.Store.Saved!.Options["one/includePlanes"]);

        var modPhenomena = vm.Packs[1].Options.Single(o => o.Id == "includePhenomena");
        var modPhenomenaBox = view.GetVisualDescendants().OfType<CheckBox>()
            .Single(c => ReferenceEquals(c.DataContext, modPhenomena));
        modPhenomenaBox.IsChecked = false;
        Assert.False(modPhenomena.IsOn);
        Assert.False(_f.Store.Saved!.Options["mod/includePhenomena"]);
    }

    [AvaloniaFact]
    public void StartMenuView_CardSetsTab_ScryfallControls()
    {
        var vm = _f.Menu();
        var (window, view) = Show(vm);
        view.GetLogicalDescendants().OfType<TabControl>().Single().SelectedIndex = 3;
        window.UpdateLayout();

        var option = view.GetVisualDescendants().OfType<CheckBox>().Single(c =>
            c.Content as string == "Use Scryfall images when available (downloads high-resolution images; needs internet once)");
        option.IsChecked = true;
        Assert.True(vm.UseScryfallImages);
        Assert.False(view.GetVisualDescendants().OfType<ProgressBar>().Single().IsEffectivelyVisible); // no download yet

        vm.HasDownloadProgress = true;
        (vm.DownloadDone, vm.DownloadTotal, vm.DownloadFailed) = (3, 8, 1);
        vm.DownloadMessage = "Scryfall couldn't be reached — using bundled images";
        window.UpdateLayout();

        var bar = view.GetVisualDescendants().OfType<ProgressBar>().Single();
        Assert.True(bar.IsEffectivelyVisible);
        Assert.Equal(3, bar.Value);
        Assert.Equal(8, bar.Maximum);
        var texts = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.Contains("3 / 8 · 1 failed", texts);
        Assert.Contains("Scryfall couldn't be reached — using bundled images", texts);
    }

    [AvaloniaFact]
    public void MainWindow_ShowsStartMenu_ThenBoardAfterNewGame()
    {
        _f.WritePack(_f.BuiltIn, "one", StartMenuFixture.Pack("one"));
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var services = _f.Services();
        main.ShowMenu(new StartMenuViewModel(services, _f.Links, main.ShowGame, _f.User, new FixedRandom(0)));
        var window = new MainWindow { DataContext = main };
        window.Show();
        Assert.Single(window.GetVisualDescendants().OfType<StartMenuView>());

        ((StartMenuViewModel)main.Current).NewGameCommand.Execute(null);
        window.UpdateLayout();

        Assert.IsType<BoardViewModel>(main.Current);
        Assert.Empty(window.GetVisualDescendants().OfType<StartMenuView>());
        Assert.Single(window.GetVisualDescendants().OfType<BoardView>());
        Assert.Equal((640, 480), (window.MinWidth, window.MinHeight));
    }

    [AvaloniaFact]
    public void StartMenuView_PhenomenaSliders_BindToChances()
    {
        var vm = _f.Menu();
        vm.PhenomenonMode = Core.PhenomenonMode.Classic;
        var (window, view) = Show(vm);
        view.GetLogicalDescendants().OfType<TabControl>().Single().SelectedIndex = 2;
        window.UpdateLayout();
        var sliders = view.GetVisualDescendants().OfType<Slider>().ToList();
        Assert.Equal(2, sliders.Count);
        sliders[0].Value = 35;
        sliders[1].Value = 70;
        Assert.Equal(35, vm.WalkChance);
        Assert.Equal(70, vm.HellrideChance);

        vm.PhenomenonMode = Core.PhenomenonMode.Off;
        window.UpdateLayout();
        Assert.All(sliders, s => Assert.False(s.IsEffectivelyVisible));
    }

    [AvaloniaFact]
    public void StartMenuView_TwinklingStarsBox_DisabledWhileStarsDoNotMove()
    {
        var vm = _f.Menu();
        vm.TwinklingStars = true;
        var (window, view) = Show(vm);
        view.GetLogicalDescendants().OfType<TabControl>().Single().SelectedIndex = 1;
        window.UpdateLayout();
        CheckBox Box(string name) => view.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == name);
        var moving = Box("MovingStarsBox");
        var twinkling = Box("TwinklingStarsBox");
        Assert.True(moving.IsChecked);
        Assert.True(twinkling.IsEffectivelyEnabled);

        moving.IsChecked = false;
        window.UpdateLayout();
        Assert.False(vm.MovingStars);
        Assert.False(twinkling.IsEffectivelyEnabled);
        Assert.True(twinkling.IsChecked);
        Assert.True(vm.TwinklingStars);
        Assert.True(_f.Store.Saved!.TwinklingStars);

        moving.IsChecked = true;
        window.UpdateLayout();
        Assert.True(twinkling.IsEffectivelyEnabled);
    }

    [AvaloniaFact]
    public void MainWindow_TheStartMenuHasADifferentSkyAfterAGame()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var menu = _f.Menu();
        main.ShowMenu(menu);
        var window = new MainWindow { DataContext = main, Width = 1280, Height = 800 };
        window.Show();
        EternitiesMap.App.Controls.VoidBackdrop Backdrop() =>
            window.GetVisualDescendants().OfType<EternitiesMap.App.Controls.VoidBackdrop>().Single();
        var first = Backdrop().Sky.Layers[0].Stars;

        main.ShowGame(TestGames.Create(TestCards.Planes(5), start: true), menu.Services, []);
        window.UpdateLayout();
        var game = Backdrop().Sky.Layers[0].Stars;
        main.ShowMenu(menu);
        window.UpdateLayout();
        var second = Backdrop().Sky.Layers[0].Stars;

        Assert.NotEqual(first, game);
        Assert.NotEqual(game, second);
        Assert.NotEqual(first, second);
        window.Close();
        main.Dispose();
    }

    [AvaloniaFact]
    public void MainWindow_ErrorCard_CoversTheMenu_OkCloses()
    {
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        main.ShowMenu(_f.Menu());
        var window = new MainWindow { DataContext = main, Width = 1280, Height = 800 };
        window.Show();
        main.ShowNotice(EternitiesMap.App.Presentation.ErrorCards.Get("no-planes"), "No cards are enabled");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var layer = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ErrorLayer");
        Assert.True(layer.IsEffectivelyVisible);
        Assert.Equal(new Rect(window.ClientSize), layer.Bounds); // covers the whole window: the menu can't be clicked
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "ErrorName" && t.Text == "An Empty World");
        Assert.Contains(window.GetVisualDescendants().OfType<SelectableTextBlock>(), t => t.Text == "No cards are enabled");
        var quit = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ErrorQuitButton");
        Assert.False(quit.IsVisible);
        var ok = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ErrorOkButton");
        Assert.True(ok.IsFocused); // focus moves to the error card, not left on the menu behind it
        var content = window.GetVisualDescendants().OfType<ContentControl>().First(c => ReferenceEquals(c.Content, main.Current));
        Assert.False(content.IsEnabled); // Tab/keyboard cannot reach the menu behind the card

        ok.Command!.Execute(null);
        window.UpdateLayout();
        Assert.Null(main.Notice);
        Assert.False(layer.IsVisible);
        Assert.True(content.IsEnabled);
    }

    [AvaloniaFact]
    public void StartMenuView_SmallWindow_ScrollsPhenomenaSlidersIntoView()
    {
        var vm = _f.Menu();
        vm.PhenomenonMode = Core.PhenomenonMode.Classic;
        vm.Banner = "A startup warning that is long enough to wrap onto more than one line in a narrow window, "
                    + "leaving the Phenomena page taller than the space below the banner.";
        var (window, view) = Show(vm, 640, 480);
        view.GetLogicalDescendants().OfType<TabControl>().Single().SelectedIndex = 2;
        window.UpdateLayout();

        var sliders = view.GetVisualDescendants().OfType<Slider>().ToList();
        Assert.Equal(2, sliders.Count);
        var hellride = sliders[1];
        var scroll = hellride.FindAncestorOfType<ScrollViewer>();
        Assert.NotNull(scroll);
        window.UpdateLayout();
        Assert.True(scroll!.Extent.Height > scroll.Viewport.Height,
            $"Phenomena tab should scroll at 640x480: extent {scroll.Extent}, viewport {scroll.Viewport}");

        scroll.ScrollToEnd();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var rect = BoundsIn(hellride, window);
        Assert.True(rect.Width > 0 && rect.Height > 0, $"Hellride slider bounds {rect}");
        Assert.True(Inside(rect, new Rect(0, 0, 640, 480)), $"Hellride slider {rect} is outside the window after scrolling");
        Assert.True(Inside(rect, BoundsIn(scroll, window)), $"Hellride slider {rect} is outside its scroll viewport");
    }

    [AvaloniaFact]
    public void StartMenuView_CardSetsTab_OptionsRenderDepthFirst()
    {
        _f.WritePack(_f.BuiltIn, "ordered", StartMenuFixture.Pack("ordered", extra: """
            , "options": [
              { "id": "child", "label": "Child option", "default": true, "parent": "parent" },
              { "id": "parent", "label": "Parent option", "default": true },
              { "id": "planesChild", "label": "Planes child option", "default": true, "parent": "includePlanes" },
              { "id": "plain", "label": "Plain option", "default": true } ]
            """));
        var vm = _f.Menu();
        var (window, view) = Show(vm);
        view.GetLogicalDescendants().OfType<TabControl>().Single().SelectedIndex = 3;
        window.UpdateLayout();

        var expected = new[]
        {
            "Parent option", "Child option", "Plain option",
            "Include planes", "Planes child option", "Include phenomena",
        };
        var rendered = view.GetVisualDescendants().OfType<CheckBox>()
            .Where(c => c.Content is string label && expected.Contains(label))
            .Select(c => (string)c.Content!)
            .ToList();
        Assert.Equal(expected, rendered);
    }

    [AvaloniaFact]
    public void StartMenuView_CardSetsTab_DisabledOptionsAndSettingsShowReason()
    {
        _f.WritePack(_f.BuiltIn, "reasons", StartMenuFixture.Pack("reasons", extra: """
            , "options": [
              { "id": "parent", "label": "Parent option", "default": true },
              { "id": "child", "label": "Child option", "default": true, "parent": "parent" } ],
            "settings": [
              { "id": "toggle", "label": "Toggle setting", "type": "bool", "default": true } ]
            """));
        var vm = _f.Menu();
        var (window, view) = Show(vm);
        view.GetLogicalDescendants().OfType<TabControl>().Single().SelectedIndex = 3;
        window.UpdateLayout();

        var pack = vm.Packs[0];
        var child = pack.Options.Single(o => o.Id == "child");
        var setting = pack.Settings.Single();
        CheckBox Box(string label) => view.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Content as string == label);
        var parentBox = Box("Parent option");
        var childBox = Box("Child option");
        var settingBox = Box("Toggle setting");
        var settingPanel = Assert.IsType<StackPanel>(settingBox.Parent);

        Assert.True(child.IsEnabled);
        Assert.Null(child.DisabledReason);
        Assert.Null(ToolTip.GetTip(childBox));
        Assert.True(setting.IsEnabled);
        Assert.Null(setting.DisabledReason);
        Assert.Null(ToolTip.GetTip(settingPanel));

        parentBox.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        Assert.False(child.IsEnabled);
        Assert.Equal("Turn on \"Parent option\" first", child.DisabledReason);
        Assert.Equal("Turn on \"Parent option\" first", ToolTip.GetTip(childBox));

        Box("Pack reasons").IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        Assert.False(setting.IsEnabled);
        Assert.Equal("Turn on this card set first", setting.DisabledReason);
        Assert.Equal("Turn on this card set first", ToolTip.GetTip(settingPanel));
        Assert.False(settingPanel.IsEffectivelyEnabled);
        Assert.Equal("Turn on this card set first", child.DisabledReason);
        Assert.Equal("Turn on this card set first", ToolTip.GetTip(childBox));
    }

    [AvaloniaFact]
    public void MainWindow_BoardErrorCard_BlocksBoardShortcuts()
    {
        _f.WritePack(_f.BuiltIn, "one", StartMenuFixture.Pack("one"));
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var menu = new StartMenuViewModel(_f.Services(), _f.Links, main.ShowGame, _f.User, new FixedRandom(0));
        main.ShowMenu(menu);
        var window = new MainWindow { DataContext = main, Width = 1280, Height = 800 };
        window.Show();
        menu.NewGameCommand.Execute(null);
        window.UpdateLayout();
        var board = Assert.IsType<BoardViewModel>(main.Current);
        main.ShowNotice(ErrorCards.Get(ErrorCards.Unhandled), "boom");
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        window.KeyPress(Key.C, RawInputModifiers.None, PhysicalKey.None, null);
        window.KeyRelease(Key.C, RawInputModifiers.None, PhysicalKey.None, null);
        window.UpdateLayout();

        Assert.Null(board.Overlay); // C did not roll chaos / zoom behind the error card
        Assert.NotNull(main.Notice);
    }

    [AvaloniaFact]
    public void StartMenuView_CardSetsTab_InlineDisabledReasonsAppearAndDisappear()
    {
        _f.WritePack(_f.BuiltIn, "reasons", StartMenuFixture.Pack("reasons", extra: """
            , "options": [
              { "id": "parent", "label": "Parent option", "default": true },
              { "id": "child", "label": "Child option", "default": true, "parent": "parent" } ],
            "settings": [
              { "id": "toggle", "label": "Toggle setting", "type": "bool", "default": true } ]
            """));
        var vm = _f.Menu();
        var (window, view) = Show(vm);
        view.GetLogicalDescendants().OfType<TabControl>().Single().SelectedIndex = 3;
        window.UpdateLayout();

        static bool Shows(Visual view, string reason, Type? dataContextType = null) =>
            view.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == reason
                && (dataContextType is null || dataContextType.IsInstanceOfType(t.DataContext)));
        CheckBox Box(string label) => view.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Content as string == label);

        const string parentReason = "Turn on \"Parent option\" first";
        const string packReason = "Turn on this card set first";
        Assert.False(Shows(view, parentReason));
        Assert.False(Shows(view, packReason));

        var parent = Box("Parent option");
        parent.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.True(Shows(view, parentReason, typeof(PackOptionItemViewModel)));
        Assert.Equal(parentReason, ToolTip.GetTip(Box("Child option")));

        parent.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.False(Shows(view, parentReason));

        var pack = Box("Pack reasons");
        pack.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.True(Shows(view, packReason, typeof(PackOptionItemViewModel)));
        Assert.True(Shows(view, packReason, typeof(PackSettingItemViewModel)));
        Assert.Equal(packReason, ToolTip.GetTip(Assert.IsType<StackPanel>(Box("Toggle setting").Parent)));

        pack.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.False(Shows(view, packReason));
    }

    [AvaloniaFact]
    public void MainWindow_ErrorCard_OnBoard_DismissRestoresBoardFocus_AndSpacePlaneswalks()
    {
        var cards = string.Join(", ", Enumerable.Range(0, 10)
            .Select(i => $$"""{ "id": "p{{i}}", "name": "P{{i}}", "kind": "plane", "scryfallId": "0000aaaa-0000-4000-8000-{{i.ToString("D12")}}" }"""));
        _f.WritePack(_f.BuiltIn, "many", StartMenuFixture.Pack("many", cards: cards));
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var menu = new StartMenuViewModel(_f.Services(), _f.Links, main.ShowGame, _f.User, new FixedRandom(0));
        main.ShowMenu(menu);
        var window = new MainWindow { DataContext = main, Width = 1280, Height = 800 };
        window.Show();
        menu.NewGameCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.True(main.Current is BoardViewModel, "game did not start: " + menu.Banner);
        var board = Assert.IsType<BoardViewModel>(main.Current);
        var boardView = window.GetVisualDescendants().OfType<BoardView>().Single();
        Assert.True(boardView.Focus());
        Assert.True(boardView.IsFocused);

        main.ShowNotice(ErrorCards.Get("no-planes"), "boom");
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var ok = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ErrorOkButton");
        Assert.True(ok.IsFocused);
        Assert.False(boardView.IsFocused);

        ok.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.Null(main.Notice);
        Assert.True(boardView.IsFocused);

        window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.None, null);
        window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.None, null);
        window.UpdateLayout();
        Assert.True(board.IsChoosingWalkTarget, "Space should planeswalk after the notice is dismissed");
    }

    [AvaloniaFact]
    public void MainWindow_ErrorCard_OverZoomOverlay_DismissRestoresCloseFocus_AndEnterClosesOverlay()
    {
        var cards = string.Join(", ", Enumerable.Range(0, 10)
            .Select(i => $$"""{ "id": "p{{i}}", "name": "P{{i}}", "kind": "plane", "scryfallId": "0000aaaa-0000-4000-8000-{{i.ToString("D12")}}" }"""));
        _f.WritePack(_f.BuiltIn, "many", StartMenuFixture.Pack("many", cards: cards));
        var main = new MainWindowViewModel(new FakeClock(), _f.Links, (_, _) => new FakeImages());
        var menu = new StartMenuViewModel(_f.Services(), _f.Links, main.ShowGame, _f.User, new FixedRandom(0));
        main.ShowMenu(menu);
        var window = new MainWindow { DataContext = main, Width = 1280, Height = 800 };
        window.Show();
        menu.NewGameCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.True(main.Current is BoardViewModel, "game did not start: " + menu.Banner);
        var board = Assert.IsType<BoardViewModel>(main.Current);
        board.CellCommand.Execute(Coord.Origin);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.IsType<ZoomOverlay>(board.Overlay);
        var overlayView = window.GetVisualDescendants().OfType<OverlayView>().Single();
        var close = Assert.IsType<Button>(window.FocusManager?.GetFocusedElement());
        Assert.Same(overlayView, close.FindAncestorOfType<OverlayView>());
        Assert.Equal("Close", close.Content as string);

        main.ShowNotice(ErrorCards.Get("no-planes"), "boom");
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var ok = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ErrorOkButton");
        Assert.True(ok.IsFocused);

        ok.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Assert.Null(main.Notice);
        var restored = Assert.IsType<Button>(window.FocusManager?.GetFocusedElement());
        Assert.Same(overlayView, restored.FindAncestorOfType<OverlayView>());
        Assert.Equal("Close", restored.Content as string);

        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
        window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
        window.UpdateLayout();
        Assert.Null(board.Overlay);
    }
}
