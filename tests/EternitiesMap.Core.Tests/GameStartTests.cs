using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Geometry;
using EternitiesMap.Core.State;
using EternitiesMap.Core.Tests.TestSupport;

namespace EternitiesMap.Core.Tests;

public class GameStartTests
{
    private static IEnumerable<EternitiesMap.Core.Cards.CardDef> SixPlanes() =>
        Enumerable.Range(1, 6).Select(i => TestCards.Plane($"p{i}"));

    [Fact]
    public void Constructor_PlacesNothing_UntilStart()
    {
        var game = GameFactory.Create(SixPlanes());
        Assert.Empty(game.State.Map);
        Assert.Equal(6, game.State.Deck.Count);
        Assert.Null(game.State.Pending);
    }

    [Fact]
    public void BeforeStart_WalkingAndTurnsRefused()
    {
        var game = GameFactory.Create(SixPlanes(), players: ["Ann", "Bo"]);
        const string notStarted = "The game has not started";

        Assert.Equal(notStarted, game.WalkBlockedReason);
        Assert.Equal(notStarted, game.BeginWalk().Reason);
        Assert.False(game.WalkTo(new Coord(1, 1)).Ok);
        Assert.Equal(notStarted, game.NextTurnBlockedReason);
        Assert.Equal(notStarted, game.NextTurn().Reason);
        Assert.Null(game.State.Pending);
        Assert.Equal("Ann", game.State.Turns!.Active);
        Assert.Equal("Nothing to undo", game.UndoBlockedReason);

        Assert.True(game.Start().Ok);
        Assert.Null(game.WalkBlockedReason);
        Assert.Null(game.NextTurnBlockedReason);
    }

    [Theory]
    [InlineData(PhenomenonMode.Off, 4, 0)]
    [InlineData(PhenomenonMode.Classic, 4, 2)]
    [InlineData(PhenomenonMode.Official, 6, 0)]
    [InlineData(PhenomenonMode.OnMap, 6, 0)]
    public void Constructor_PhenomenaRouting_ByMode(PhenomenonMode mode, int deckCount, int poolCount)
    {
        var cards = Enumerable.Range(1, 4).Select(i => TestCards.Plane($"p{i}"))
            .Concat([TestCards.Phenomenon("x"), TestCards.Phenomenon("y")]);
        var game = GameFactory.Create(cards, new GameSettings { PhenomenonMode = mode });
        Assert.Equal(deckCount, game.State.Deck.Count);
        Assert.Equal(poolCount, game.State.PhenomenonPool.Count);
    }

    [Theory]
    [InlineData(PhenomenonMode.Off)]
    [InlineData(PhenomenonMode.Classic)]
    [InlineData(PhenomenonMode.Official)]
    [InlineData(PhenomenonMode.OnMap)]
    public void Start_NoPlanesInDeck_RefusedAndStateUnchanged(PhenomenonMode mode)
    {
        var cards = new[] { TestCards.Phenomenon("x"), TestCards.Phenomenon("y"), TestCards.Phenomenon("z") };
        var game = GameFactory.Create(cards, new GameSettings { PhenomenonMode = mode }, players: ["Ann", "Bo"]);
        var deckBefore = game.State.Deck.Cards.ToList();
        var poolBefore = game.State.PhenomenonPool.ToList();

        var r = game.Start();

        Assert.False(r.Ok);
        Assert.Equal("No plane could be placed — the deck has no planes", r.Reason);
        Assert.Empty(r.Events);
        Assert.Empty(game.State.Map);
        Assert.Empty(game.State.Active);
        Assert.Equal(deckBefore, game.State.Deck.Cards);
        Assert.Equal(poolBefore, game.State.PhenomenonPool);
        Assert.Null(game.State.Pending);
        Assert.Equal("The game has not started", game.WalkBlockedReason);
        Assert.Equal("Nothing to undo", game.UndoBlockedReason);
    }

    [Fact]
    public void GameSettings_Defaults_MatchSpec()
    {
        var s = new GameSettings();

        Assert.True(s.CullDistantPlanes);
        Assert.False(s.DistanceReset);
        Assert.False(s.PreTranslateReset);
        Assert.True(s.ResetOnReturn);
        Assert.Equal(PhenomenonMode.Classic, s.PhenomenonMode);
        Assert.Equal(0, s.PhenomenonWalkChance);
        Assert.Equal(25, s.PhenomenonHellrideChance);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(101, 0)]
    [InlineData(0, -1)]
    [InlineData(0, 101)]
    public void Constructor_RejectsChancesOutOfRange(int walk, int hellride)
    {
        var s = new GameSettings { PhenomenonWalkChance = walk, PhenomenonHellrideChance = hellride };
        Assert.Throws<GameSetupException>(() => GameFactory.Create(SixPlanes(), s));
    }

    /// <summary>
    /// Callers show a setup problem as a plain message and treat every other exception as a bug. That only works while
    /// a bug's ArgumentOutOfRangeException / ArgumentNullException can't be caught as a setup problem.
    /// </summary>
    [Fact]
    public void GameSetupException_IsNotAnArgumentException() =>
        Assert.False(typeof(ArgumentException).IsAssignableFrom(typeof(GameSetupException)));

    [Fact]
    public void Constructor_AcceptsBoundaryChances()
    {
        GameFactory.Create(SixPlanes(), new GameSettings { PhenomenonWalkChance = 100, PhenomenonHellrideChance = 0 });
    }

    private static void AssertReadOnlyList<T>(IReadOnlyList<T> list, T sample)
    {
        var mutable = Assert.IsAssignableFrom<IList<T>>(list);
        Assert.True(mutable.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => mutable.Add(sample));
        Assert.Throws<NotSupportedException>(() => mutable.RemoveAt(0));
        if (list.Count > 0) Assert.Throws<NotSupportedException>(() => mutable[0] = sample);
    }

    [Fact]
    public void ExposedCollections_AreReadOnly()
    {
        var ph = TestCards.Phenomenon("ph");
        var game = GameFactory.Create([.. SixPlanes(), ph], players: ["Ann", "Bo"]);
        Assert.True(game.Start().Ok);
        game.State.AddPersistent(ph);
        var state = game.State;

        AssertReadOnlyList(state.Deck.Cards, TestCards.Plane("x"));
        AssertReadOnlyList(state.PhenomenonPool, TestCards.Phenomenon("x"));
        AssertReadOnlyList(state.PersistentPhenomena, TestCards.Phenomenon("x"));
        AssertReadOnlyList(state.Active, TestCards.Plane("x"));
        AssertReadOnlyList(state.Turns!.Players, "X");
        foreach (var cell in state.Map.Values) AssertReadOnlyList(cell, TestCards.Plane("x"));

        var map = Assert.IsAssignableFrom<IDictionary<Coord, IReadOnlyList<CardDef>>>(state.Map);
        Assert.True(map.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => map[new Coord(9, 9)] = []);
    }

    // Pending records are shared by reference between the live state and undo snapshots, so their lists
    // must not be mutable through a downcast.
    [Fact]
    public void PendingLists_AreReadOnly()
    {
        var reveal = TestCards.B("chaosRevealResolve", ("count", "2"));
        var game = GameFactory.Create(Enumerable.Range(1, 14).Select(i => TestCards.Plane($"p{i}", null, reveal)));
        Assert.True(game.Start().Ok);

        Assert.True(game.BeginWalk().Ok);
        var choosing = Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
        AssertReadOnlyList(choosing.Targets, new Coord(9, 9));
        AssertReadOnlyList(choosing.HellrideTargets, new Coord(9, 9));
        Assert.True(game.CancelWalk().Ok);

        Assert.True(game.RollChaos().Ok);
        AssertReadOnlyList(Assert.IsType<RevealResolve>(game.State.Pending).Cards, TestCards.Plane("x"));
    }

    [Fact]
    public void Snapshots_AreDetachedFromLaterStateChanges()
    {
        var ph = TestCards.Phenomenon("ph");
        var ph2 = TestCards.Phenomenon("ph2");
        var game = GameFactory.Create([.. SixPlanes(), ph], players: ["Ann", "Bo"]);
        Assert.True(game.Start().Ok);
        var state = game.State;
        state.AddPersistent(ph);

        var map = state.Map;
        var originCell = map[Coord.Origin];
        var active = state.Active;
        var originCard = active.Single();
        var deck = state.Deck.Cards;
        var deckCopy = deck.ToList();
        var pool = state.PhenomenonPool;
        var persistent = state.PersistentPhenomena;
        var players = state.Turns!.Players;

        Assert.True(state.RemoveFromCell(Coord.Origin, originCard));
        state.AddToCell(Coord.Origin, ph2);
        state.RemoveFromPool(ph);
        state.AddToPool(ph2);
        state.RemovePersistent(ph);
        state.AddPersistent(ph2);
        state.Deck.Draw();
        Assert.True(game.NextTurn().Ok);
        Assert.True(game.RemovePlayer("Bo").Ok);

        Assert.Equal([originCard], originCell);
        Assert.Equal([originCard], active);
        Assert.Equal(deckCopy, deck);
        Assert.Equal([ph], pool);
        Assert.Equal([ph], persistent);
        Assert.Equal(["Ann", "Bo"], players);
        Assert.Equal([originCard], map[Coord.Origin]);
        Assert.Equal([ph2], state.Map[Coord.Origin]);
        Assert.Equal([ph2], state.PhenomenonPool);
        Assert.Equal([ph2], state.PersistentPhenomena);
        Assert.Equal(["Ann"], state.Turns.Players);
    }

    [Fact]
    public void Clone_IsDeepCopy_MutatingCloneLeavesOriginal()
    {
        var a = TestCards.Plane("a", "charge");
        var b = TestCards.Plane("b");
        var ph = TestCards.Phenomenon("ph");
        var game = GameFactory.Create([a, b]);
        var s = game.State;
        s.AddToCell(Coord.Origin, a);
        s.SetCounters(a, 2);
        s.AddToPool(ph);
        s.AddPersistent(ph);

        var clone = s.Clone();
        clone.Deck.Draw();
        clone.AddToCell(new Coord(1, 0), b);
        clone.AddToCell(Coord.Origin, b);
        clone.SetCounters(a, 9);
        clone.RemoveFromPool(ph);
        clone.RemovePersistent(ph);
        clone.Pending = new ScryTop(a, b);

        Assert.Equal(2, s.Deck.Count);
        Assert.Single(s.Map);
        Assert.Single(s.Active);
        Assert.Equal(2, s.GetCounters(a));
        Assert.Single(s.PhenomenonPool);
        Assert.Single(s.PersistentPhenomena);
        Assert.Null(s.Pending);
        Assert.Equal(1, clone.Deck.Count);
        Assert.Equal(9, clone.GetCounters(a));
    }

    [Fact]
    public void Start_Twice_Refused()
    {
        var game = GameFactory.Create(SixPlanes());
        Assert.True(game.Start().Ok);
        var r = game.Start();
        Assert.False(r.Ok);
        Assert.Equal("The game has already started", r.Reason);
    }

    private sealed class ThrowAfter(int calls) : Randomness.IRandom
    {
        private int _calls;
        public int NextInt(int maxExclusive)
        {
            if (++_calls > calls) throw new InvalidOperationException("shuffle failed");
            return 0;
        }
    }

    [Fact]
    public void Start_Throws_RollsBackState()
    {
        var game = GameFactory.Create(SixPlanes(), random: new ThrowAfter(2));
        var before = game.State.Clone();

        var ex = Assert.Throws<InvalidOperationException>(() => game.Start());
        Assert.Equal("shuffle failed", ex.Message);
        GameStateAssert.Equal(before, game.State);
        Assert.Empty(game.State.Map);
        Assert.Null(game.State.Pending);
        Assert.Equal("Nothing to undo", game.UndoBlockedReason);
    }
}
