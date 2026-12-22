using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Geometry;
using EternitiesMap.Core.State;
using EternitiesMap.Core.Tests.TestSupport;
using static EternitiesMap.Core.Tests.TestSupport.TestCards;

namespace EternitiesMap.Core.Tests;

/// <summary>"Phenomena on the map" mode (issue #62).</summary>
public class PhenomenonOnMapTests
{
    private const string NoPlane = "No plane could be drawn — the planeswalk is cancelled";
    private static readonly Coord North = new(0, 1);
    private static readonly Coord NorthEast = new(1, 1);
    private static readonly GameSettings OnMap = new() { PhenomenonMode = PhenomenonMode.OnMap };

    private static List<CardDef> Planes(int from, int to) =>
        Enumerable.Range(from, to - from + 1).Select(i => Plane($"p{i}")).ToList();

    /// <summary>
    /// Starts a game whose shuffle keeps card order (origin, N, S, E, W, then the deck). Any further random call throws.
    /// </summary>
    private static Game Started(IEnumerable<CardDef> cards)
    {
        var list = cards.ToList();
        var identity = Enumerable.Range(1, list.Count - 1).Reverse();
        var game = GameFactory.Create(list, OnMap, new ScriptedRandom([.. identity]));
        Assert.True(game.Start().Ok);
        return game;
    }

    private static ActionResult WalkTo(Game game, Coord target)
    {
        Assert.True(game.BeginWalk().Ok);
        var r = game.WalkTo(target);
        Assert.True(r.Ok, r.Reason);
        return r;
    }

    private static ActionResult Choose(Game game, string id)
    {
        var r = game.Choose(id);
        Assert.True(r.Ok, r.Reason);
        return r;
    }

    [Fact]
    public void OnMap_FillPlacesPhenomena()
    {
        var ph = Phenomenon("ph");
        var game = Started([Plane("p1"), ph, .. Planes(2, 5)]);

        Assert.Equal(5, game.State.Map.Count);
        Assert.Equal([ph], game.State.Map[North]);
        Assert.Equal("p1", game.State.Active.Single().Name);
        Assert.Equal(["p5"], game.State.Deck.Cards.Select(c => c.Name));
    }

    [Fact]
    public void OnMap_StartDrawsPhenomenonForOrigin_RedrawsIt()
    {
        var ph = Phenomenon("ph");
        var game = Started([ph, .. Planes(1, 6)]);

        Assert.Equal("p1", game.State.Active.Single().Name);
        Assert.Equal(["p6", "ph"], game.State.Deck.Cards.Select(c => c.Name));
    }

    [Fact]
    public void OnMap_WalkOntoPhenomenon_Encounters_ThenTopCardReplacesIt()
    {
        var ph = Phenomenon("ph");
        var game = Started([Plane("p1"), ph, .. Planes(2, 10)]);
        var total = CardCount.All(game.State).Count;

        var r = WalkTo(game, North);
        Assert.Equal(ph, Assert.Single(r.Events.OfType<PhenomenonEncountered>()).Card);
        Assert.Equal(ph, Assert.IsType<AcknowledgePhenomenon>(game.State.Pending).Phenomenon);
        Assert.DoesNotContain(r.Events, e => e is Planeswalked);
        Assert.False(game.State.Map.ContainsKey(North)); // held out while it resolves
        Assert.DoesNotContain(ph, game.State.Deck.Cards);
        Assert.Equal("p1", game.State.Active.Single().Name);
        CardCount.AssertConserved(game, total);

        var done = Choose(game, "continue");
        var walked = Assert.Single(done.Events.OfType<Planeswalked>());
        Assert.False(walked.Hellride);
        Assert.Equal("p5", game.State.Active[0].Name); // the top card of the deck took the cell
        Assert.Single(game.State.Active);
        Assert.Equal(ph, game.State.Deck.Cards[^1]);
        Assert.Null(game.State.Pending);
        Assert.Null(game.State.Walk);
        CardCount.AssertConserved(game, total);
    }

    [Fact]
    public void OnMap_HellrideDrawsPhenomenon_Encounters()
    {
        var ph = Phenomenon("ph");
        var game = Started([.. Planes(1, 5), ph, .. Planes(6, 10)]);
        var total = CardCount.All(game.State).Count;

        var r = WalkTo(game, NorthEast);
        Assert.Equal(ph, Assert.Single(r.Events.OfType<PhenomenonEncountered>()).Card);
        Assert.IsType<AcknowledgePhenomenon>(game.State.Pending);
        Assert.Equal("p1", game.State.Active.Single().Name);
        CardCount.AssertConserved(game, total);

        var done = Choose(game, "continue");
        Assert.True(Assert.Single(done.Events.OfType<Planeswalked>()).Hellride);
        Assert.Equal("p6", game.State.Active.Single().Name);
        Assert.Equal(ph, game.State.Deck.Cards[^1]);
        Assert.Null(game.State.Pending);
        CardCount.AssertConserved(game, total);
    }

    [Fact]
    public void OnMap_ReplacementIsPhenomenon_EncountersItToo()
    {
        var ph1 = Phenomenon("ph1");
        var ph2 = Phenomenon("ph2");
        var game = Started([Plane("p1"), ph1, .. Planes(2, 4), ph2, .. Planes(5, 9)]);
        var total = CardCount.All(game.State).Count;

        WalkTo(game, North);
        var r = Choose(game, "continue");
        Assert.Equal(ph2, Assert.Single(r.Events.OfType<PhenomenonEncountered>()).Card);
        Assert.DoesNotContain(r.Events, e => e is Planeswalked);
        CardCount.AssertConserved(game, total);

        var done = Choose(game, "continue");
        Assert.Single(done.Events.OfType<Planeswalked>());
        Assert.Equal("p5", game.State.Active.Single().Name);
        Assert.Equal([ph1, ph2], game.State.Deck.Cards.TakeLast(2));
        CardCount.AssertConserved(game, total);
    }

    [Fact]
    public void OnMap_ChainOfPhenomena_Terminates()
    {
        var ph1 = Phenomenon("ph1");
        var ph2 = Phenomenon("ph2");
        var ph3 = Phenomenon("ph3");
        var game = Started([Plane("p1"), ph1, .. Planes(2, 4), ph2, ph3]);
        var total = CardCount.All(game.State).Count;

        var r = WalkTo(game, North);
        var encounters = r.Events.OfType<PhenomenonEncountered>().Count();
        ActionResult last = r;
        for (var i = 0; i < 20 && game.State.Pending is AcknowledgePhenomenon; i++)
        {
            last = Choose(game, "continue");
            encounters += last.Events.OfType<PhenomenonEncountered>().Count();
            CardCount.AssertConserved(game, total);
        }

        Assert.Equal(3, encounters);
        Assert.Null(game.State.Pending);
        Assert.Null(game.State.Walk);
        var reminder = Assert.Single(last.Events.OfType<Reminder>());
        Assert.Equal(NoPlane, reminder.Text);
        Assert.Equal(ph3, reminder.Source);
        Assert.DoesNotContain(last.Events, e => e is Planeswalked);
        Assert.Equal("p1", game.State.Active.Single().Name);
        Assert.False(game.State.Map.ContainsKey(North));
        Assert.Equal([ph1, ph2, ph3], game.State.Deck.Cards);
    }

    [Fact]
    public void OnMap_ReplacementWithEmptyDeck_LeavesCellEmpty()
    {
        var ph = Phenomenon("ph");
        var game = Started([Plane("p1"), ph, .. Planes(2, 4)]);
        Assert.Equal(0, game.State.Deck.Count);
        var total = CardCount.All(game.State).Count;
        Assert.Equal(5, total);

        WalkTo(game, North);
        Assert.IsType<AcknowledgePhenomenon>(game.State.Pending);
        CardCount.AssertConserved(game, total);

        var done = Choose(game, "continue");
        var reminder = Assert.Single(done.Events.OfType<Reminder>());
        Assert.Equal(ph, reminder.Source);
        Assert.Equal(NoPlane, reminder.Text);
        Assert.False(reminder.MustAcknowledge);
        Assert.DoesNotContain(done.Events, e => e is Planeswalked);
        Assert.Null(game.State.Pending);
        Assert.Null(game.State.Walk);
        Assert.False(game.State.Map.ContainsKey(North));
        Assert.Equal("p1", game.State.Active.Single().Name);
        Assert.Equal([ph], game.State.Deck.Cards);
        CardCount.AssertConserved(game, total);
    }

    [Fact]
    public void OnMap_MergeOnTheMap_BothPlanesTakeTheCell()
    {
        var merge = Phenomenon("merge", B("phenomenonMergePlanes"));
        var game = Started([Plane("p1"), merge, .. Planes(2, 10)]);
        var total = CardCount.All(game.State).Count;

        WalkTo(game, North);
        var ack = Assert.IsType<AcknowledgePhenomenon>(game.State.Pending);
        Assert.Equal(["p5", "p6"], ack.Revealed.Select(c => c.Name));
        CardCount.AssertConserved(game, total);

        Choose(game, "continue");
        Assert.Equal(["p5", "p6"], game.State.Active.Select(c => c.Name));
        Assert.Equal(merge, game.State.Deck.Cards[^1]);
        CardCount.AssertConserved(game, total);
    }

    [Fact]
    public void OnMap_PickToTopOnTheMap_ChosenPlaneTakesTheCell()
    {
        var pick = Phenomenon("pick", B("phenomenonPickToTop", ("reveal", "3")));
        var game = Started([Plane("p1"), pick, .. Planes(2, 10)]);
        var total = CardCount.All(game.State).Count;

        WalkTo(game, North);
        Assert.IsType<PickOne>(game.State.Pending);
        CardCount.AssertConserved(game, total);

        var done = Choose(game, "test:p7");
        Assert.Single(done.Events.OfType<Planeswalked>());
        Assert.Equal("p7", game.State.Active.Single().Name);
        Assert.Equal(pick, game.State.Deck.Cards[^1]);
        CardCount.AssertConserved(game, total);
    }

    [Fact]
    public void OnMap_ActiveNeverContainsPhenomenon()
    {
        var cards = new List<CardDef>();
        for (var i = 1; i <= 30; i++)
        {
            cards.Add((i % 10) switch
            {
                0 => Phenomenon($"ph{i}", B("phenomenonMergePlanes")),
                3 => Phenomenon($"ph{i}", B("phenomenonPickToTop", ("reveal", "3"))),
                6 => Phenomenon($"ph{i}", B("persistUntilPlaneswalk")),
                _ => Plane($"p{i}"),
            });
        }
        Assert.Equal(9, cards.Count(c => c.Kind == CardKind.Phenomenon)); // 30 %

        var game = GameFactory.Create(cards, OnMap);
        Assert.True(game.Start().Ok);
        var chooser = new Random(7);
        var sawPhenomenonOnMap = false;
        var encounters = 0;

        void Check()
        {
            Assert.DoesNotContain(game.State.Active, c => c.Kind == CardKind.Phenomenon);
            CardCount.AssertConserved(game, 30);
            sawPhenomenonOnMap |= game.State.Map.Values.SelectMany(l => l).Any(c => c.Kind == CardKind.Phenomenon);
        }

        Check();
        for (var walk = 0; walk < 20; walk++)
        {
            Assert.True(game.BeginWalk().Ok, game.WalkBlockedReason);
            var choosing = Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
            var all = choosing.Targets.Concat(choosing.HellrideTargets).ToList();
            var r = game.WalkTo(all[chooser.Next(all.Count)]);
            Assert.True(r.Ok, r.Reason);
            encounters += r.Events.OfType<PhenomenonEncountered>().Count();
            Check();
            for (var step = 0; step < 40 && game.State.Pending is not null; step++)
            {
                r = game.State.Pending switch
                {
                    AcknowledgePhenomenon => game.Choose("continue"),
                    PickOne p => game.Choose(p.Options[chooser.Next(p.Options.Count)].Id),
                    var other => throw new Xunit.Sdk.XunitException($"Unexpected pending {other}"),
                };
                Assert.True(r.Ok, r.Reason);
                encounters += r.Events.OfType<PhenomenonEncountered>().Count();
                Check();
            }
            Assert.Null(game.State.Pending);
        }

        Assert.True(sawPhenomenonOnMap);
        Assert.True(encounters > 0);
    }

    [Fact]
    public void OnMap_MapSnapshot_HeldAcrossPhenomenonRemoval()
    {
        var ph = Phenomenon("ph");
        var game = Started([Plane("p1"), ph, .. Planes(2, 5)]);
        var before = game.State.Map;
        var northCell = before[North];
        Assert.Equal([ph], northCell);

        WalkTo(game, North);

        Assert.False(game.State.Map.ContainsKey(North));
        Assert.Equal([ph], before[North]);
        Assert.Equal([ph], northCell);
    }

    [Fact]
    public void OnMap_UndoAcrossEncounter_RestoresExactState()
    {
        var ph = Phenomenon("ph", B("persistUntilPlaneswalk"));
        var game = Started([Plane("p1"), ph, .. Planes(2, 10)]);
        var beforeWalk = game.State.Clone();

        WalkTo(game, North);
        var duringEncounter = game.State.Clone();
        Choose(game, "continue");
        Assert.Equal([ph], game.State.PersistentPhenomena);

        Assert.True(game.Undo().Ok);
        GameStateAssert.Equal(duringEncounter, game.State);
        Assert.True(game.Undo().Ok); // WalkTo
        Assert.True(game.Undo().Ok); // BeginWalk
        GameStateAssert.Equal(beforeWalk, game.State);
        Assert.Equal([ph], game.State.Map[North]);
    }
}
