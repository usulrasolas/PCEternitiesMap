using EternitiesMap.App.Services;
using EternitiesMap.App.ViewModels;
using EternitiesMap.Core;
using EternitiesMap.Packs.Settings;

namespace EternitiesMap.App.Tests.ViewModels;

public sealed class StartMenuViewModelTests : IDisposable
{
    private const string PlayersInvalid = "Enter 2–12 different player names, or none to play without turn tracking";
    private readonly StartMenuFixture _f = new();

    public void Dispose() => _f.Dispose();

    private const string OptionsAndSettings = """
        , "description": "First pack",
          "options": [ { "id": "extra", "label": "Extra cards", "default": false } ],
          "settings": [ { "id": "flag", "label": "A flag", "type": "bool", "default": "true" },
                        { "id": "count", "label": "How many", "type": "int", "default": "3", "min": 1, "max": 5 } ]
        """;

    private void OnePlayablePack(bool defaultEnabled = true) =>
        _f.WritePack(_f.BuiltIn, "one", StartMenuFixture.Pack("one", defaultEnabled, OptionsAndSettings));

    [Fact]
    public void StartMenu_LoadsPacksFromCatalog_WithOptionsAndSettings()
    {
        OnePlayablePack();
        _f.WritePack(_f.BuiltIn, "two", StartMenuFixture.Pack("two"));
        _f.WritePack(_f.User, "two", StartMenuFixture.Pack("two", defaultEnabled: false,
            cards: """{ "id": "a", "name": "A", "kind": "bogus", "scryfallId": "0000aaaa-0000-4000-8000-000000000001" }"""));
        _f.WritePack(_f.User, "broken", "{ not json");

        var vm = _f.Menu();

        Assert.Equal(["one", "two"], vm.Packs.Select(p => p.Id));
        var one = vm.Packs[0];
        Assert.Equal("Pack one", one.Name);
        Assert.Equal("First pack", one.Description);
        Assert.True(one.Enabled);
        Assert.False(one.Overridden);
        Assert.False(one.ShowOverrideHint);
        Assert.Empty(one.Warnings);
        Assert.Equal(["extra", "includePlanes", "includePhenomena"], one.Options.Select(o => o.Id));
        var option = one.Options[0];
        Assert.Equal("Extra cards", option.Label);
        Assert.False(option.IsOn);
        Assert.Equal("Include planes", one.Options[1].Label);
        Assert.True(one.Options[1].IsOn);
        Assert.Equal("Include phenomena", one.Options[2].Label);
        Assert.True(one.Options[2].IsOn);
        Assert.Equal(2, one.Settings.Count);
        Assert.True(one.Settings[0].IsBool);
        Assert.Equal("A flag", one.Settings[0].Label);
        Assert.True(one.Settings[0].BoolValue);
        var count = one.Settings[1];
        Assert.True(count.IsInt);
        Assert.Equal(3m, count.IntValue);
        Assert.Equal(1m, count.Minimum);
        Assert.Equal(5m, count.Maximum);

        var two = vm.Packs[1];
        Assert.True(two.Overridden);
        Assert.False(two.Enabled);
        Assert.True(two.ShowOverrideHint);
        Assert.Equal(["includePlanes", "includePhenomena"], two.Options.Select(o => o.Id));
        Assert.All(two.Options, o => Assert.True(o.IsOn));
        Assert.Contains(two.Warnings, w => w.StartsWith("two/a: ", StringComparison.Ordinal));

        Assert.Contains(vm.Failures, f => f.StartsWith("broken: ", StringComparison.Ordinal));
        Assert.NotNull(vm.Banner);
        Assert.Equal(6, StartMenuViewModel.TabNames.Count);
        Assert.Contains("Planechase", vm.Credits);
        Assert.StartsWith("Eternities Map " + EternitiesMap.App.Services.CrashLog.AppVersion, vm.Credits);
    }

    [Fact]
    public void StartMenu_DeckSummary_FollowsPacksOptionsAndPhenomenonMode()
    {
        OnePlayablePack(); // planes a, b
        _f.WritePack(_f.BuiltIn, "two", StartMenuFixture.Pack("two", cards:
            """{ "id": "p", "name": "P", "kind": "plane", "scryfallId": "0000aaaa-0000-4000-8000-000000000003" }, { "id": "x", "name": "X", "kind": "phenomenon", "scryfallId": "0000aaaa-0000-4000-8000-000000000004" }"""));
        var vm = _f.Menu();
        vm.PhenomenonMode = PhenomenonMode.Official;
        Assert.Equal("Planar deck: 4 cards (3 planes, 1 phenomenon)", vm.DeckSummary);

        vm.Packs[0].Enabled = false;
        Assert.Equal("Planar deck: 2 cards (1 plane, 1 phenomenon)", vm.DeckSummary);

        vm.PhenomenonMode = PhenomenonMode.Classic;
        Assert.Equal("Planar deck: 1 plane · 1 phenomenon rolled separately (Classic)", vm.DeckSummary);

        vm.Packs[1].Enabled = false;
        Assert.Equal("Planar deck: no cards — turn on at least one card set", vm.DeckSummary);
    }

    [Fact]
    public void StartMenu_DeckSummary_FollowsKindOptions()
    {
        _f.WritePack(_f.BuiltIn, "one", StartMenuFixture.Pack("one", cards:
            """{ "id": "a", "name": "A", "kind": "plane", "scryfallId": "0000aaaa-0000-4000-8000-000000000001" }, { "id": "x", "name": "X", "kind": "phenomenon", "scryfallId": "0000aaaa-0000-4000-8000-000000000002" }"""));
        var vm = _f.Menu();
        vm.PhenomenonMode = PhenomenonMode.Official;
        Assert.Equal("Planar deck: 2 cards (1 plane, 1 phenomenon)", vm.DeckSummary);

        var phenomena = vm.Packs[0].Options.Single(o => o.Id == "includePhenomena");
        phenomena.IsOn = false;
        Assert.Equal("Planar deck: 1 card (1 plane, 0 phenomena)", vm.DeckSummary);
        phenomena.IsOn = true;

        var planes = vm.Packs[0].Options.Single(o => o.Id == "includePlanes");
        planes.IsOn = false;
        Assert.Equal("Planar deck: no planes — turn on at least one card set with planes", vm.DeckSummary);
        planes.IsOn = true;
        Assert.Equal("Planar deck: 2 cards (1 plane, 1 phenomenon)", vm.DeckSummary);
    }

    [Fact]
    public void StartMenu_KindOptions_SaveAndReload()
    {
        OnePlayablePack();
        var vm = _f.Menu();
        var planes = vm.Packs[0].Options.Single(o => o.Id == "includePlanes");
        var phenomena = vm.Packs[0].Options.Single(o => o.Id == "includePhenomena");

        planes.IsOn = false;
        Assert.False(_f.Store.Saved!.Options["one/includePlanes"]);
        Assert.False(planes.IsOn);
        Assert.True(phenomena.IsOn);
        phenomena.IsOn = false;
        Assert.False(_f.Store.Saved!.Options["one/includePhenomena"]);

        _f.Store = new StartMenuFixture.FakeStore(_f.Store.Saved);
        var reloaded = _f.Menu();
        Assert.False(reloaded.Packs[0].Options.Single(o => o.Id == "includePlanes").IsOn);
        Assert.False(reloaded.Packs[0].Options.Single(o => o.Id == "includePhenomena").IsOn);
        Assert.Equal("Planar deck: no cards — turn on at least one card set", reloaded.DeckSummary);
    }

    [Fact]
    public void StartMenu_UserPack_GetsKindOptions_AndTheyFilterDeck()
    {
        _f.WritePack(_f.User, "mod", StartMenuFixture.Pack("mod", cards:
            """{ "id": "p", "name": "P", "kind": "plane", "scryfallId": "0000aaaa-0000-4000-8000-000000000001" }, { "id": "x", "name": "X", "kind": "phenomenon", "scryfallId": "0000aaaa-0000-4000-8000-000000000002" }"""));
        var vm = _f.Menu();
        vm.PhenomenonMode = PhenomenonMode.Official;
        var mod = Assert.Single(vm.Packs);
        Assert.Equal(["includePlanes", "includePhenomena"], mod.Options.Select(o => o.Id));
        Assert.All(mod.Options, o => Assert.True(o.IsOn));
        Assert.Equal("Planar deck: 2 cards (1 plane, 1 phenomenon)", vm.DeckSummary);

        mod.Options.Single(o => o.Id == "includePhenomena").IsOn = false;
        Assert.Equal("Planar deck: 1 card (1 plane, 0 phenomena)", vm.DeckSummary);
        Assert.False(_f.Store.Saved!.Options["mod/includePhenomena"]);
    }

    [Fact]
    public void StartMenu_NewGame_AllPlanesExcluded_ShowsNoPlanesReason()
    {
        _f.WritePack(_f.BuiltIn, "one", StartMenuFixture.Pack("one", cards:
            """{ "id": "a", "name": "A", "kind": "plane", "scryfallId": "0000aaaa-0000-4000-8000-000000000001" }, { "id": "x", "name": "X", "kind": "phenomenon", "scryfallId": "0000aaaa-0000-4000-8000-000000000002" }"""));
        var vm = _f.Menu();
        var planes = vm.Packs[0].Options.Single(o => o.Id == "includePlanes");
        planes.IsOn = false;
        Assert.Equal("Planar deck: no planes — turn on at least one card set with planes", vm.DeckSummary);

        vm.NewGameCommand.Execute(null);
        Assert.Equal("No planes are enabled — turn on at least one card set with planes", vm.Banner);
        Assert.Empty(_f.Started);
        Assert.True(vm.NewGameCommand.CanExecute(null));

        planes.IsOn = true;
        vm.NewGameCommand.Execute(null);
        Assert.Single(_f.Started);
        Assert.Null(vm.Banner);
    }

    [Fact]
    public void StartMenu_ToggleSaves()
    {
        OnePlayablePack();
        _f.WritePack(_f.User, "one-b", StartMenuFixture.Pack("one-b", defaultEnabled: false));
        var vm = _f.Menu();
        var one = vm.Packs[0];

        one.Enabled = false;
        Assert.False(_f.Store.Saved!.PackEnabled["one"]);
        one.Options[0].IsOn = true;
        Assert.True(_f.Store.Saved!.Options["one/extra"]);
        Assert.False(_f.Store.Saved!.PackEnabled["one"]); // earlier changes kept
        one.Settings[1].IntValue = 4;
        Assert.Equal("4", _f.Store.Saved!.PackSettings["one/count"]);
        one.Settings[0].BoolValue = false;
        Assert.Equal("false", _f.Store.Saved!.PackSettings["one/flag"]);

        vm.KeepDistantPlanes = true;
        Assert.False(_f.Store.Saved!.Game.CullDistantPlanes);
        vm.DistanceReset = true;
        vm.PreTranslateReset = true;
        vm.ResetOnReturn = false;
        vm.PhenomenonMode = PhenomenonMode.Official;
        var g = _f.Store.Saved!.Game;
        Assert.True(g.DistanceReset);
        Assert.True(g.PreTranslateReset);
        Assert.False(g.ResetOnReturn);
        Assert.Equal(PhenomenonMode.Official, g.PhenomenonMode);
        vm.PhenomenonMode = PhenomenonMode.Classic;
        vm.WalkChance = 40;
        vm.HellrideChance = 60;
        Assert.Equal(40, _f.Store.Saved!.Game.PhenomenonWalkChance);
        Assert.Equal(60, _f.Store.Saved!.Game.PhenomenonHellrideChance);
        Assert.Null(vm.Banner);

        var saves = _f.Store.Saves;
        vm.Players.NewName = "Ann";
        vm.Players.AddCommand.Execute(null);
        Assert.Equal(saves, _f.Store.Saves); // player names are per session, not saved
    }

    [Fact]
    public void StartMenu_StarToggles_SaveExactlyThatField()
    {
        var vm = _f.Menu();
        Assert.True(vm.MovingStars);
        Assert.False(vm.TwinklingStars);
        Assert.Equal(0, _f.Store.Saves); // building the menu saves nothing

        vm.MovingStars = false;
        Assert.Equal(1, _f.Store.Saves);
        Assert.False(_f.Store.Saved!.MovingStars);
        Assert.False(_f.Store.Saved!.TwinklingStars);

        vm.TwinklingStars = true;
        Assert.Equal(2, _f.Store.Saves);
        Assert.False(_f.Store.Saved!.MovingStars);
        Assert.True(_f.Store.Saved!.TwinklingStars);
    }

    [Fact]
    public void StartMenu_LoadsSavedStarSettings_WithoutSaving()
    {
        _f.Store = new StartMenuFixture.FakeStore(new UserSettings { MovingStars = false, TwinklingStars = true });
        var vm = _f.Menu();
        Assert.False(vm.MovingStars);
        Assert.True(vm.TwinklingStars);
        Assert.Equal(0, _f.Store.Saves);
    }

    [Fact]
    public void StartMenu_LoadsSavedSettings()
    {
        OnePlayablePack();
        _f.Store = new StartMenuFixture.FakeStore(new UserSettings
        {
            Game = new GameSettings { CullDistantPlanes = false, PhenomenonMode = PhenomenonMode.OnMap, PhenomenonWalkChance = 7 },
            PackEnabled = new Dictionary<string, bool> { ["one"] = false },
            Options = new Dictionary<string, bool> { ["one/extra"] = true, ["one/includePhenomena"] = false },
            PackSettings = new Dictionary<string, string> { ["one/count"] = "9" },
        });
        var vm = _f.Menu();
        Assert.True(vm.KeepDistantPlanes);
        Assert.Equal(PhenomenonMode.OnMap, vm.PhenomenonMode);
        Assert.Equal(7, vm.WalkChance);
        Assert.False(vm.Packs[0].Enabled);
        Assert.True(vm.Packs[0].Options[0].IsOn);
        Assert.True(vm.Packs[0].Options.Single(o => o.Id == "includePlanes").IsOn);
        Assert.False(vm.Packs[0].Options.Single(o => o.Id == "includePhenomena").IsOn);
        Assert.Equal(5m, vm.Packs[0].Settings[1].IntValue); // clamped to max
        Assert.Equal(0, _f.Store.Saves); // loading doesn't save
    }

    [Fact]
    public void StartMenu_OverrideHint_HiddenOnceToggled()
    {
        _f.WritePack(_f.BuiltIn, "two", StartMenuFixture.Pack("two"));
        _f.WritePack(_f.User, "two", StartMenuFixture.Pack("two", defaultEnabled: false));
        var vm = _f.Menu();
        var two = vm.Packs[0];
        Assert.True(two.ShowOverrideHint);
        two.Enabled = true;
        Assert.False(two.ShowOverrideHint);
        two.Enabled = false;
        Assert.False(two.ShowOverrideHint);
    }

    [Fact]
    public void StartMenu_SaveFails_ShowsBanner_KeepsWorking()
    {
        _f.WritePack(_f.BuiltIn, "one", StartMenuFixture.Pack("one", extra: OptionsAndSettings, cards:
            """{ "id": "a", "name": "A", "kind": "plane", "scryfallId": "0000aaaa-0000-4000-8000-000000000001" }, { "id": "p", "name": "P", "kind": "phenomenon", "scryfallId": "0000aaaa-0000-4000-8000-000000000002" }"""));
        _f.Store = new StartMenuFixture.FakeStore(saveError: new IOException("disk full"));
        var services = _f.Services();
        var vm = _f.Menu(services);

        vm.PhenomenonMode = PhenomenonMode.Off;
        Assert.Equal("Settings couldn't be saved: disk full", vm.Banner);
        Assert.Equal(PhenomenonMode.Off, services.Settings.Game.PhenomenonMode);

        vm.Packs[0].Options[0].IsOn = true;
        Assert.True(services.Settings.Options["one/extra"]);

        vm.NewGameCommand.Execute(null);
        var game = Assert.Single(_f.Started);
        Assert.Empty(game.State.PhenomenonPool); // the in-memory Off setting was used
    }

    [Fact]
    public void StartMenu_NewGame_NothingEnabled_ShowsReason()
    {
        OnePlayablePack(defaultEnabled: false);
        var vm = _f.Menu();
        vm.NewGameCommand.Execute(null);
        Assert.Equal("No cards are enabled — turn on at least one card set", vm.Banner);
        Assert.Empty(_f.Started);
        Assert.True(vm.NewGameCommand.CanExecute(null));
    }

    [Fact]
    public void StartMenu_NewGame_NoPacksAtAll_ShowsReason()
    {
        var vm = _f.Menu();
        vm.NewGameCommand.Execute(null);
        Assert.Equal("No cards are enabled — turn on at least one card set", vm.Banner);
        Assert.Empty(_f.Started);
    }

    [Fact]
    public void StartMenu_NewGame_OnePlayer_ShowsValidation()
    {
        OnePlayablePack();
        var vm = _f.Menu();
        vm.Players.NewName = "Ann";
        vm.Players.AddCommand.Execute(null);
        Assert.Equal(PlayersInvalid, vm.Players.Validation);

        vm.NewGameCommand.Execute(null);
        Assert.Equal(PlayersInvalid, vm.Banner);
        Assert.Empty(_f.Started);
    }

    [Fact]
    public void StartMenu_Players_DuplicatesBlanksAndTooMany_Invalid()
    {
        var p = _f.Menu().Players;
        Assert.Null(p.Validation); // none = no turn tracking
        p.NewName = "Ann";
        p.AddCommand.Execute(null);
        p.NewName = " ann ";
        p.AddCommand.Execute(null);
        Assert.Equal(PlayersInvalid, p.Validation); // duplicate, ignoring case and spaces
        p.Names[1].Name = "Bob";
        Assert.Null(p.Validation);
        p.Names[1].Name = "  ";
        Assert.Equal(PlayersInvalid, p.Validation);
        p.Names[1].Name = "Bob";
        for (var i = 3; i <= 12; i++)
        {
            p.NewName = "";
            p.AddCommand.Execute(null); // blank → "Player N"
        }
        Assert.Equal(12, p.Names.Count);
        Assert.Equal("Player 12", p.Names[11].Name);
        Assert.Null(p.Validation);
        Assert.False(p.AddCommand.CanExecute(null));
        p.AddCommand.Execute(null);
        Assert.Equal(12, p.Names.Count);
        p.RemoveCommand.Execute(p.Names[0]);
        Assert.Equal(11, p.Names.Count);
        Assert.True(p.AddCommand.CanExecute(null));

        // Removing a player then adding a blank name still picks a unique placeholder.
        var q = _f.Menu().Players;
        q.AddCommand.Execute(null);
        q.AddCommand.Execute(null);
        Assert.Equal(["Player 1", "Player 2"], q.Names.Select(n => n.Name));
        q.RemoveCommand.Execute(q.Names[0]);
        q.AddCommand.Execute(null);
        Assert.Equal(["Player 2", "Player 3"], q.Names.Select(n => n.Name));
        Assert.Null(q.Validation);
    }

    [Fact]
    public void StartMenu_Players_BlankAddAvoidsDuplicateOfEditedPlaceholderName()
    {
        var p = _f.Menu().Players;
        p.AddCommand.Execute(null);
        p.AddCommand.Execute(null);
        p.RemoveCommand.Execute(p.Names[0]); // leaves "Player 2"
        p.Names[0].Name = "Player 2 ";        // edited with trailing blank
        p.AddCommand.Execute(null);           // blank -> next placeholder must skip trimmed "Player 2"

        Assert.Equal(["Player 2 ", "Player 3"], p.Names.Select(n => n.Name));
        Assert.Null(p.Validation);
    }

    [Fact]
    public void StartMenu_NewGame_StartsGameWithPlayersInOrder()
    {
        OnePlayablePack();
        var vm = _f.Menu();
        foreach (var n in new[] { "Ann", "Bob", "Cy" })
        {
            vm.Players.NewName = n;
            vm.Players.AddCommand.Execute(null);
        }
        Assert.Equal("", vm.Players.NewName);
        vm.Players.MoveUpCommand.Execute(vm.Players.Names[2]);   // Ann, Cy, Bob
        vm.Players.MoveDownCommand.Execute(vm.Players.Names[0]); // Cy, Ann, Bob
        vm.Players.MoveUpCommand.Execute(vm.Players.Names[0]);   // no-op at top
        vm.Players.MoveDownCommand.Execute(vm.Players.Names[2]); // no-op at bottom

        vm.NewGameCommand.Execute(null);

        var game = Assert.Single(_f.Started);
        Assert.Equal(["Cy", "Ann", "Bob"], game.State.Turns!.Players);
        Assert.Equal("Cy", game.State.Turns.Active);
        Assert.NotEmpty(game.State.Active);
        Assert.Null(vm.Banner);
    }

    [Fact]
    public void StartMenu_NewGame_NoPlayers_NoTurnTracking()
    {
        OnePlayablePack();
        var vm = _f.Menu();
        vm.NewGameCommand.Execute(null);
        Assert.Null(Assert.Single(_f.Started).State.Turns);
    }

    [Fact]
    public void StartMenu_NewGame_HandsOverStartEvents()
    {
        OnePlayablePack();
        var vm = _f.Menu();
        vm.NewGameCommand.Execute(null);
        var events = Assert.Single(_f.StartEvents);
        Assert.NotEmpty(events);
        Assert.Contains(events, e => e is Core.Events.PlaneRevealed);
    }

    [Fact]
    public void StartMenu_NewGameTwice_OneGame()
    {
        OnePlayablePack();
        StartMenuViewModel? vm = null;
        var calls = 0;
        vm = _f.Menu(onStart: (_, _, _) =>
        {
            calls++;
            Assert.False(vm!.NewGameCommand.CanExecute(null));
            vm.NewGameCommand.Execute(null); // re-entrant click while the game is being created
        });

        vm.NewGameCommand.Execute(null);
        vm.NewGameCommand.Execute(null); // double click

        Assert.Equal(1, calls);
        Assert.False(vm.NewGameCommand.CanExecute(null));
    }

    [Fact]
    public void StartMenu_ReturnedFromGame_ReenablesNewGame_KeepsPlayers()
    {
        OnePlayablePack();
        var vm = _f.Menu();
        vm.Players.NewName = "Ann";
        vm.Players.AddCommand.Execute(null);
        vm.Players.NewName = "Bob";
        vm.Players.AddCommand.Execute(null);
        vm.NewGameCommand.Execute(null);
        Assert.False(vm.NewGameCommand.CanExecute(null));

        vm.ReturnedFromGame();

        Assert.True(vm.NewGameCommand.CanExecute(null));
        Assert.Equal(["Ann", "Bob"], vm.Players.Names.Select(n => n.Name));
        vm.NewGameCommand.Execute(null);
        Assert.Equal(2, _f.Started.Count);
    }

    [Fact]
    public void StartMenu_NewGame_Success_ClearsRefusalBanner()
    {
        OnePlayablePack();
        var vm = _f.Menu();
        vm.Players.NewName = "Ann";
        vm.Players.AddCommand.Execute(null);
        vm.NewGameCommand.Execute(null);
        Assert.Equal(PlayersInvalid, vm.Banner);

        vm.Players.NewName = "Bob";
        vm.Players.AddCommand.Execute(null);
        vm.NewGameCommand.Execute(null);

        Assert.Single(_f.Started);
        Assert.Null(vm.Banner); // shown again when the players come back to the menu
    }

    [Fact]
    public void StartMenu_NewGame_Success_KeepsPendingSaveError()
    {
        OnePlayablePack();
        var vm = _f.Menu();
        _f.Store.SaveError = new IOException("disk full");
        vm.DistanceReset = !vm.DistanceReset;
        vm.Players.NewName = "Ann";
        vm.Players.AddCommand.Execute(null);
        vm.NewGameCommand.Execute(null);
        Assert.Equal(PlayersInvalid, vm.Banner);

        vm.Players.RemoveCommand.Execute(vm.Players.Names[0]);
        vm.NewGameCommand.Execute(null);

        Assert.Single(_f.Started);
        Assert.Equal("Settings couldn't be saved: disk full", vm.Banner);
    }

    [Fact]
    public void StartMenu_SaveErrorBanner_ClearedOnNextSuccessfulSave()
    {
        OnePlayablePack();
        var vm = _f.Menu();
        _f.Store.SaveError = new IOException("disk full");
        vm.DistanceReset = !vm.DistanceReset;
        Assert.Equal("Settings couldn't be saved: disk full", vm.Banner);

        _f.Store.SaveError = null;
        vm.DistanceReset = !vm.DistanceReset;

        Assert.Null(vm.Banner);
    }

    [Fact]
    public void StartMenu_SuccessfulSave_ClearsStaleTransientBanner()
    {
        OnePlayablePack();
        var vm = _f.Menu();
        _f.Store.SaveError = new IOException("disk full");
        vm.DistanceReset = !vm.DistanceReset;
        Assert.Equal("Settings couldn't be saved: disk full", vm.Banner);

        _f.Links.Succeeds = false;
        vm.OpenModsFolderCommand.Execute(null);
        Assert.Equal("Couldn't open the mods folder", vm.Banner); // stale transient notice over the save error

        _f.Store.SaveError = null;
        _f.Links.Succeeds = true;
        vm.DistanceReset = !vm.DistanceReset;

        Assert.Null(vm.Banner);
    }

    [Fact]
    public void StartMenu_SuccessfulSave_KeepsOtherBanner()
    {
        OnePlayablePack();
        _f.WritePack(_f.User, "broken", "{ not json");
        var vm = _f.Menu();
        var startup = vm.Banner;
        Assert.NotNull(startup);

        vm.DistanceReset = !vm.DistanceReset;

        Assert.Equal(startup, vm.Banner);
    }

    [Fact]
    public void StartMenu_Reload_KeepsSaveErrorBanner()
    {
        OnePlayablePack();
        var vm = _f.Menu();
        _f.Store.SaveError = new IOException("disk full");
        vm.DistanceReset = !vm.DistanceReset;

        vm.ReloadPacksCommand.Execute(null);

        Assert.Equal("Settings couldn't be saved: disk full", vm.Banner);
    }

    [Fact]
    public void StartMenu_NewGame_DuplicateNames_ShowsValidation()
    {
        OnePlayablePack();
        var vm = _f.Menu();
        vm.Players.NewName = "Ann";
        vm.Players.AddCommand.Execute(null);
        vm.Players.NewName = "Ann2";
        vm.Players.AddCommand.Execute(null);
        vm.Players.Names[1].Name = "Ann";
        vm.NewGameCommand.Execute(null);
        Assert.Equal(PlayersInvalid, vm.Banner);
        Assert.Empty(_f.Started);
        Assert.True(vm.NewGameCommand.CanExecute(null));
    }

    [Fact]
    public void StartMenu_RandomFirst_RotatesOrder()
    {
        var random = new FixedRandom(2);
        var p = _f.Menu(random: random).Players;
        foreach (var n in new[] { "A", "B", "C", "D" })
        {
            p.NewName = n;
            p.AddCommand.Execute(null);
        }
        p.RandomFirstCommand.Execute(null);
        Assert.Equal(["C", "D", "A", "B"], p.Names.Select(x => x.Name));
        Assert.Equal([4], random.Bounds);
    }

    [Fact]
    public void StartMenu_RandomFirst_Seeded_IsReproducible()
    {
        static string[] Run(int seed, StartMenuFixture f)
        {
            var p = f.Menu(random: new Core.Randomness.SystemRandom(seed)).Players;
            foreach (var n in new[] { "A", "B", "C", "D", "E" })
            {
                p.NewName = n;
                p.AddCommand.Execute(null);
            }
            p.RandomFirstCommand.Execute(null);
            return p.Names.Select(x => x.Name).ToArray();
        }
        var first = Run(42, _f);
        Assert.Equal(first, Run(42, _f));
        var k = Array.IndexOf(first, "A");
        Assert.Equal(["A", "B", "C", "D", "E"], first.Skip(k).Concat(first.Take(k))); // a rotation, order kept
    }

    [Fact]
    public void StartMenu_ChanceSliders_OnlyInClassic()
    {
        var vm = _f.Menu();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.PhenomenonMode = PhenomenonMode.Classic;
        Assert.True(vm.ShowChanceSliders);
        foreach (var mode in new[] { PhenomenonMode.Off, PhenomenonMode.Official, PhenomenonMode.OnMap })
        {
            vm.PhenomenonMode = mode;
            Assert.False(vm.ShowChanceSliders);
        }
        Assert.Contains(nameof(StartMenuViewModel.ShowChanceSliders), changed);
        Assert.Equal(["Off", "Random chance (classic)", "In the deck (official)", "On the map (visible)"],
            vm.PhenomenonModes.Select(m => m.Label));
        vm.SelectedPhenomenonMode = vm.PhenomenonModes[3];
        Assert.Equal(PhenomenonMode.OnMap, vm.PhenomenonMode);
        vm.PhenomenonMode = PhenomenonMode.Classic;
        Assert.Same(vm.PhenomenonModes[1], vm.SelectedPhenomenonMode);
        vm.WalkChance = 30;
        Assert.Equal("30% chance of a random phenomenon when planeswalking", vm.WalkChanceText);
        vm.HellrideChance = 45;
        Assert.Equal("45% chance of a random phenomenon when hellriding", vm.HellrideChanceText);
    }

    [Fact]
    public void StartMenu_OpenModsFolder_CreatesAndOpensIt()
    {
        var vm = _f.Menu();
        Assert.False(Directory.Exists(_f.User));
        vm.OpenModsFolderCommand.Execute(null);
        Assert.True(Directory.Exists(_f.User));
        Assert.Equal(Path.GetFullPath(_f.User), Assert.Single(_f.Links.OpenedFolders));
        Assert.Empty(_f.Links.Opened);
        Assert.Null(vm.Banner);
    }

    [Fact]
    public void StartMenu_OpenModsFolder_LaunchFails_ShowsBanner()
    {
        var vm = _f.Menu();
        _f.Links.Succeeds = false;

        vm.OpenModsFolderCommand.Execute(null);

        Assert.Single(_f.Links.OpenedFolders);
        Assert.Equal("Couldn't open the mods folder", vm.Banner);
    }

    [Fact]
    public async Task StartMenu_OpenModsFolder_AsyncLaunchFails_ShowsBanner()
    {
        OnePlayablePack();
        var links = new DeferredFolderLinks();
        var vm = new StartMenuViewModel(_f.Services(), links, (_, _, _) => { }, _f.User, new Core.Randomness.SystemRandom(1));

        var open = vm.OpenModsFolderCommand.ExecuteAsync(null);
        await links.FolderStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Null(vm.Banner);
        links.Complete(false);
        await open.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Equal("Couldn't open the mods folder", vm.Banner);
    }

    [Fact]
    public async Task StartMenu_OpenModsFolder_LateFailure_DoesNotOverwriteNewerBanner()
    {
        OnePlayablePack();
        var links = new DeferredFolderLinks();
        var vm = new StartMenuViewModel(_f.Services(), links, (_, _, _) => { }, _f.User, new Core.Randomness.SystemRandom(1));

        var open = vm.OpenModsFolderCommand.ExecuteAsync(null);
        await links.FolderStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        _f.Store.SaveError = new IOException("disk full");
        vm.DistanceReset = !vm.DistanceReset;
        Assert.Equal("Settings couldn't be saved: disk full", vm.Banner);

        links.Complete(false);
        await open.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Equal("Settings couldn't be saved: disk full", vm.Banner);
    }

    private sealed class DeferredFolderLinks : ILinkOpener
    {
        private readonly TaskCompletionSource<bool> _folder = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource FolderStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<bool> OpenAsync(Uri uri) => Task.FromResult(true);

        public Task<bool> OpenFolderAsync(string path)
        {
            FolderStarted.TrySetResult();
            return _folder.Task;
        }

        public void Complete(bool opened) => _folder.TrySetResult(opened);
    }

    [Fact]
    public void StartMenu_ReloadPacks_PicksUpNewPacksAndFailures()
    {
        OnePlayablePack();
        var vm = _f.Menu();
        Assert.Single(vm.Packs);
        Assert.Empty(vm.Failures);
        _f.WritePack(_f.User, "two", StartMenuFixture.Pack("two"));
        _f.WritePack(_f.User, "bad", "{");
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.ReloadPacksCommand.Execute(null);

        Assert.Equal(["one", "two"], vm.Packs.Select(p => p.Id));
        Assert.Single(vm.Failures);
        Assert.Contains(nameof(StartMenuViewModel.Failures), changed);
        vm.Packs[1].Enabled = false; // new items are wired to saving
        Assert.False(_f.Store.Saved!.PackEnabled["two"]);
    }

    private const string NestedOptions = """
        , "options": [
          { "id": "parent", "label": "Parent option", "default": true },
          { "id": "child", "label": "Child option", "default": true, "parent": "parent" },
          { "id": "grandchild", "label": "Grandchild option", "default": true, "parent": "child" } ]
        """;

    [Fact]
    public void StartMenu_NestedOptions_DisableCascadeAndRestorePreservedValues()
    {
        _f.WritePack(_f.BuiltIn, "nested", StartMenuFixture.Pack("nested", extra: NestedOptions));
        var vm = _f.Menu();
        var pack = Assert.Single(vm.Packs);
        var parent = pack.Options.Single(o => o.Id == "parent");
        var child = pack.Options.Single(o => o.Id == "child");
        var grandchild = pack.Options.Single(o => o.Id == "grandchild");
        Assert.True(parent.IsEnabled && child.IsEnabled && grandchild.IsEnabled);
        Assert.Equal([0, 1, 2], new[] { parent.Depth, child.Depth, grandchild.Depth });

        parent.IsOn = false;
        Assert.True(parent.IsEnabled);
        Assert.False(child.IsEnabled);
        Assert.False(grandchild.IsEnabled);
        Assert.True(child.IsOn);
        Assert.True(grandchild.IsOn);
        Assert.False(_f.Store.Saved!.Options.ContainsKey("nested/child"));
        Assert.False(_f.Store.Saved.Options.ContainsKey("nested/grandchild"));

        parent.IsOn = true;
        Assert.True(parent.IsEnabled && child.IsEnabled && grandchild.IsEnabled);
        Assert.True(child.IsOn && grandchild.IsOn);

        child.IsOn = false;
        Assert.True(child.IsEnabled);
        Assert.False(grandchild.IsEnabled);
        Assert.True(grandchild.IsOn);

        child.IsOn = true;
        Assert.True(grandchild.IsEnabled);
        Assert.True(grandchild.IsOn);
    }

    [Fact]
    public void StartMenu_PackOff_DisablesOptionsAndSettings_PreservingValues()
    {
        _f.Store = new StartMenuFixture.FakeStore(new UserSettings
        {
            Options = new Dictionary<string, bool> { ["nested/child"] = true },
            PackSettings = new Dictionary<string, string> { ["nested/flag"] = "true" },
        });
        _f.WritePack(_f.BuiltIn, "nested", StartMenuFixture.Pack("nested", defaultEnabled: false,
            extra: NestedOptions + ", \"settings\": [ { \"id\": \"flag\", \"label\": \"A flag\", \"type\": \"bool\", \"default\": true } ]"));
        var vm = _f.Menu();
        var pack = Assert.Single(vm.Packs);
        var parent = pack.Options.Single(o => o.Id == "parent");
        var child = pack.Options.Single(o => o.Id == "child");
        var grandchild = pack.Options.Single(o => o.Id == "grandchild");
        var setting = Assert.Single(pack.Settings);
        Assert.False(pack.Enabled);
        Assert.All(pack.Options, o => Assert.False(o.IsEnabled));
        Assert.False(setting.IsEnabled);
        Assert.True(child.IsOn);
        Assert.True(setting.BoolValue);

        pack.Enabled = true;
        Assert.True(parent.IsEnabled && child.IsEnabled && grandchild.IsEnabled);
        Assert.True(setting.IsEnabled);
        Assert.True(child.IsOn);
        Assert.True(setting.BoolValue);

        pack.Enabled = false;
        Assert.All(pack.Options, o => Assert.False(o.IsEnabled));
        Assert.False(setting.IsEnabled);
        Assert.True(child.IsOn);
        Assert.True(setting.BoolValue);
    }

    [Fact]
    public void StartMenu_Banner_SummarisesStartupWarnings()
    {
        OnePlayablePack();
        Assert.Null(_f.Menu().Banner);
        _f.WritePack(_f.User, "bad", "{");
        _f.WritePack(_f.User, "bad2", "{");
        var banner = _f.Menu().Banner;
        Assert.NotNull(banner);
        Assert.StartsWith("bad: ", banner);
        Assert.EndsWith("(+1 more — see Card sets)", banner);
    }
}
