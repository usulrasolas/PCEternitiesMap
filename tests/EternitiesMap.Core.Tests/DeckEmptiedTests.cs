using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Geometry;
using EternitiesMap.Core.State;

using EternitiesMap.Core.Tests.TestSupport;

namespace EternitiesMap.Core.Tests;

/// <summary>The engine says once, in the action that does it, when the last card leaves the planar deck.</summary>
public class DeckEmptiedTests
{
    private static Game Create(int planes, bool cull) =>
        GameFactory.Create(Enumerable.Range(1, planes).Select(i => TestSupport.TestCards.Plane($"p{i}")).ToList(),
            new GameSettings { CullDistantPlanes = cull }, new Randomness.SystemRandom(1));

    [Fact]
    public void Start_ThatUsesTheLastCard_ReportsDeckEmptied()
    {
        var r = Create(5, cull: false).Start();
        Assert.Single(r.Events.OfType<DeckEmptied>());
    }

    [Fact]
    public void Start_WithCardsLeft_DoesNotReport()
    {
        Assert.Empty(Create(10, cull: false).Start().Events.OfType<DeckEmptied>());
    }

    [Fact]
    public void PersistentMap_ReportsOnce_InTheWalkThatDrawsTheLastCard()
    {
        // Start uses 5 cards; walking east reveals 3 new neighbours per step: 8 → 5 → 2 → 0.
        // Step 4 walks back west: the plane just left is always still there on a persistent map.
        var game = Create(13, cull: false);
        Assert.Empty(game.Start().Events.OfType<DeckEmptied>());
        var reports = new List<int>();
        for (var step = 1; step <= 4; step++)
        {
            Assert.True(game.BeginWalk().Ok);
            var r = game.WalkTo(new Coord(step < 4 ? 1 : -1, 0));
            Assert.True(r.Ok, r.Reason);
            if (r.Events.OfType<DeckEmptied>().Any()) reports.Add(step);
            if (step < 3) Assert.True(game.State.Deck.Count > 0);
        }
        Assert.Equal(0, game.State.Deck.Count);
        Assert.Equal([3], reports); // once, in the walk that emptied it; not again while it stays empty
    }

    [Fact]
    public void Culling_KeepsTheDeckFilled_NoReport()
    {
        var game = Create(13, cull: true);
        game.Start();
        for (var step = 0; step < 10; step++)
        {
            game.BeginWalk();
            Assert.Empty(game.WalkTo(new Coord(1, 0)).Events.OfType<DeckEmptied>());
        }
    }

    [Fact]
    public void PermanentEmptying_ReportsOnce_AndLaterActionsDoNotRepeatIt()
    {
        var game = Create(5, cull: false);
        var start = game.Start();
        Assert.Single(start.Events.OfType<DeckEmptied>());
        Assert.Equal(0, game.State.Deck.Count);

        Assert.True(game.BeginWalk().Ok);
        var walk = game.WalkTo(new Coord(1, 0));
        Assert.True(walk.Ok, walk.Reason);
        Assert.Empty(walk.Events.OfType<DeckEmptied>());
        Assert.Equal(0, game.State.Deck.Count);
    }

    [Fact]
    public void ChaosReveal_LastCardsHeldPending_DoesNotReport()
    {
        var reveal = TestCards.Plane("reveal", null, TestCards.B("chaosRevealResolve", ("count", "2")));
        var cards = new List<CardDef> { reveal };
        cards.AddRange(Enumerable.Range(1, 6).Select(i => TestCards.Plane($"f{i}")));
        var game = GameFactory.Create(cards, new GameSettings { CullDistantPlanes = false },
            new ScriptedRandom([.. Enumerable.Range(1, cards.Count - 1).Reverse()]));
        Assert.True(game.Start().Ok);
        Assert.Same(reveal, game.State.Active.Single());
        Assert.Equal(2, game.State.Deck.Count);

        var roll = game.RollChaos();
        Assert.True(roll.Ok, roll.Reason);
        Assert.Empty(roll.Events.OfType<DeckEmptied>());
        Assert.Equal(0, game.State.Deck.Count);
        Assert.Equal(2, Assert.IsType<RevealResolve>(game.State.Pending).Cards.Count);

        var done = game.Choose("done");
        Assert.True(done.Ok, done.Reason);
        Assert.Empty(done.Events.OfType<DeckEmptied>());
        Assert.Equal(2, game.State.Deck.Count);
    }

    [Fact]
    public void OfficialHellride_LastCardPhenomenonHeldOut_DoesNotReport()
    {
        var ph = TestCards.Phenomenon("ph");
        var cards = new List<CardDef>();
        cards.AddRange(Enumerable.Range(1, 5).Select(i => TestCards.Plane($"p{i}")));
        cards.Add(ph);
        var settings = new GameSettings { PhenomenonMode = PhenomenonMode.Official };
        var game = GameFactory.Create(cards, settings,
            new ScriptedRandom([.. Enumerable.Range(1, cards.Count - 1).Reverse()]));
        Assert.True(game.Start().Ok);
        Assert.Equal([ph], game.State.Deck.Cards);

        Assert.True(game.BeginWalk().Ok);
        var walk = game.WalkTo(new Coord(1, 1));
        Assert.True(walk.Ok, walk.Reason);
        Assert.Empty(walk.Events.OfType<DeckEmptied>());
        Assert.Equal(0, game.State.Deck.Count);
        Assert.Equal(ph, Assert.IsType<AcknowledgePhenomenon>(game.State.Pending).Phenomenon);

        var done = game.Choose("continue");
        Assert.True(done.Ok, done.Reason);
        Assert.Empty(done.Events.OfType<DeckEmptied>());
        Assert.Equal([ph], game.State.Deck.Cards);
    }

    [Fact]
    public void OfficialPickToTop_DeckExactlyReveal_HeldOptionsDoNotReportUntilTrulyEmpty()
    {
        var pick = TestCards.Phenomenon("pick", TestCards.B("phenomenonPickToTop", ("reveal", "3")));
        var cards = new List<CardDef>();
        cards.AddRange(Enumerable.Range(1, 8).Select(i => TestCards.Plane($"p{i}")));
        cards.Add(pick);
        var settings = new GameSettings
        {
            PhenomenonMode = PhenomenonMode.Classic,
            PhenomenonWalkChance = 0,
            PhenomenonHellrideChance = 25,
        };
        var game = GameFactory.Create(cards, settings,
            new ScriptedRandom([.. Enumerable.Range(1, 7).Reverse(), 0, 0]));
        Assert.True(game.Start().Ok);
        Assert.Equal(3, game.State.Deck.Count);

        Assert.True(game.BeginWalk().Ok);
        var walk = game.WalkTo(new Coord(1, 1));
        Assert.True(walk.Ok, walk.Reason);
        Assert.Empty(walk.Events.OfType<DeckEmptied>());
        Assert.Equal(0, game.State.Deck.Count);
        var pending = Assert.IsType<PickOne>(game.State.Pending);
        Assert.Equal(3, pending.Options.Count);

        // Choosing completes the walk; filling the new frontier consumes every remaining card, so
        // the deck genuinely empties now and is reported once.
        var choose = game.Choose(pending.Options[0].Id);
        Assert.True(choose.Ok, choose.Reason);
        Assert.Single(choose.Events.OfType<DeckEmptied>());
        Assert.Equal(0, game.State.Deck.Count);
    }
}
