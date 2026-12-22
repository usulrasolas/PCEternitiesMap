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
        Assert.Throws<ArgumentException>(() => GameFactory.Create(SixPlanes(), s));
    }

    [Fact]
    public void Constructor_AcceptsBoundaryChances()
    {
        GameFactory.Create(SixPlanes(), new GameSettings { PhenomenonWalkChance = 100, PhenomenonHellrideChance = 0 });
    }

    [Fact]
    public void ExposedCollections_AreReadOnly()
    {
        var game = GameFactory.Create(SixPlanes());
        Assert.False(game.State.Deck.Cards is List<EternitiesMap.Core.Cards.CardDef>);
        Assert.False(game.State.PhenomenonPool is List<EternitiesMap.Core.Cards.CardDef>);
        Assert.False(game.State.PersistentPhenomena is List<EternitiesMap.Core.Cards.CardDef>);
        Assert.False(game.State.Active is List<EternitiesMap.Core.Cards.CardDef>);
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
