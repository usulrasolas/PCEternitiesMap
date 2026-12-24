using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Core.Tests.TestSupport;
using static EternitiesMap.Core.Tests.TestSupport.TestCards;

namespace EternitiesMap.Core.Tests;

/// <summary>A card whose behaviour throws is switched off for the rest of the game, and the action is put back.</summary>
public class QuarantineTests
{
    /// <summary>Shuffles keep the given order: cards[0] starts at the origin, cards[1..4] around it.</summary>
    private sealed class KeepOrder : IRandom
    {
        public int NextInt(int maxExclusive) => maxExclusive - 1;
    }

    private sealed class Boom(string hook) : IBehaviour
    {
        public void OnChaos(IBehaviourContext ctx, CardDef self) => ThrowOn("chaos");
        public void OnEnterActive(IBehaviourContext ctx, CardDef self) => ThrowOn("enter");
        public void OnCounterChanged(IBehaviourContext ctx, CardDef self, int from, int to) => ThrowOn("counter");
        public int RequiredDeckCards => hook == "required" ? throw new InvalidOperationException("boom in required") : 0;

        private void ThrowOn(string name)
        {
            if (hook == name) throw new InvalidOperationException("boom in " + name);
        }
    }

    /// <summary>Chaos puts five counters on the card named p2, wherever it is on the map.</summary>
    private sealed class PokeP2 : IBehaviour
    {
        public void OnChaos(IBehaviourContext ctx, CardDef self) =>
            ctx.SetCounters(ctx.State.Map.Values.SelectMany(c => c).Single(c => c.Id == "test:p2"), 5);
    }

    private static Game Create(IEnumerable<CardDef> cards, IRandom? random = null)
    {
        var registry = BehaviourRegistry.CreateDefault();
        foreach (var hook in new[] { "chaos", "enter", "counter", "required" })
            registry.Register("boom-" + hook, _ => new Boom(hook));
        registry.Register("pokeP2", _ => new PokeP2());
        return GameFactory.Create(cards, new GameSettings { PhenomenonMode = PhenomenonMode.Off }, random ?? new KeepOrder(),
            registry: registry);
    }

    private static IEnumerable<CardDef> Plain(int from, int count) =>
        Enumerable.Range(from, count).Select(i => Plane($"p{i}"));

    private static readonly BehaviourDef AddTwoOnChaos = B("counterOnChaos", ("amount", "2"));

    private static Game StartedWithBrokenChaos()
    {
        // The counter is added before the throw, so the state really changes mid-action.
        var game = Create([Plane("p1", "c", AddTwoOnChaos, B("boom-chaos")), Plane("p2", "c", AddTwoOnChaos), .. Plain(3, 10)]);
        Assert.True(game.Start().Ok);
        return game;
    }

    [Fact]
    public void BehaviourThrows_TheExceptionNamesTheCardAndHook_KeepsTheCause_AndTheStateIsPutBack()
    {
        var game = StartedWithBrokenChaos();
        var before = game.State.Clone();
        var p1 = game.State.Active.Single();

        var ex = Assert.Throws<BehaviourFailedException>(() => game.RollChaos());

        Assert.Equal(p1, ex.Card);
        Assert.Equal("OnChaos", ex.Hook);
        Assert.Equal("boom in chaos", Assert.IsType<InvalidOperationException>(ex.InnerException).Message);
        Assert.Contains("p1", ex.Message);
        Assert.Contains("boom in chaos", ex.Message);
        GameStateAssert.Equal(before, game.State);
        Assert.Equal("Nothing to undo", game.UndoBlockedReason);
        Assert.Equal([p1], game.Quarantined);
        Assert.True(game.IsQuarantined(p1));
    }

    [Fact]
    public void QuarantinedCard_TheSameActionNowWorks_AndNoneOfItsBehavioursRun()
    {
        var game = StartedWithBrokenChaos();
        var p1 = game.State.Active.Single();
        Assert.Throws<BehaviourFailedException>(() => game.RollChaos());

        var again = game.RollChaos();

        Assert.True(again.Ok);
        Assert.Equal(0, game.State.GetCounters(p1)); // its working behaviour is off too: the card is a plain card now
        // Nothing automated: the players are shown the card (its stand-in) to resolve by hand.
        Assert.False(Assert.Single(again.Events.OfType<ChaosRolled>()).Automated);
    }

    [Fact]
    public void QuarantinedCard_OtherCardsStillWork()
    {
        var game = StartedWithBrokenChaos();
        Assert.Throws<BehaviourFailedException>(() => game.RollChaos());
        var p2At = game.State.Map.Single(kv => kv.Value.Any(c => c.Id == "test:p2")).Key;

        Assert.True(game.BeginWalk().Ok);
        Assert.True(game.WalkTo(p2At).Ok);
        Assert.True(game.RollChaos().Ok);

        var p2 = game.State.Active.Single();
        Assert.Equal("test:p2", p2.Id);
        Assert.Equal(2, game.State.GetCounters(p2));
        Assert.False(game.IsQuarantined(p2));
    }

    [Fact]
    public void QuarantinedCard_UndoDoesNotBringItBack()
    {
        var game = StartedWithBrokenChaos();
        var p1 = game.State.Active.Single();
        Assert.True(game.AdjustCounter(p1.Id, 1).Ok);
        Assert.Throws<BehaviourFailedException>(() => game.RollChaos());

        Assert.True(game.Undo().Ok); // back to before the counter change, i.e. before the failure

        Assert.True(game.IsQuarantined(p1));
        Assert.True(game.RollChaos().Ok);
    }

    [Fact]
    public void FailureInsideAnotherCardsHook_BelongsToTheInnermostCard()
    {
        // p1's chaos changes p2's counters; p2's counter hook is the one that throws.
        var game = Create([Plane("p1", null, B("pokeP2")), Plane("p2", "c", B("boom-counter")), .. Plain(3, 10)]);
        Assert.True(game.Start().Ok);

        var ex = Assert.Throws<BehaviourFailedException>(() => game.RollChaos());

        Assert.Equal("test:p2", ex.Card.Id);
        Assert.Equal("OnCounterChanged", ex.Hook);
        Assert.Equal(["test:p2"], game.Quarantined.Select(c => c.Id));
        // p1 is fine: its chaos now goes through, with p2's hook switched off.
        Assert.True(game.RollChaos().Ok);
        Assert.Equal(5, game.State.GetCounters(ex.Card));
    }

    [Fact]
    public void FailureWhileStarting_IsPutBack_AndStartingAgainGetsPastTheCard()
    {
        var game = Create([Plane("p1", null, B("boom-enter")), .. Plain(2, 12)]);

        var ex = Assert.Throws<BehaviourFailedException>(() => game.Start());

        Assert.Equal("OnEnterActive", ex.Hook);
        Assert.Empty(game.State.Map);
        Assert.Equal(["test:p1"], game.Quarantined.Select(c => c.Id));
        Assert.True(game.Start().Ok);
        Assert.Equal("test:p1", game.State.Active.Single().Id); // still the starting plane, as a plain card
    }

    [Fact]
    public void FailingRequirement_IsAttributedToo_AndReadsAsNoRequirementOnceOff()
    {
        var game = Create([Plane("p1", null, B("boom-required")), .. Plain(2, 12)]);
        Assert.True(game.Start().Ok);

        // Read to draw the Chaos button, outside any action: it must not throw, and must leave the button enabled,
        // or the roll that switches the card off could never be made.
        Assert.Null(game.ChaosBlockedReason);
        Assert.Empty(game.Quarantined);

        var ex = Assert.Throws<BehaviourFailedException>(() => game.RollChaos());

        Assert.Equal("RequiredDeckCardsForChaos", ex.Hook);
        Assert.Equal(["test:p1"], game.Quarantined.Select(c => c.Id));
        Assert.Null(game.ChaosBlockedReason); // what rolling chaos asks; it reads RequiredDeckCards by default
        Assert.True(game.RollChaos().Ok);
    }

    [Fact]
    public void ExceptionThatIsNotACardsBehaviour_SwitchesNothingOff()
    {
        // The random source runs dry during the shuffle: an engine-level failure, no card to blame.
        var game = Create([.. Plain(1, 12)], new ScriptedRandom());

        Assert.Throws<InvalidOperationException>(() => game.Start());

        Assert.Empty(game.Quarantined);
        Assert.Empty(game.State.Map);
    }
}
