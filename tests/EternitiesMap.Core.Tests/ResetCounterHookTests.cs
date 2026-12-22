using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Geometry;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Core.State;
using EternitiesMap.Core.Tests.TestSupport;
using static EternitiesMap.Core.Tests.TestSupport.TestCards;

namespace EternitiesMap.Core.Tests;

/// <summary>Engine counter resets go through BehaviourContext.SetCounters, so OnCounterChanged hooks run.</summary>
public class ResetCounterHookTests
{
    private sealed class RecordingCounterBehaviour : IBehaviour
    {
        public List<(string CardId, int From, int To)> Calls { get; } = [];
        public void OnCounterChanged(IBehaviourContext ctx, CardDef self, int from, int to) =>
            Calls.Add((self.Id, from, to));
    }

    private static BehaviourRegistry RegistryWith(RecordingCounterBehaviour recorder)
    {
        var registry = BehaviourRegistry.CreateDefault();
        registry.Register("recordCounter", _ => recorder);
        return registry;
    }

    private static ScriptedRandom IdentityThenZeros(int deckCards, int zeros = 200) =>
        new([.. Enumerable.Range(1, deckCards - 1).Reverse(), .. Enumerable.Repeat(0, zeros)]);

    private static (Game Game, RecordingCounterBehaviour Recorder) StartedSpecial(
        CardDef special, int fillers, GameSettings? settings, IRandom random)
    {
        var recorder = new RecordingCounterBehaviour();
        var cards = new List<CardDef> { special };
        cards.AddRange(Enumerable.Range(1, fillers).Select(i => Plane($"f{i}")));
        var game = GameFactory.Create(cards, settings, random, registry: RegistryWith(recorder));
        Assert.True(game.Start().Ok);
        Assert.Same(special, game.State.Active.Single());
        return (game, recorder);
    }

    [Fact]
    public void PreTranslateReset_RunsOnCounterChangedHook()
    {
        var special = Plane("a", "charge", B("recordCounter"));
        var settings = new GameSettings { PreTranslateReset = true, CullDistantPlanes = false };
        var (game, recorder) = StartedSpecial(special, 11, settings, IdentityThenZeros(12));
        Assert.True(game.AdjustCounter(special.Id, 3).Ok);
        recorder.Calls.Clear();

        Assert.True(game.BeginWalk().Ok);
        var r = game.WalkTo(new Coord(1, 0));

        Assert.True(r.Ok, r.Reason);
        Assert.Equal(0, game.State.GetCounters(special));
        Assert.Contains(r.Events, e => e is CountersReset c && c.Card == special && c.Reason == "Planeswalk");
        Assert.Equal([(special.Id, 3, 0)], recorder.Calls);
    }

    [Fact]
    public void DistanceReset_RunsOnCounterChangedHook()
    {
        var special = Plane("a", "charge", B("recordCounter"));
        var settings = new GameSettings { DistanceReset = true, CullDistantPlanes = false };
        var (game, recorder) = StartedSpecial(special, 24, settings, IdentityThenZeros(25));
        Assert.True(game.AdjustCounter(special.Id, 5).Ok);
        recorder.Calls.Clear();

        for (var i = 0; i < 4; i++)
        {
            Assert.True(game.BeginWalk().Ok);
            var r = game.WalkTo(new Coord(1, 0));
            Assert.True(r.Ok, r.Reason);
            if (i < 3)
            {
                Assert.Equal(5, game.State.GetCounters(special));
            }
            else
            {
                Assert.Equal(0, game.State.GetCounters(special));
                Assert.Contains(r.Events, e => e is CountersReset c && c.Card == special && c.Reason == "Too far away");
            }
        }

        Assert.Equal([(special.Id, 5, 0)], recorder.Calls);
    }

    [Fact]
    public void ResetOnReturn_Cull_RunsOnCounterChangedHook()
    {
        var special = Plane("a", "charge", B("recordCounter"));
        var (game, recorder) = StartedSpecial(special, 39, null, IdentityThenZeros(40));
        Assert.True(game.AdjustCounter(special.Id, 5).Ok);
        recorder.Calls.Clear();

        ActionResult last = null!;
        for (var i = 0; i < 4; i++)
        {
            Assert.True(game.BeginWalk().Ok);
            last = game.WalkTo(new Coord(1, 0));
            Assert.True(last.Ok, last.Reason);
        }

        Assert.DoesNotContain(game.State.Map.Values, l => l.Contains(special));
        Assert.Equal(0, game.State.GetCounters(special));
        Assert.Contains(last.Events, e => e is CountersReset c && c.Card == special && c.Reason == "Returned to the deck");
        Assert.Equal([(special.Id, 5, 0)], recorder.Calls);
    }

    [Fact]
    public void SpatialMerge_TargetReturn_RunsOnCounterChangedHook_AndMarksReturnNotDistant()
    {
        var recorder = new RecordingCounterBehaviour();
        var special = Plane("target", "charge", B("recordCounter"));
        var cards = new List<CardDef>
        {
            Plane("p1"), Plane("p2"), Plane("p3"), special, Plane("p5"),
        };
        cards.AddRange(Enumerable.Range(6, 15).Select(i => Plane($"p{i}")));
        cards.Add(Phenomenon("merge", B("phenomenonMergePlanes")));
        var settings = new GameSettings
        {
            PhenomenonMode = PhenomenonMode.Classic,
            PhenomenonWalkChance = 100,
            PhenomenonHellrideChance = 0,
        };
        // Identity shuffle over the 20 planes, then the classic roll: 0 < 100 and NextInt(1) = 0.
        var game = GameFactory.Create(cards, settings, new ScriptedRandom([.. Enumerable.Range(1, 19).Reverse(), 0, 0]),
            registry: RegistryWith(recorder));
        Assert.True(game.Start().Ok);
        Assert.Same(special, game.State.Map[new Coord(1, 0)].Single());
        Assert.True(game.AdjustCounter(special.Id, 5).Ok);
        recorder.Calls.Clear();

        Assert.True(game.BeginWalk().Ok);
        var walk = game.WalkTo(new Coord(1, 0));
        Assert.True(walk.Ok, walk.Reason);
        Assert.IsType<AcknowledgePhenomenon>(game.State.Pending);
        Assert.Equal(5, game.State.GetCounters(special));

        var done = game.Choose("continue");

        Assert.True(done.Ok, done.Reason);
        Assert.Equal(0, game.State.GetCounters(special));
        Assert.Contains(done.Events, e => e is CountersReset c && c.Card == special && c.Reason == "Returned to the deck");
        var returned = Assert.Single(done.Events.OfType<CardsReturned>());
        Assert.False(returned.Distant);
        Assert.Equal([special], returned.Cards);
        Assert.Contains(special, game.State.Deck.Cards);
        Assert.Equal(["p6", "p7"], game.State.Active.Select(c => c.Name));
        Assert.Equal([(special.Id, 5, 0)], recorder.Calls);
    }
}
