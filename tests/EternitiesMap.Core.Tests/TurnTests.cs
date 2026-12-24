using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.State;
using EternitiesMap.Core.Tests.TestSupport;
using static EternitiesMap.Core.Tests.TestSupport.TestCards;

namespace EternitiesMap.Core.Tests;

public class TurnTests
{
    private static readonly string[] Names = ["Ann", "Bo", "Cy"];

    private static Game Started(IReadOnlyList<string>? players, bool upkeep = false)
    {
        var up = B("counterOnUpkeep", ("amount", "1"), ("message", "{player}: {card} now {counters}"));
        var cards = Enumerable.Range(1, 12).Select(i => upkeep ? Plane($"p{i}", "c", up) : Plane($"p{i}"));
        var game = GameFactory.Create(cards, null, new Randomness.SystemRandom(1), players);
        Assert.True(game.Start().Ok);
        return game;
    }

    private static string Active(Game g) => g.State.Turns!.Active;

    [Fact]
    public void NextTurn_CyclesInOrder_WrapsAround()
    {
        var game = Started(Names);
        Assert.Equal("Ann", Active(game));
        var seen = new List<string>();
        for (var i = 0; i < 4; i++)
        {
            var r = game.NextTurn();
            Assert.True(r.Ok);
            var e = r.Events.OfType<TurnAdvanced>().Single();
            Assert.False(e.Extra);
            seen.Add(e.Player);
            Assert.Equal(e.Player, Active(game));
        }
        Assert.Equal(["Bo", "Cy", "Ann", "Bo"], seen);
    }

    // The starting plane is face up before turn 1, so the first player's upkeep applies to it.
    [Fact]
    public void Start_FiresTheFirstPlayersUpkeep()
    {
        var up = B("counterOnUpkeep", ("amount", "1"), ("message", "{player}: {card} now {counters}"));
        var game = GameFactory.Create(Enumerable.Range(1, 12).Select(i => Plane($"p{i}", "c", up)), null,
            new Randomness.SystemRandom(1), Names);
        var start = game.Start();
        Assert.True(start.Ok);
        Assert.Equal(new TurnAdvanced("Ann", false), start.Events.OfType<TurnAdvanced>().Single());
        Assert.Equal(1, game.State.GetCounters(game.State.Active.Single()));
        Assert.StartsWith("Ann:", start.Events.OfType<Reminder>().Single().Text);
        Assert.False(game.Undo().Ok); // the start itself is not an undo step
    }

    [Fact]
    public void Start_WithoutTracker_RunsNoUpkeep()
    {
        var up = B("counterOnUpkeep", ("amount", "1"));
        var game = GameFactory.Create(Enumerable.Range(1, 12).Select(i => Plane($"p{i}", "c", up)), null,
            new Randomness.SystemRandom(1), null);
        var start = game.Start();
        Assert.True(start.Ok);
        Assert.Empty(start.Events.OfType<TurnAdvanced>());
        Assert.Equal(0, game.State.GetCounters(game.State.Active.Single()));
    }

    [Fact]
    public void NextTurn_FiresUpkeep_OnAllActiveCards()
    {
        var game = Started(Names, upkeep: true);
        var a = game.State.Active.Single();
        var r = game.NextTurn();
        Assert.Equal(2, game.State.GetCounters(a)); // Ann's upkeep at the start, then Bo's
        var rem = r.Events.OfType<Reminder>().Single();
        Assert.Contains("Bo", rem.Text);
        game.NextTurn();
        Assert.Equal(3, game.State.GetCounters(a));
    }

    [Fact]
    public void NextTurn_FiresUpkeep_ForBothMergedCards()
    {
        var up = B("counterOnUpkeep", ("amount", "1"));
        var cards = Enumerable.Range(1, 12).Select(i => Plane($"u{i}", "c", up));
        var game = GameFactory.Create(cards, null, new Randomness.SystemRandom(1), Names);
        Assert.True(game.Start().Ok);
        var first = game.State.Active.Single();
        var second = game.State.Map[new Core.Geometry.Coord(1, 0)][0];
        Assert.True(game.State.RemoveFromCell(new Core.Geometry.Coord(1, 0), second));
        game.State.AddToCell(Core.Geometry.Coord.Origin, second);
        Assert.Equal(2, game.State.Active.Count);
        game.NextTurn();
        Assert.Equal(2, game.State.GetCounters(first)); // the start's upkeep and this one
        Assert.Equal(1, game.State.GetCounters(second));
    }

    [Fact]
    public void ExtraTurn_SamePlayerAgain_ThenOrderResumesFromThem()
    {
        var game = Started(Names);
        Assert.True(game.ExtraTurn().Ok);
        Assert.Equal("Ann", game.State.Turns!.NextOverride);
        var r = game.NextTurn();
        Assert.True(r.Events.OfType<TurnAdvanced>().Single().Extra);
        Assert.Equal("Ann", Active(game));
        Assert.Null(game.State.Turns.NextOverride);
        game.NextTurn();
        Assert.Equal("Bo", Active(game));
    }

    [Fact]
    public void ExtraTurn_OtherPlayer_ThenOrderResumesFromThem()
    {
        var game = Started(Names);
        Assert.True(game.ExtraTurn("Cy").Ok);
        Assert.True(game.NextTurn().Events.OfType<TurnAdvanced>().Single().Extra);
        Assert.Equal("Cy", Active(game));
        game.NextTurn();
        Assert.Equal("Ann", Active(game));
    }

    [Fact]
    public void ExtraTurn_And_SetActivePlayer_EmitEvents()
    {
        var game = Started(Names);
        Assert.Equal(new ExtraTurnGranted("Ann"), Assert.Single(game.ExtraTurn().Events));
        Assert.True(game.NextTurn().Ok); // consumes Ann's extra turn
        Assert.Equal(new ExtraTurnGranted("Cy"), Assert.Single(game.ExtraTurn(" Cy ").Events));
        Assert.Equal(new ActivePlayerSet("Bo"), Assert.Single(game.SetActivePlayer("Bo").Events));
    }

    [Fact]
    public void ExtraTurn_UnknownPlayer_Refused()
    {
        var game = Started(Names);
        var r = game.ExtraTurn("Zed");
        Assert.False(r.Ok);
        Assert.Equal("No player named Zed", r.Reason);
    }

    [Fact]
    public void SetActivePlayer_NoUpkeep()
    {
        var game = Started(Names, upkeep: true);
        var a = game.State.Active.Single();
        var r = game.SetActivePlayer("Cy");
        Assert.True(r.Ok);
        Assert.Equal("Cy", Active(game));
        Assert.Equal(1, game.State.GetCounters(a)); // only Ann's upkeep at the start
        Assert.Empty(r.Events.OfType<CountersChanged>());
        Assert.False(game.SetActivePlayer("Zed").Ok);
    }

    [Fact]
    public void RemovePlayer_Active_NextBecomesActive()
    {
        var game = Started(Names, upkeep: true);
        var a = game.State.Active.Single();
        game.NextTurn(); // Bo
        var r = game.RemovePlayer("Bo");
        Assert.True(r.Ok);
        Assert.Equal("Cy", Active(game));
        Assert.Equal(["Ann", "Cy"], game.State.Turns!.Players);
        Assert.Equal("Bo", r.Events.OfType<PlayerRemoved>().Single().Player);
        // Ruling 10: Cy's turn starts properly — TurnAdvanced after PlayerRemoved, then upkeep.
        Assert.Equal(new TurnAdvanced("Cy", false), r.Events.OfType<TurnAdvanced>().Single());
        Assert.True(r.Events.ToList().FindIndex(e => e is PlayerRemoved) < r.Events.ToList().FindIndex(e => e is TurnAdvanced));
        Assert.Equal(3, game.State.GetCounters(a)); // Ann's at the start, one from the NextTurn, one from Cy's upkeep
        Assert.Contains(r.Events, e => e is Reminder rem && rem.Text.StartsWith("Cy:"));
    }

    [Fact]
    public void RemovePlayer_NotActive_NoTurnChange_NoUpkeep()
    {
        var game = Started(Names, upkeep: true);
        var a = game.State.Active.Single();
        var r = game.RemovePlayer("Bo");
        Assert.True(r.Ok);
        Assert.Equal("Ann", Active(game));
        Assert.DoesNotContain(r.Events, e => e is TurnAdvanced);
        Assert.Equal(1, game.State.GetCounters(a)); // only Ann's upkeep at the start
    }

    [Fact]
    public void RemovePlayer_Active_OtherPlayersExtraTurnTakesOver()
    {
        var game = Started(Names, upkeep: true);
        game.ExtraTurn("Cy");
        var r = game.RemovePlayer("Ann");
        Assert.Equal(new TurnAdvanced("Cy", true), r.Events.OfType<TurnAdvanced>().Single());
        Assert.Equal("Cy", Active(game));
        Assert.Null(game.State.Turns!.NextOverride);
        game.NextTurn();
        Assert.Equal("Bo", Active(game));
    }

    [Fact]
    public void RemovePlayer_LastInOrder_Active_WrapsToFirst()
    {
        var game = Started(Names);
        game.SetActivePlayer("Cy");
        game.RemovePlayer("Cy");
        Assert.Equal("Ann", Active(game));
    }

    [Fact]
    public void RemovePlayer_ClearsOverride_WhenTheirs()
    {
        var game = Started(Names);
        game.ExtraTurn("Cy");
        game.RemovePlayer("Cy");
        Assert.Null(game.State.Turns!.NextOverride);
        game.NextTurn();
        Assert.Equal("Bo", Active(game));
    }

    [Fact]
    public void RemovePlayer_Last_Refused()
    {
        var game = Started(["Ann", "Bo"]);
        Assert.True(game.RemovePlayer("Bo").Ok);
        var r = game.RemovePlayer("Ann");
        Assert.False(r.Ok);
        Assert.Equal("Can't remove the last player", r.Reason);
        Assert.Equal(["Ann"], game.State.Turns!.Players);
    }

    [Fact]
    public void RemovePlayer_Unknown_Refused()
    {
        var game = Started(Names);
        Assert.Equal("No player named Zed", game.RemovePlayer("Zed").Reason);
    }

    [Fact]
    public void NextTurn_TrackerOff_Refused()
    {
        var game = Started(null);
        Assert.Null(game.State.Turns);
        Assert.Equal("Turn tracking is off", game.NextTurn().Reason);
        Assert.Equal("Turn tracking is off", game.NextTurnBlockedReason);
        Assert.False(game.ExtraTurn().Ok);
        Assert.False(game.SetActivePlayer("Ann").Ok);
        Assert.False(game.RemovePlayer("Ann").Ok);
    }

    [Fact]
    public void Pending_BlocksAllTurnActions()
    {
        var game = Started(Names);
        Assert.True(game.BeginWalk().Ok);
        Assert.Equal("Finish the current step first", game.NextTurnBlockedReason);
        foreach (var r in new[] { game.NextTurn(), game.ExtraTurn(), game.SetActivePlayer("Bo"), game.RemovePlayer("Bo") })
        {
            Assert.False(r.Ok);
            Assert.Equal("Finish the current step first", r.Reason);
        }
        Assert.Equal("Ann", Active(game));
    }

    private sealed class UpkeepWalk : global::EternitiesMap.Core.Behaviours.IBehaviour
    {
        public void OnUpkeep(global::EternitiesMap.Core.Behaviours.IBehaviourContext ctx, CardDef self) => ctx.RequestPlaneswalk();
    }

    [Fact]
    public void NextTurn_UpkeepSettingPending_StillOk()
    {
        var registry = global::EternitiesMap.Core.Behaviours.BehaviourRegistry.CreateDefault();
        registry.Register("testUpkeepWalk", _ => new UpkeepWalk());
        var cards = Enumerable.Range(1, 12).Select(i => Plane($"p{i}", null, B("testUpkeepWalk"))).ToList();
        var game = new Game(cards, new GameSettings(), new Randomness.SystemRandom(1), registry, new NoPackSettings(), Names);
        // The first player's upkeep runs at the start, so the forced planeswalk is already pending.
        Assert.True(game.Start().Ok);
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
        Assert.True(game.CancelWalk().Ok);

        var r = game.NextTurn();
        Assert.True(r.Ok);
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
    }

    private sealed class NoPackSettings : Settings.IPackSettings
    {
        public string? Get(string packId, string settingId) => null;
    }

    [Fact]
    public void PlayerNames_AreResolvedCaseInsensitively_EventsUseCanonicalName()
    {
        var game = Started(Names);
        var r = game.ExtraTurn("bO");
        Assert.True(r.Ok, r.Reason);
        Assert.Equal(new ExtraTurnGranted("Bo"), Assert.Single(r.Events));
        Assert.Equal("Bo", game.State.Turns!.NextOverride);
        var next = game.NextTurn();
        Assert.Equal(new TurnAdvanced("Bo", true), Assert.Single(next.Events.OfType<TurnAdvanced>()));
        Assert.Equal("Bo", Active(game));

        var set = game.SetActivePlayer("cY");
        Assert.True(set.Ok, set.Reason);
        Assert.Equal(new ActivePlayerSet("Cy"), Assert.Single(set.Events));
        Assert.Equal("Cy", Active(game));

        var remove = game.RemovePlayer("aNN");
        Assert.True(remove.Ok, remove.Reason);
        Assert.Equal(new PlayerRemoved("Ann"), Assert.Single(remove.Events.OfType<PlayerRemoved>()));
        Assert.Equal(["Bo", "Cy"], game.State.Turns!.Players);
        Assert.Equal("Cy", Active(game));

        Assert.Equal("No player named zed", game.ExtraTurn("zed").Reason);
        Assert.Equal("No player named zed", game.SetActivePlayer("zed").Reason);
        Assert.Equal("No player named zed", game.RemovePlayer("zed").Reason);
    }

    [Fact]
    public void ExtraTurn_WhenAlreadySet_Refused_StateUnchanged_NoUndoSnapshot()
    {
        var game = Started(Names);
        var before = game.State.Clone();
        Assert.True(game.ExtraTurn("bO").Ok);
        var withOverride = game.State.Clone();

        var r = game.ExtraTurn("Cy");

        Assert.False(r.Ok);
        Assert.Equal("An extra turn is already set for Bo", r.Reason);
        Assert.Empty(r.Events);
        GameStateAssert.Equal(withOverride, game.State);
        Assert.True(game.Undo().Ok);
        GameStateAssert.Equal(before, game.State);
        Assert.Equal("Nothing to undo", game.UndoBlockedReason);
    }

    [Fact]
    public void ExtraTurn_DefaultPlayer_WhenAlreadySet_NamesCurrentOverride()
    {
        var game = Started(Names);
        Assert.True(game.ExtraTurn().Ok);
        var r = game.ExtraTurn("Bo");
        Assert.False(r.Ok);
        Assert.Equal("An extra turn is already set for Ann", r.Reason);
        Assert.Equal("Ann", game.State.Turns!.NextOverride);
    }

    [Fact]
    public void PlayersSnapshot_DoesNotChangeWhenRosterChanges()
    {
        var game = Started(Names);
        var players = game.State.Turns!.Players;
        var mutable = Assert.IsAssignableFrom<IList<string>>(players);
        Assert.True(mutable.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => mutable.Add("Dee"));

        Assert.True(game.RemovePlayer("Cy").Ok);

        Assert.Equal(Names, players);
        Assert.Equal(["Ann", "Bo"], game.State.Turns.Players);
    }

    [Fact]
    public void PlayerNames_AreTrimmedBeforeLookup()
    {
        var game = Started(Names);
        Assert.True(game.ExtraTurn(" Cy ").Ok);
        Assert.Equal("Cy", game.State.Turns!.NextOverride);
        Assert.True(game.SetActivePlayer(" Bo ").Ok);
        Assert.Equal("Bo", Active(game));
        Assert.True(game.RemovePlayer(" Cy ").Ok);
        Assert.Equal(["Ann", "Bo"], game.State.Turns.Players);
    }

    [Fact]
    public void Constructor_RejectsOnePlayer_And13Players()
    {
        Assert.Throws<GameSetupException>(() => Started(["solo"]));
        Assert.Throws<GameSetupException>(() => Started([.. Enumerable.Range(1, 13).Select(i => $"P{i}")]));
        Assert.Throws<GameSetupException>(() => Started([]));
        Assert.NotNull(Started([.. Enumerable.Range(1, 12).Select(i => $"P{i}")]).State.Turns);
        Assert.NotNull(Started(["a", "b"]).State.Turns);
    }

    [Fact]
    public void Constructor_RejectsDuplicateOrBlankNames_AndTrims()
    {
        Assert.Throws<GameSetupException>(() => Started(["Ann", "Ann"]));
        Assert.Throws<GameSetupException>(() => Started(["Ann", "ann"]));
        Assert.Throws<GameSetupException>(() => Started(["Ann", " "]));
        Assert.Throws<GameSetupException>(() => Started(["Ann", ""]));
        var g = Started([" Ann ", "Bo"]);
        Assert.Equal("Ann", Active(g));
    }

    [Fact]
    public void Clone_IsIndependent()
    {
        var game = Started(Names);
        game.ExtraTurn("Bo");
        var clone = game.State.Clone();
        Assert.NotSame(game.State.Turns, clone.Turns);
        game.NextTurn();
        game.RemovePlayer("Cy");
        Assert.Equal("Ann", clone.Turns!.Active);
        Assert.Equal("Bo", clone.Turns.NextOverride);
        Assert.Equal(Names, clone.Turns.Players);
        clone.Turns.SetActive("Cy");
        Assert.Equal("Bo", Active(game));
    }

    [Fact]
    public void ActivePlayer_InContext_IsTrackerActive()
    {
        var game = Started(Names);
        Assert.Equal("Ann", game.CreateContext([]).ActivePlayer);
        Assert.Null(Started(null).CreateContext([]).ActivePlayer);
    }
}
