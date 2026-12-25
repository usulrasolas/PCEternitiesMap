using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Geometry;
using EternitiesMap.Core.State;
using EternitiesMap.Core.Tests.TestSupport;

namespace EternitiesMap.Core.Tests;

public class WalkTests
{
    private static List<CardDef> Planes(int n) =>
        Enumerable.Range(1, n).Select(i => TestCards.Plane($"p{i}")).ToList();

    private static Game Started(int n, GameSettings? s = null, int seed = 1)
    {
        var game = GameFactory.Create(Planes(n), s, new Randomness.SystemRandom(seed));
        Assert.True(game.Start().Ok);
        return game;
    }

    private static int Total(Game g) =>
        g.State.Deck.Count + g.State.Map.Values.Sum(l => l.Count);

    private static void Walk(Game g, Coord t)
    {
        Assert.True(g.BeginWalk().Ok);
        var r = g.WalkTo(t);
        Assert.True(r.Ok, r.Reason);
    }

    [Theory]
    [InlineData(1, 0, false)]
    [InlineData(1, 1, true)]
    public void WalkTo_ReportsTheStepTaken(int x, int y, bool hellride)
    {
        var game = Started(20);
        game.BeginWalk();
        var walked = game.WalkTo(new Coord(x, y)).Events.OfType<Planeswalked>().Single();
        Assert.Equal(new Coord(x, y), walked.Step);
        Assert.Equal(hellride, walked.Hellride);
    }

    // 12 planes, culling on: after three walks north the first fill finds one card (north only), then the cull
    // returns the three cards at distance 4. They must fill east and west instead of leaving them unwalkable.
    [Fact]
    public void Walk_SmallDeck_FillsAgainWithTheCardsTheCullReturned()
    {
        var game = Started(12, new GameSettings { CullDistantPlanes = true });
        var north = new Coord(0, 1);
        for (var i = 0; i < 3; i++) Walk(game, north);

        Assert.All(Coord.Orthogonals, c => Assert.True(game.State.Map.ContainsKey(c), $"{c} is empty"));
        Assert.All(game.State.Map.Keys, c => Assert.True(c.Distance <= 3));
        Assert.Equal(12, Total(game));
    }

    [Fact]
    public void Start_PlacesActiveAndFourNeighbours()
    {
        var game = Started(10);
        Assert.Equal(5, game.State.Map.Count);
        Assert.Single(game.State.Active);
        Assert.Equal(5, game.State.Deck.Count);
    }

    [Fact]
    public void Start_EmitsShuffleAndReveals()
    {
        var r = GameFactory.Create(Planes(10)).Start();
        Assert.IsType<DeckShuffled>(r.Events[0]);
        Assert.Equal(5, r.Events.OfType<PlaneRevealed>().Count());
    }

    [Fact]
    public void Start_Official_PhenomenonAtOrigin_GoesToBottomAndRedraws()
    {
        var cards = new List<CardDef> { TestCards.Phenomenon("x"), TestCards.Plane("a"), TestCards.Plane("b"),
            TestCards.Plane("c"), TestCards.Plane("d"), TestCards.Plane("e") };
        // identity shuffle: values i for i = n-1..1
        var game = GameFactory.Create(cards, new GameSettings { PhenomenonMode = PhenomenonMode.Official },
            new ScriptedRandom(5, 4, 3, 2, 1));
        game.Start();
        Assert.Equal("a", game.State.Active[0].Name);
        Assert.Equal("test:x", game.State.Deck.Cards[^1].Id);
    }

    [Fact]
    public void BeginWalk_TargetsAreFourOrthogonals_AndFourDiagonals()
    {
        var game = Started(10);
        Assert.True(game.BeginWalk().Ok);
        var p = Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
        Assert.Equal(Coord.Orthogonals.OrderBy(c => c.X).ThenBy(c => c.Y), p.Targets.OrderBy(c => c.X).ThenBy(c => c.Y));
        Assert.Equal(Coord.Diagonals.OrderBy(c => c.X).ThenBy(c => c.Y), p.HellrideTargets.OrderBy(c => c.X).ThenBy(c => c.Y));
    }

    [Fact]
    public void WalkTo_Orthogonal_MovesTargetToOrigin_AndRefills()
    {
        var game = Started(20);
        var east = game.State.Map[new Coord(1, 0)][0];
        var old = game.State.Active[0];
        Walk(game, new Coord(1, 0));
        Assert.Same(east, game.State.Active[0]);
        Assert.Same(old, game.State.Map[new Coord(-1, 0)][0]);
        foreach (var c in Coord.Orthogonals) Assert.True(game.State.Map.ContainsKey(c));
        Assert.Null(game.State.Pending);
    }

    [Fact]
    public void WalkTo_Hellride_DrawsIntoDiagonal_AndMovesThere()
    {
        var game = Started(20);
        var top = game.State.Deck.Peek();
        game.BeginWalk();
        var r = game.WalkTo(new Coord(1, 1));
        Assert.True(r.Ok);
        Assert.Same(top, game.State.Active[0]);
        Assert.True(r.Events.OfType<Planeswalked>().Single().Hellride);
    }

    [Fact]
    public void Cull_RemovesDistanceOver3_ConservesCards()
    {
        var game = Started(40);
        var total = Total(game);
        for (var i = 0; i < 3; i++) Walk(game, new Coord(1, 0));
        Assert.All(game.State.Map.Keys, c => Assert.True(c.Distance <= 3));
        Assert.Equal(total, Total(game));
    }

    [Fact]
    public void Walk_NothingCulled_NoShuffle()
    {
        var game = Started(40);
        game.BeginWalk();
        var r = game.WalkTo(new Coord(1, 0));
        Assert.DoesNotContain(r.Events, e => e is DeckShuffled);
        Assert.DoesNotContain(r.Events, e => e is CardsReturned);
    }

    [Fact]
    public void Cull_EmitsReturnedAndShuffled()
    {
        var game = Started(40);
        var events = new List<GameEvent>();
        for (var i = 0; i < 3; i++)
        {
            game.BeginWalk();
            events.AddRange(game.WalkTo(new Coord(1, 0)).Events);
        }
        Assert.Contains(events, e => e is CardsReturned);
        var returned = events.OfType<CardsReturned>().First();
        Assert.True(returned.Distant);
        Assert.Equal(new CardsReturned(returned.Cards), returned);
        Assert.Contains(events, e => e is DeckShuffled);
    }

    [Fact]
    public void CullOff_KeepsDistantPlanes()
    {
        var game = Started(40, new GameSettings { CullDistantPlanes = false });
        for (var i = 0; i < 3; i++) Walk(game, new Coord(1, 0));
        Assert.Contains(game.State.Map.Keys, c => c.Distance > 3);
    }

    [Fact]
    public void DistanceReset_ResetsCountersBeyond3()
    {
        var game = Started(40, new GameSettings { CullDistantPlanes = false, DistanceReset = true });
        Walk(game, new Coord(1, 0));
        Walk(game, new Coord(1, 0));
        var far = game.State.Map[new Coord(-2, 0)][0];
        var near = game.State.Map[new Coord(-1, 0)][0];
        game.State.SetCounters(far, 4);
        game.State.SetCounters(near, 2);
        Walk(game, new Coord(1, 0)); // far at distance 3: untouched
        Assert.Equal(4, game.State.GetCounters(far));
        Walk(game, new Coord(1, 0)); // far at distance 4: reset; near at 3: kept
        Assert.Equal(0, game.State.GetCounters(far));
        Assert.Equal(2, game.State.GetCounters(near));
    }

    [Fact]
    public void PreTranslateReset_ResetsLeftPlane()
    {
        var game = Started(20, new GameSettings { PreTranslateReset = true });
        var old = game.State.Active[0];
        game.State.SetCounters(old, 3);
        Walk(game, new Coord(1, 0));
        Assert.Equal(0, game.State.GetCounters(old));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ResetOnReturn_ControlsCounterResetOnCull(bool reset)
    {
        var game = Started(40, new GameSettings { ResetOnReturn = reset });
        var west = game.State.Map[new Coord(-1, 0)][0];
        game.State.SetCounters(west, 5);
        for (var i = 0; i < 3; i++) Walk(game, new Coord(1, 0)); // west is now at (-4,0): culled
        Assert.DoesNotContain(game.State.Map.Values, l => l.Contains(west));
        Assert.Equal(reset ? 0 : 5, game.State.GetCounters(west));
    }

    [Fact]
    public void DeckExhaustion_HellrideNotOffered_FillLeavesEmpty_NoThrow()
    {
        var game = Started(5, new GameSettings { CullDistantPlanes = false });
        Assert.Equal(0, game.State.Deck.Count);
        game.BeginWalk();
        var p = Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
        Assert.Empty(p.HellrideTargets);
        game.CancelWalk();
        Walk(game, new Coord(1, 0));
        Assert.Equal(5, Total(game));
        Assert.False(game.State.Map.ContainsKey(new Coord(1, 0)));
    }

    [Fact]
    public void CancelWalk_EmitsWalkCancelled()
    {
        var game = Started(20);
        Assert.True(game.BeginWalk().Ok);
        var r = game.CancelWalk();
        Assert.True(r.Ok);
        Assert.IsType<WalkCancelled>(Assert.Single(r.Events));
        Assert.Null(game.State.Pending);
    }

    [Fact]
    public void DeckExhaustion_WalkBlockedReason_WhenNothingReachable()
    {
        var game = Started(1);
        Assert.Equal("No plane can be reached", game.WalkBlockedReason);
        Assert.Equal("No plane can be reached", game.BeginWalk().Reason);
    }

    [Fact]
    public void WalkBlockedReason_NullWhenReachable()
    {
        Assert.Null(Started(10).WalkBlockedReason);
    }

    [Fact]
    public void WalkTo_RefusedReasons()
    {
        var game = Started(10);
        var r = game.WalkTo(new Coord(1, 0));
        Assert.False(r.Ok);
        Assert.Equal("Start a planeswalk first", r.Reason);

        game.BeginWalk();
        Assert.Equal("That plane can't be reached from here", game.WalkTo(new Coord(2, 0)).Reason);
        Assert.Equal("Finish the current step first", game.BeginWalk().Reason);
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
    }

    [Fact]
    public void CancelWalk_ClearsPending()
    {
        var game = Started(10);
        game.BeginWalk();
        Assert.True(game.CancelWalk().Ok);
        Assert.Null(game.State.Pending);
        Assert.False(game.CancelWalk().Ok);
    }
}
