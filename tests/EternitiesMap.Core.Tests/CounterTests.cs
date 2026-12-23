using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Geometry;
using EternitiesMap.Core.Tests.TestSupport;

namespace EternitiesMap.Core.Tests;

public class CounterTests
{
    private static Game Started(int n, GameSettings? s = null)
    {
        var cards = Enumerable.Range(1, n).Select(i => TestCards.Plane($"p{i}"));
        var game = GameFactory.Create(cards, s, new Randomness.SystemRandom(1));
        Assert.True(game.Start().Ok);
        return game;
    }

    private static void Walk(Game g, Coord t)
    {
        Assert.True(g.BeginWalk().Ok);
        Assert.True(g.WalkTo(t).Ok);
    }

    [Theory]
    [InlineData("counterOnChaos")]
    [InlineData("counterOnUpkeep")]
    [InlineData("counterOnEnter")]
    [InlineData("thresholdPlaneswalk")]
    [InlineData("onLeaveReset")]
    [InlineData("onLeaveReminder")]
    public void CardDef_UsesCounters_FromCounterBehaviours(string type)
    {
        var card = new CardDef("test:c", "C", CardKind.Plane, null, [new BehaviourDef(type, new Dictionary<string, string>())]);
        Assert.True(card.UsesCounters);
    }

    [Fact]
    public void CardDef_UsesCounters_FromCounterNameOnly_NotOtherBehaviours()
    {
        Assert.True(TestCards.Plane("c", "charge").UsesCounters);
        Assert.False(TestCards.Plane("plain").UsesCounters);
        var other = new CardDef("test:o", "O", CardKind.Plane, null, [new BehaviourDef("chaosReminder", new Dictionary<string, string>())]);
        Assert.False(other.UsesCounters);
    }

    [Theory]
    [InlineData("chaosReminder", "roll at {counters}")]
    [InlineData("chaosReminder", "roll at {counterName}")]
    [InlineData("chaosPlaneswalkThenChaos", "walk at {counters}")]
    [InlineData("chaosPlaneswalkThenChaos", "walk at {counterName}")]
    public void CardDef_UsesCounters_FromPlaceholderInBehaviourParams(string type, string message)
    {
        var card = new CardDef("test:c", "C", CardKind.Plane, null,
            [new BehaviourDef(type, new Dictionary<string, string> { ["message"] = message })]);
        Assert.True(card.UsesCounters);
    }

    [Fact]
    public void CardDef_UsesCounters_EmptyParamChaosReminder_StaysFalse()
    {
        var card = new CardDef("test:c", "C", CardKind.Plane, null,
            [new BehaviourDef("chaosReminder", new Dictionary<string, string>())]);
        Assert.False(card.UsesCounters);
    }

    [Fact]
    public void CardDef_UsesCounters_BehaviourMessageWithoutCounterPlaceholders_StaysFalse()
    {
        var card = new CardDef("test:c", "C", CardKind.Plane, null,
            [new BehaviourDef("chaosReminder", new Dictionary<string, string> { ["message"] = "{card} does a thing" })]);
        Assert.False(card.UsesCounters);
    }

    [Fact]
    public void AdjustCounter_ChangesAndEmits()
    {
        var game = Started(10);
        var card = game.State.Active[0];
        var r = game.AdjustCounter(card.Id, 2);
        Assert.True(r.Ok);
        Assert.Equal(2, game.State.GetCounters(card));
        var e = Assert.Single(r.Events.OfType<CountersChanged>());
        Assert.Equal((card, 0, 2), (e.Card, e.From, e.To));
        game.AdjustCounter(card.Id, 1);
        Assert.Equal(3, game.State.GetCounters(card));
    }

    [Fact]
    public void AdjustCounter_AllowsNegative()
    {
        var game = Started(10);
        var card = game.State.Map[new Coord(1, 0)][0];
        var r = game.AdjustCounter(card.Id, -3);
        Assert.True(r.Ok);
        Assert.Equal(-3, game.State.GetCounters(card));
        Assert.Equal(-3, r.Events.OfType<CountersChanged>().Single().To);
    }

    [Fact]
    public void AdjustCounter_SaturatesInsteadOfWrapping()
    {
        var g = Started(10);
        var id = g.State.Active.Single().Id;
        Assert.True(g.AdjustCounter(id, int.MaxValue).Ok);
        Assert.True(g.AdjustCounter(id, int.MaxValue).Ok);
        Assert.Equal(int.MaxValue, g.State.GetCounters(g.State.Active.Single()));
        Assert.True(g.AdjustCounter(id, int.MinValue).Ok);
        Assert.True(g.AdjustCounter(id, int.MinValue).Ok);
        Assert.True(g.AdjustCounter(id, int.MinValue).Ok);
        Assert.Equal(int.MinValue, g.State.GetCounters(g.State.Active.Single()));
    }

    [Fact]
    public void AdjustCounter_RefusedOffMap()
    {
        var game = Started(10);
        var inDeck = game.State.Deck.Peek()!;
        var r = game.AdjustCounter(inDeck.Id, 1);
        Assert.False(r.Ok);
        Assert.Equal("That card isn't on the map", r.Reason);
        Assert.Equal(0, game.State.GetCounters(inDeck));
        Assert.Equal("That card isn't on the map", game.AdjustCounter("nope", 1).Reason);
    }

    [Fact]
    public void AdjustCounter_RefusedWhilePending()
    {
        var game = Started(10);
        var card = game.State.Active[0];
        game.BeginWalk();
        var r = game.AdjustCounter(card.Id, 1);
        Assert.False(r.Ok);
        Assert.Equal("Finish the current step first", r.Reason);
        Assert.Equal(0, game.State.GetCounters(card));
    }

    [Fact]
    public void PreTranslateReset_ResetsLeavingPlane()
    {
        var game = Started(20, new GameSettings { PreTranslateReset = true });
        var old = game.State.Active[0];
        game.AdjustCounter(old.Id, 3);
        game.BeginWalk();
        var r = game.WalkTo(new Coord(1, 0));
        Assert.Equal(0, game.State.GetCounters(old));
        Assert.Contains(r.Events.OfType<CountersReset>(), e => e.Card == old);
    }

    [Fact]
    public void ResetOnReturn_ResetsCulledCard()
    {
        var game = Started(40);
        var west = game.State.Map[new Coord(-1, 0)][0];
        game.AdjustCounter(west.Id, 5);
        for (var i = 0; i < 3; i++) Walk(game, new Coord(1, 0));
        Assert.DoesNotContain(game.State.Map.Values, l => l.Contains(west));
        Assert.Equal(0, game.State.GetCounters(west));
    }

    [Fact]
    public void ResetOnReturnOff_KeepsCountersOfCulledCard()
    {
        var game = Started(40, new GameSettings { ResetOnReturn = false });
        var west = game.State.Map[new Coord(-1, 0)][0];
        game.AdjustCounter(west.Id, 5);
        for (var i = 0; i < 3; i++) Walk(game, new Coord(1, 0));
        Assert.DoesNotContain(game.State.Map.Values, l => l.Contains(west));
        Assert.Equal(5, game.State.GetCounters(west));

        // keep walking until the card is drawn again: the counter must have survived
        var redrawn = false;
        for (var i = 0; i < 300 && !redrawn; i++)
        {
            Walk(game, new Coord(1, 0));
            redrawn = game.State.Map.Values.Any(l => l.Contains(west));
        }
        Assert.True(redrawn);
        Assert.Equal(5, game.State.GetCounters(west));
    }
}
