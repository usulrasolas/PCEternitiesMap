using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Geometry;
using EternitiesMap.Core.State;
using EternitiesMap.Core.Tests.TestSupport;
using static EternitiesMap.Core.Tests.TestSupport.TestCards;

namespace EternitiesMap.Core.Tests;

/// <summary>Chaos on merged planes (two active cards): sequential resolution and deck-size refusal.</summary>
public class MergedChaosTests
{
    private static readonly Coord NorthEast = new(1, 1);
    private static readonly Coord West = new(-1, 0);

    private static CardDef Special(string id, params BehaviourDef[] b) => new($"test:{id}", id, CardKind.Plane, "c", b);

    /// <summary>
    /// Classic game with identity shuffle whose hellride meets a merge phenomenon revealing
    /// <paramref name="a"/> and <paramref name="b"/>; after "continue" both are active and
    /// <paramref name="deckAfter"/> cards remain in the deck. No further random call is allowed.
    /// </summary>
    private static Game Merged(CardDef a, CardDef b, int deckAfter)
    {
        var merge = Phenomenon("merge", B("phenomenonMergePlanes"));
        var extra = Enumerable.Range(6, deckAfter + 2).Select(i => Plane($"p{i}"));
        List<CardDef> cards = [.. Enumerable.Range(1, 5).Select(i => Plane($"p{i}")), a, b, .. extra, merge];
        var planes = cards.Count - 1;
        var identity = Enumerable.Range(1, planes - 1).Reverse();
        var settings = new GameSettings { PhenomenonMode = PhenomenonMode.Classic, PhenomenonWalkChance = 0, PhenomenonHellrideChance = 25 };
        var game = GameFactory.Create(cards, settings, new ScriptedRandom([.. identity, 0, 0]));
        Assert.True(game.Start().Ok);
        Assert.True(game.BeginWalk().Ok);
        Assert.True(game.WalkTo(NorthEast).Ok);
        Assert.True(game.Choose("continue").Ok);
        Assert.Equal([a, b], game.State.Active);
        Assert.Equal(deckAfter, game.State.Deck.Count);
        return game;
    }

    private static BehaviourDef Reveal(int n) => B("chaosRevealResolve", ("count", n.ToString()));
    private static readonly BehaviourDef Scry = B("chaosScryTop", ("count", "1"));
    private static readonly BehaviourDef Holodeck = B("chaosPlaneswalkThenChaos", ("message", "Planeswalk, then roll chaos again"));

    [Fact]
    public void MergedPlanes_TwoPendingChaos_ResolveInOrder_ConservesCards()
    {
        var pools = Special("pools", Reveal(3));
        var stairs = Special("stairs", Scry);
        var game = Merged(pools, stairs, 5);
        var total = CardCount.All(game.State).Count;

        var roll = game.RollChaos();
        Assert.True(roll.Ok, roll.Reason);
        Assert.Equal(pools, Assert.Single(roll.Events.OfType<ChaosRolled>()).Card);
        var reveal = Assert.IsType<RevealResolve>(game.State.Pending);
        Assert.Equal(pools, reveal.Source);
        Assert.Equal([stairs], game.State.ChaosQueue);
        CardCount.AssertConserved(game, total);
        var afterRoll = game.State.Clone();

        var done = game.Choose("done");
        Assert.True(done.Ok, done.Reason);
        Assert.Equal(stairs, Assert.Single(done.Events.OfType<ChaosRolled>()).Card);
        var scry = Assert.IsType<ScryTop>(game.State.Pending);
        Assert.Equal(stairs, scry.Source);
        Assert.Equal(game.State.Deck.Cards[0], scry.Card);
        Assert.Empty(game.State.ChaosQueue);
        CardCount.AssertConserved(game, total);

        Assert.True(game.Choose("bottom").Ok);
        Assert.Null(game.State.Pending);
        CardCount.AssertConserved(game, total);

        // Undo walks back through the queued step.
        Assert.True(game.Undo().Ok);
        Assert.IsType<ScryTop>(game.State.Pending);
        Assert.True(game.Undo().Ok);
        GameStateAssert.Equal(afterRoll, game.State);
    }

    [Fact]
    public void MergedPlanes_HolodeckThenReveal_CancelledWalkRunsQueuedReveal()
    {
        var holo = Special("holo", Holodeck);
        var pools = Special("pools", Reveal(3));
        var game = Merged(holo, pools, 5);
        var total = CardCount.All(game.State).Count;

        var roll = game.RollChaos();
        Assert.True(roll.Ok, roll.Reason);
        Assert.Contains(roll.Events, e => e is Reminder { Source.Id: "test:holo" });
        Assert.Equal(holo, Assert.Single(roll.Events.OfType<ChaosRolled>()).Card);
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
        Assert.Equal([pools], game.State.ChaosQueue);
        CardCount.AssertConserved(game, total);

        var cancel = game.CancelWalk();
        Assert.True(cancel.Ok, cancel.Reason);
        Assert.Equal(pools, Assert.Single(cancel.Events.OfType<ChaosRolled>()).Card);
        Assert.Equal(pools, Assert.IsType<RevealResolve>(game.State.Pending).Source);
        Assert.Empty(game.State.ChaosQueue);
        CardCount.AssertConserved(game, total);

        Assert.True(game.Choose("done").Ok);
        Assert.Null(game.State.Pending);
        CardCount.AssertConserved(game, total);
    }

    [Fact]
    public void MergedPlanes_HolodeckThenReveal_CompletedWalkDropsQueue()
    {
        var holo = Special("holo", Holodeck);
        var pools = Special("pools", Reveal(3));
        var game = Merged(holo, pools, 5);
        var total = CardCount.All(game.State).Count;

        Assert.True(game.RollChaos().Ok);
        var walk = game.WalkTo(West); // p2: nothing culled, no random call
        Assert.True(walk.Ok, walk.Reason);

        Assert.Single(walk.Events.OfType<Planeswalked>());
        Assert.DoesNotContain(walk.Events, e => e is ChaosRolled);
        Assert.Null(game.State.Pending);
        Assert.Empty(game.State.ChaosQueue);
        Assert.Equal("p2", game.State.Active.Single().Name);
        CardCount.AssertConserved(game, total);
    }

    [Fact]
    public void MergedPlanes_TwoReveals_DeckTooSmall_Refused()
    {
        var a = Special("a", Reveal(3));
        var b = Special("b", Reveal(3));
        var game = Merged(a, b, 2);
        var before = game.State.Clone();

        Assert.Equal("The planar deck has too few cards for this chaos ability", game.ChaosBlockedReason);
        var r = game.RollChaos();
        Assert.False(r.Ok);
        Assert.Equal("The planar deck has too few cards for this chaos ability", r.Reason);
        GameStateAssert.Equal(before, game.State);
    }

    [Fact]
    public void MergedPlanes_TwoReveals_DeckOfFour_BothResolve()
    {
        var a = Special("a", Reveal(3));
        var b = Special("b", Reveal(3));
        var game = Merged(a, b, 4);

        var roll = game.RollChaos();
        Assert.True(roll.Ok, roll.Reason);
        Assert.Equal(a, Assert.IsType<RevealResolve>(game.State.Pending).Source);
        Assert.True(game.Choose("done").Ok);
        Assert.Equal(b, Assert.IsType<RevealResolve>(game.State.Pending).Source);
        Assert.True(game.Choose("done").Ok);
        Assert.Null(game.State.Pending);
    }

    [Fact]
    public void MergedPlanes_RevealsHoldingLastCards_NoFalseDeckEmptied()
    {
        var a = Special("a", Reveal(2));
        var b = Special("b", Reveal(2));
        var game = Merged(a, b, 2);
        var total = CardCount.All(game.State).Count;
        Assert.Equal(2, game.State.Deck.Count);

        var roll = game.RollChaos();
        Assert.True(roll.Ok, roll.Reason);
        Assert.Empty(roll.Events.OfType<DeckEmptied>());
        Assert.Equal(0, game.State.Deck.Count);
        var first = Assert.IsType<RevealResolve>(game.State.Pending);
        Assert.Equal(a, first.Source);
        Assert.Equal([b], game.State.ChaosQueue);
        CardCount.AssertConserved(game, total);

        var done = game.Choose("done");
        Assert.True(done.Ok, done.Reason);
        Assert.Empty(done.Events.OfType<DeckEmptied>());
        Assert.Equal(0, game.State.Deck.Count);
        var second = Assert.IsType<RevealResolve>(game.State.Pending);
        Assert.Equal(b, second.Source);
        CardCount.AssertConserved(game, total);

        var done2 = game.Choose("done");
        Assert.True(done2.Ok, done2.Reason);
        Assert.Empty(done2.Events.OfType<DeckEmptied>());
        Assert.Equal(2, game.State.Deck.Count);
        Assert.Null(game.State.Pending);
        CardCount.AssertConserved(game, total);
    }

    [Fact]
    public void MergedPlanes_RevealAndScry_DeckOfThree_ResolvesInOrder()
    {
        var pools = Special("pools", Reveal(3));
        var stairs = Special("stairs", Scry);
        var game = Merged(pools, stairs, 3);

        var r = game.RollChaos();
        Assert.True(r.Ok, r.Reason);
        var reveal = Assert.IsType<RevealResolve>(game.State.Pending);
        Assert.Equal(pools, reveal.Source);
        Assert.Equal([stairs], game.State.ChaosQueue);

        Assert.True(game.Choose("done").Ok);
        var scry = Assert.IsType<ScryTop>(game.State.Pending);
        Assert.Equal(stairs, scry.Source);
        Assert.True(game.Choose("bottom").Ok);
        Assert.Null(game.State.Pending);
    }
}
