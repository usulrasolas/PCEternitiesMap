using EternitiesMap.Core.Events;
using EternitiesMap.Core.Geometry;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.State;
using EternitiesMap.Core.Tests.TestSupport;
using static EternitiesMap.Core.Tests.TestSupport.TestCards;

namespace EternitiesMap.Core.Tests;

public class UndoTests
{
    private static readonly string[] Names = ["Ann", "Bo", "Cy"];
    private static readonly Coord NorthEast = new(1, 1);

    private static List<CardDef> Planes(int n, params BehaviourDef[] b) =>
        Enumerable.Range(1, n).Select(i => Plane($"p{i}", "c", b)).ToList();

    private static Game Started(IEnumerable<CardDef> cards, GameSettings? settings = null,
        IReadOnlyList<string>? players = null, Randomness.IRandom? random = null)
    {
        var game = GameFactory.Create(cards, settings, random ?? new Randomness.SystemRandom(1), players);
        Assert.True(game.Start().Ok);
        return game;
    }

    [Fact]
    public void Undo_Walk_RestoresMapDeckCounters()
    {
        var game = Started(Planes(20));
        var before = game.State.Clone();
        Assert.True(game.BeginWalk().Ok);
        var begun = game.State.Clone();
        Assert.True(game.WalkTo(new Coord(1, 0)).Ok);

        var r = game.Undo();
        Assert.True(r.Ok);
        Assert.Equal(new UndoPerformed("Planeswalk"), Assert.Single(r.Events));
        GameStateAssert.Equal(begun, game.State);
        Assert.Equal(new UndoPerformed("Begin planeswalk"), Assert.Single(game.Undo().Events));
        GameStateAssert.Equal(before, game.State);
        Assert.Equal("Nothing to undo", game.UndoBlockedReason);
    }

    [Fact]
    public void Undo_AdjustCounter_Restores_AndZeroDeltaPushesNothing()
    {
        var game = Started(Planes(20));
        var card = game.State.Active.Single();
        Assert.True(game.AdjustCounter(card.Id, 0).Ok);
        Assert.Equal("Nothing to undo", game.UndoBlockedReason);
        game.AdjustCounter(card.Id, 3);
        Assert.Equal(3, game.State.GetCounters(card));
        game.Undo();
        Assert.Equal(0, game.State.GetCounters(card));
    }

    [Fact]
    public void Undo_NextTurn_RestoresActivePlayerAndUpkeepCounters()
    {
        var up = B("counterOnUpkeep", ("amount", "1"));
        var game = Started(Planes(12, up), null, Names);
        var card = game.State.Active.Single();
        game.ExtraTurn("Cy");
        var before = game.State.Clone();

        Assert.True(game.NextTurn().Ok);
        Assert.Equal("Cy", game.State.Turns!.Active);
        Assert.Equal(2, game.State.GetCounters(card)); // the start's upkeep and Cy's

        Assert.True(game.Undo().Ok);
        Assert.Equal("Ann", game.State.Turns!.Active);
        Assert.Equal("Cy", game.State.Turns.NextOverride);
        Assert.Equal(1, game.State.GetCounters(card));
        GameStateAssert.Equal(before, game.State);
    }

    [Fact]
    public void Undo_AfterPhenomenonPickWalk_RestoresExactState()
    {
        var pick = Phenomenon("pick", B("phenomenonPickToTop", ("reveal", "3")));
        var cards = Planes(12).Append(pick).ToList();
        var settings = new GameSettings { PhenomenonMode = PhenomenonMode.Classic, PhenomenonWalkChance = 0, PhenomenonHellrideChance = 25 };
        var identity = Enumerable.Range(1, 11).Reverse();
        var game = Started(cards, settings, null, new ScriptedRandom([.. identity, 0, 0]));

        Assert.True(game.BeginWalk().Ok);
        var snapshot = game.State.Clone(); // before WalkTo
        Assert.True(game.WalkTo(NorthEast).Ok);
        var pending = Assert.IsType<PickOne>(game.State.Pending);
        var beforeChoose = game.State.Clone();
        Assert.NotNull(game.State.Walk);

        Assert.True(game.Choose(pending.Options[1].Id).Ok);
        Assert.Null(game.State.Pending);

        Assert.True(game.Undo().Ok);
        GameStateAssert.Equal(beforeChoose, game.State);
        Assert.IsType<PickOne>(game.State.Pending);

        Assert.True(game.Undo().Ok);
        GameStateAssert.Equal(snapshot, game.State);
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
    }

    [Fact]
    public void Undo_KeepsStateInstance_AndEnginesStillWork()
    {
        var game = Started(Planes(20));
        var state = game.State;
        game.BeginWalk();
        game.WalkTo(new Coord(1, 0));
        game.Undo();
        game.Undo();
        Assert.Same(state, game.State);
        Assert.True(game.BeginWalk().Ok);
        Assert.True(game.WalkTo(new Coord(0, 1)).Ok);
    }

    [Fact]
    public void Undo_RefusedActionPushesNothing()
    {
        var game = Started(Planes(20));
        Assert.False(game.WalkTo(new Coord(1, 0)).Ok); // not walking
        Assert.False(game.AdjustCounter("nope", 1).Ok);
        Assert.False(game.Choose("x").Ok);
        Assert.False(game.NextTurn().Ok); // tracker off
        Assert.Equal("Nothing to undo", game.UndoBlockedReason);
    }

    [Fact]
    public void Undo_StartIsNotUndoable_AndUndoIsNotUndoable()
    {
        var game = Started(Planes(20));
        Assert.False(game.Undo().Ok);
        var card = game.State.Active.Single();
        game.AdjustCounter(card.Id, 1);
        game.AdjustCounter(card.Id, 1);
        game.Undo();
        Assert.Equal(1, game.State.GetCounters(card));
        game.Undo();
        Assert.Equal(0, game.State.GetCounters(card));
        Assert.False(game.Undo().Ok);
    }

    [Fact]
    public void Undo_DepthCappedAt20()
    {
        var game = Started(Planes(20));
        var card = game.State.Active.Single();
        for (var i = 0; i < 25; i++) Assert.True(game.AdjustCounter(card.Id, 1).Ok);
        for (var i = 0; i < 20; i++) Assert.True(game.Undo().Ok);
        Assert.Equal(5, game.State.GetCounters(card));
        var r = game.Undo();
        Assert.False(r.Ok);
        Assert.Equal("Nothing to undo", r.Reason);
    }

    [Fact]
    public void Undo_DescribesTheUndoneAction()
    {
        var reveal = B("chaosRevealResolve", ("count", "1"));
        var game = Started(Planes(20, reveal), null, Names);
        var card = game.State.Active.Single();

        string Undone(ActionResult action)
        {
            Assert.True(action.Ok, action.Reason);
            var r = game.Undo();
            Assert.True(r.Ok, r.Reason);
            return Assert.IsType<UndoPerformed>(Assert.Single(r.Events)).Description;
        }

        Assert.Equal("Counter change", Undone(game.AdjustCounter(card.Id, 1)));
        Assert.Equal("Next turn", Undone(game.NextTurn()));
        Assert.Equal("Extra turn", Undone(game.ExtraTurn()));
        Assert.Equal("Set active player", Undone(game.SetActivePlayer("Bo")));
        Assert.Equal("Remove player", Undone(game.RemovePlayer("Cy")));
        Assert.Equal("Begin planeswalk", Undone(game.BeginWalk()));

        Assert.True(game.BeginWalk().Ok);
        Assert.Equal("Cancel planeswalk", Undone(game.CancelWalk()));
        Assert.Equal("Planeswalk", Undone(game.WalkTo(new Coord(1, 0))));
        Assert.True(game.CancelWalk().Ok);

        Assert.Equal("Chaos", Undone(game.RollChaos()));
        Assert.True(game.RollChaos().Ok);
        Assert.Equal("Choice", Undone(game.Choose("done")));
    }

    [Fact]
    public void Undo_Empty_Refused()
    {
        var game = Started(Planes(20));
        var r = game.Undo();
        Assert.False(r.Ok);
        Assert.Equal("Nothing to undo", r.Reason);
        Assert.Empty(r.Events);
    }

    [Fact]
    public void Undo_RollChaos_AndPendingRestored()
    {
        var reveal = B("chaosRevealResolve", ("count", "2"));
        var game = Started(Planes(20, reveal));
        var before = game.State.Clone();
        var r = game.RollChaos();
        Assert.True(r.Ok, r.Reason);
        game.Undo();
        GameStateAssert.Equal(before, game.State);
    }

    [Fact]
    public void Undo_ExtraTurn_RestoresTurnsAndOverride()
    {
        var up = B("counterOnUpkeep", ("amount", "1"));
        var game = Started(Planes(12, up), null, Names);
        var card = game.State.Active.Single();
        var before = game.State.Clone();

        Assert.True(game.ExtraTurn("bo").Ok);
        Assert.Equal("Bo", game.State.Turns!.NextOverride);
        Assert.Equal(1, game.State.GetCounters(card)); // only the start's upkeep: granting an extra turn runs none

        Assert.True(game.Undo().Ok);
        GameStateAssert.Equal(before, game.State);
        Assert.Null(game.State.Turns!.NextOverride);
        Assert.Equal("Ann", game.State.Turns.Active);
        Assert.Equal(1, game.State.GetCounters(card));
    }

    [Fact]
    public void Undo_SetActivePlayer_RestoresTurnsAndUpkeepState()
    {
        var up = B("counterOnUpkeep", ("amount", "1"));
        var game = Started(Planes(12, up), null, Names);
        var card = game.State.Active.Single();
        Assert.True(game.NextTurn().Ok); // Bo active, upkeep gives 1 counter
        var before = game.State.Clone();

        Assert.True(game.SetActivePlayer("cY").Ok);
        Assert.Equal("Cy", game.State.Turns!.Active);
        Assert.Equal(2, game.State.GetCounters(card));

        Assert.True(game.Undo().Ok);
        GameStateAssert.Equal(before, game.State);
        Assert.Equal("Bo", game.State.Turns!.Active);
        Assert.Equal(2, game.State.GetCounters(card));
    }

    [Fact]
    public void Undo_RemovePlayer_RestoresRosterOverrideAndUpkeepState()
    {
        var up = B("counterOnUpkeep", ("amount", "1"));
        var game = Started(Planes(12, up), null, Names);
        var card = game.State.Active.Single();
        Assert.True(game.ExtraTurn("Cy").Ok);
        var before = game.State.Clone();

        var r = game.RemovePlayer("bO");

        Assert.True(r.Ok, r.Reason);
        Assert.Equal(["Ann", "Cy"], game.State.Turns!.Players);
        Assert.Equal("Ann", game.State.Turns.Active);
        Assert.Equal("Cy", game.State.Turns.NextOverride);
        Assert.Equal(1, game.State.GetCounters(card)); // only the start's upkeep: Bo was not active, no turn started

        Assert.True(game.Undo().Ok);
        GameStateAssert.Equal(before, game.State);
        Assert.Equal(Names, game.State.Turns!.Players);
        Assert.Equal("Ann", game.State.Turns.Active);
        Assert.Equal("Cy", game.State.Turns.NextOverride);
        Assert.Equal(1, game.State.GetCounters(card));
    }

    [Fact]
    public void Undo_RemoveActivePlayerWithOverride_RestoresTurnOverrideAndUpkeep()
    {
        var up = B("counterOnUpkeep", ("amount", "1"));
        var game = Started(Planes(12, up), null, Names);
        var card = game.State.Active.Single();
        Assert.True(game.NextTurn().Ok); // Bo active, upkeep 1
        Assert.True(game.ExtraTurn("Cy").Ok);
        var before = game.State.Clone();

        var r = game.RemovePlayer("bo");

        Assert.True(r.Ok, r.Reason);
        Assert.Equal("Cy", game.State.Turns!.Active);
        Assert.Null(game.State.Turns.NextOverride);
        Assert.Equal(["Ann", "Cy"], game.State.Turns.Players);
        Assert.Equal(new TurnAdvanced("Cy", true), r.Events.OfType<TurnAdvanced>().Single());
        Assert.Equal(3, game.State.GetCounters(card)); // Cy's upkeep ran

        Assert.True(game.Undo().Ok);
        GameStateAssert.Equal(before, game.State);
        Assert.Equal("Bo", game.State.Turns!.Active);
        Assert.Equal("Cy", game.State.Turns.NextOverride);
        Assert.Equal(Names, game.State.Turns.Players);
        Assert.Equal(2, game.State.GetCounters(card));
    }

    [Fact]
    public void Undo_NoOpActions_PushNothing()
    {
        var game = Started(Planes(20), null, Names);
        Assert.True(game.RollChaos().Ok); // plain plane: only the manual-chaos event, no state change
        Assert.Equal("Nothing to undo", game.UndoBlockedReason);
        Assert.True(game.SetActivePlayer("Ann").Ok); // already active
        Assert.Equal("Nothing to undo", game.UndoBlockedReason);
    }
}

public class UndoFailureTests
{
    private sealed class ThrowOnChaos : Core.Behaviours.IBehaviour
    {
        public void OnChaos(Core.Behaviours.IBehaviourContext ctx, CardDef self) => throw new InvalidOperationException("boom");
    }

    [Fact]
    public void Undoable_ActionThrows_StateRestored_ExceptionPropagates_NoSnapshot()
    {
        var registry = Core.Behaviours.BehaviourRegistry.CreateDefault();
        registry.Register("throwOnChaos", _ => new ThrowOnChaos());
        // The counter is added before the throw, so the state really changes mid-action.
        BehaviourDef[] b = [B("counterOnChaos", ("amount", "2")), B("throwOnChaos")];
        var cards = Enumerable.Range(1, 12).Select(i => Plane($"p{i}", "c", b));
        var game = GameFactory.Create(cards, null, new Randomness.SystemRandom(1), registry: registry);
        Assert.True(game.Start().Ok);
        var before = game.State.Clone();

        var ex = Assert.Throws<Core.Behaviours.BehaviourFailedException>(() => game.RollChaos());
        Assert.Equal("boom", Assert.IsType<InvalidOperationException>(ex.InnerException).Message);
        GameStateAssert.Equal(before, game.State);
        Assert.Equal(0, game.State.GetCounters(game.State.Active.Single()));
        Assert.Equal("Nothing to undo", game.UndoBlockedReason);
    }
}
