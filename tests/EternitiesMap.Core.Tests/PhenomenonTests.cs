using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Geometry;
using EternitiesMap.Core.State;
using EternitiesMap.Core.Tests.TestSupport;
using static EternitiesMap.Core.Tests.TestSupport.TestCards;

namespace EternitiesMap.Core.Tests;

public class PhenomenonTests
{
    private const string PickPurpose = "Choose the plane to put on top of the planar deck";
    private static readonly Coord East = new(1, 0);
    private static readonly Coord West = new(-1, 0);
    private static readonly Coord NorthEast = new(1, 1);

    private static List<CardDef> Planes(int n) => Enumerable.Range(1, n).Select(i => Plane($"p{i}")).ToList();

    private static GameSettings Classic(int walk = 0, int hellride = 25) =>
        new() { PhenomenonMode = PhenomenonMode.Classic, PhenomenonWalkChance = walk, PhenomenonHellrideChance = hellride };

    private static readonly GameSettings Official = new() { PhenomenonMode = PhenomenonMode.Official };

    /// <summary>
    /// Starts a game whose shuffle keeps card order (deck cards in list order: origin, N, S, E, W, then the deck),
    /// followed by <paramref name="rolls"/>. Any further random call throws.
    /// </summary>
    private static Game Started(IEnumerable<CardDef> cards, GameSettings settings, params int[] rolls)
    {
        var list = cards.ToList();
        var deckSize = settings.PhenomenonMode == PhenomenonMode.Official
            ? list.Count
            : list.Count(c => c.Kind == CardKind.Plane);
        var identity = Enumerable.Range(1, deckSize - 1).Reverse();
        var game = GameFactory.Create(list, settings, new ScriptedRandom([.. identity, .. rolls]));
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

    private static int Total(Game g) => g.State.Deck.Count + g.State.Map.Values.Sum(l => l.Count);

    // ---- Classic ----

    [Fact]
    public void Classic_ChanceZero_NeverEncounters()
    {
        var ph = Phenomenon("ph");
        var game = Started([.. Planes(20), ph], Classic(walk: 0, hellride: 0));

        var r1 = WalkTo(game, NorthEast);
        Assert.Equal("p6", game.State.Active.Single().Name); // hellride drew the deck top
        var r2 = WalkTo(game, West); // no cull, so no shuffle

        Assert.DoesNotContain(r1.Events.Concat(r2.Events), e => e is PhenomenonEncountered);
        Assert.Null(game.State.Pending);
    }

    [Fact]
    public void Classic_Hellride_ScriptedRoll_EncountersAndKeepsInPool()
    {
        var ph = Phenomenon("ph");
        var game = Started([.. Planes(20), ph], Classic(), 0, 0);
        var mapBefore = game.State.Map.Count;

        var r = WalkTo(game, NorthEast);

        Assert.Equal(ph, Assert.Single(r.Events.OfType<PhenomenonEncountered>()).Card);
        Assert.DoesNotContain(r.Events, e => e is Planeswalked);
        var ack = Assert.IsType<AcknowledgePhenomenon>(game.State.Pending);
        Assert.Equal(ph, ack.Phenomenon);
        Assert.Empty(ack.Revealed);
        Assert.Equal("p1", game.State.Active.Single().Name);
        Assert.Equal(mapBefore, game.State.Map.Count);

        var done = Choose(game, "continue");
        Assert.True(Assert.Single(done.Events.OfType<Planeswalked>()).Hellride);
        Assert.Equal("p6", game.State.Active.Single().Name);
        Assert.Null(game.State.Pending);
        Assert.Null(game.State.Walk);
        Assert.Equal([ph], game.State.PhenomenonPool);
    }

    [Fact]
    public void Classic_Hellride_RollAtChance_DoesNotEncounter()
    {
        var game = Started([.. Planes(20), Phenomenon("ph")], Classic(), 25);
        var r = WalkTo(game, NorthEast);
        Assert.DoesNotContain(r.Events, e => e is PhenomenonEncountered);
        Assert.Equal("p6", game.State.Active.Single().Name);
    }

    [Fact]
    public void Classic_IneligibleWhenDeckTooSmall()
    {
        // 8 planes: 5 on the map, 3 left; the pick-to-top phenomenon needs 5.
        var pick = Phenomenon("pick", B("phenomenonPickToTop"));
        var plain = Phenomenon("plain");

        // Only the ineligible card in the pool: no roll at all (a random call would throw).
        var alone = Started([.. Planes(8), pick], Classic(hellride: 100));
        var r1 = WalkTo(alone, NorthEast);
        Assert.DoesNotContain(r1.Events, e => e is PhenomenonEncountered);

        // With an eligible card too, the pick is among the eligible ones only (NextInt(1)).
        var both = Started([.. Planes(8), pick, plain], Classic(hellride: 100), 0, 0);
        var r2 = WalkTo(both, NorthEast);
        Assert.Equal(plain, Assert.Single(r2.Events.OfType<PhenomenonEncountered>()).Card);
    }

    // ---- Official ----

    [Fact]
    public void Official_Hellride_DrawsPhenomenon_EncountersThenPlaneTakesCell()
    {
        var ph = Phenomenon("ph");
        var game = Started([.. Planes(5), ph, Plane("p6"), Plane("p7")], Official);

        var r = WalkTo(game, NorthEast);
        Assert.Equal(ph, Assert.Single(r.Events.OfType<PhenomenonEncountered>()).Card);
        Assert.IsType<AcknowledgePhenomenon>(game.State.Pending);
        Assert.Equal(["p6", "p7"], game.State.Deck.Cards.Select(c => c.Name)); // held out while resolving

        var done = Choose(game, "continue");
        Assert.True(Assert.Single(done.Events.OfType<Planeswalked>()).Hellride);
        Assert.Equal("p6", game.State.Active.Single().Name);
        // ph went to the bottom; filling the two new neighbours drew p7 and skipped ph.
        Assert.Equal(["ph"], game.State.Deck.Cards.Select(c => c.Name));
        Assert.Contains(game.State.Map.Values, l => l[0].Name == "p7");
        Assert.Null(game.State.Pending);
    }

    [Fact]
    public void Official_OrthogonalWalk_NeverEncounters()
    {
        var game = Started([.. Planes(5), Phenomenon("ph"), .. Planes(12).Skip(5)], Official);
        var r = WalkTo(game, East);
        Assert.DoesNotContain(r.Events, e => e is PhenomenonEncountered);
        Assert.Null(game.State.Pending);
    }

    [Fact]
    public void Official_FillSkipsPhenomena()
    {
        var ph = Phenomenon("ph");
        var game = Started([Plane("p1"), ph, .. Planes(5).Skip(1)], Official);

        Assert.Equal(5, game.State.Map.Count);
        Assert.All(game.State.Map.Values.SelectMany(l => l), c => Assert.Equal(CardKind.Plane, c.Kind));
        Assert.Equal("p2", game.State.CellOrNull(Coord.Orthogonals[0])![0].Name);
        Assert.Equal([ph], game.State.Deck.Cards);
    }

    [Fact]
    public void Official_AllPhenomenaDeck_Terminates()
    {
        var phenomena = Enumerable.Range(1, 3).Select(i => Phenomenon($"ph{i}")).ToList();
        var game = Started([Plane("p1"), .. phenomena], Official);

        // Filling gave up: only the origin is occupied, every phenomenon is back in the deck.
        Assert.Single(game.State.Map);
        Assert.Equal(3, game.State.Deck.Count);

        var r = WalkTo(game, NorthEast);
        var encounters = r.Events.OfType<PhenomenonEncountered>().Count();
        ActionResult last = r;
        for (var i = 0; i < 20 && game.State.Pending is AcknowledgePhenomenon; i++)
        {
            last = Choose(game, "continue");
            encounters += last.Events.OfType<PhenomenonEncountered>().Count();
        }

        Assert.Equal(3, encounters);
        Assert.Null(game.State.Pending);
        Assert.Null(game.State.Walk);
        var reminder = Assert.Single(last.Events.OfType<Reminder>());
        Assert.Equal("No plane could be drawn — the planeswalk is cancelled", reminder.Text);
        Assert.False(reminder.MustAcknowledge);
        Assert.Equal(CardKind.Phenomenon, reminder.Source.Kind);
        Assert.DoesNotContain(last.Events, e => e is Planeswalked);
        Assert.Equal("p1", game.State.Active.Single().Name);
        Assert.Single(game.State.Map);
        Assert.Equal(3, game.State.Deck.Count);
    }

    // ---- Official: conservation (deck + map + pool + held-out cards stays constant) ----

    /// <summary>Resolves every phenomenon "continue" in turn, asserting conservation after each step.</summary>
    private static void ContinueAll(Game game, int total)
    {
        for (var i = 0; i < 20 && game.State.Pending is AcknowledgePhenomenon; i++)
        {
            Choose(game, "continue");
            CardCount.AssertConserved(game, total);
        }
        Assert.Null(game.State.Pending);
    }

    [Fact]
    public void Official_Merge_ConservesCards()
    {
        var merge = Phenomenon("merge", B("phenomenonMergePlanes"));
        var game = Started([.. Planes(5), merge, .. Planes(10).Skip(5)], Official);
        var total = CardCount.All(game.State).Count;
        Assert.Equal(11, total);

        WalkTo(game, NorthEast);
        var ack = Assert.IsType<AcknowledgePhenomenon>(game.State.Pending);
        Assert.Equal(["p6", "p7"], ack.Revealed.Select(c => c.Name));
        CardCount.AssertConserved(game, total);

        ContinueAll(game, total);
        Assert.Equal(["p6", "p7"], game.State.Active.Select(c => c.Name));
        Assert.Contains(merge, game.State.Deck.Cards);
    }

    [Fact]
    public void Official_PickToTop_ConservesCards()
    {
        var pick = Phenomenon("pick", B("phenomenonPickToTop", ("reveal", "3")));
        var game = Started([.. Planes(5), pick, .. Planes(10).Skip(5)], Official);
        var total = CardCount.All(game.State).Count;

        WalkTo(game, NorthEast);
        Assert.IsType<PickOne>(game.State.Pending);
        CardCount.AssertConserved(game, total);

        var done = Choose(game, "test:p7");
        Assert.Single(done.Events.OfType<Planeswalked>());
        Assert.Equal("p7", game.State.Active.Single().Name);
        Assert.Null(game.State.Pending);
        CardCount.AssertConserved(game, total);
    }

    [Fact]
    public void Official_PickToTop_RevealsExactTopCardsIncludingPhenomena()
    {
        var pick = Phenomenon("pick", B("phenomenonPickToTop", ("reveal", "3")));
        var ph = Phenomenon("ph");
        var game = Started([.. Planes(5), pick, Plane("p6"), ph, Plane("p7"), Plane("p8"), Plane("p9"), Plane("p10")], Official);
        var total = CardCount.All(game.State).Count;

        WalkTo(game, NorthEast);
        var pending = Assert.IsType<PickOne>(game.State.Pending);
        Assert.Equal(["p6", "ph", "p7"], pending.Options.Select(c => c.Name));
        Assert.Equal(["p8", "p9", "p10"], game.State.Deck.Cards.Select(c => c.Name));
        CardCount.AssertConserved(game, total);

        var done = Choose(game, "test:p6");
        Assert.Single(done.Events.OfType<Planeswalked>());
        Assert.Equal("p6", game.State.Active.Single().Name);
        // Filling the new neighbours drew p8 and p9; the rest stay in the deck with the bottomed cards.
        Assert.Equal(["p10", "ph", "p7", "pick"], game.State.Deck.Cards.Select(c => c.Name));
        CardCount.AssertConserved(game, total);
    }

    [Fact]
    public void Official_RedrawChain_EveryPersistingPhenomenonPersists_ConservesCards()
    {
        var ph1 = Phenomenon("ph1", B("persistUntilPlaneswalk"));
        var ph2 = Phenomenon("ph2", B("persistUntilPlaneswalk"));
        var plain = Phenomenon("plain");
        var game = Started([.. Planes(5), ph1, plain, ph2, .. Planes(8).Skip(5)], Official);
        var total = CardCount.All(game.State).Count;

        var r = WalkTo(game, NorthEast);
        Assert.Equal(ph1, Assert.Single(r.Events.OfType<PhenomenonEncountered>()).Card);
        CardCount.AssertConserved(game, total);

        ContinueAll(game, total);
        Assert.Equal("p6", game.State.Active.Single().Name);
        Assert.Equal([ph1, ph2], game.State.PersistentPhenomena);

        WalkTo(game, West); // the next walk ends them
        Assert.Empty(game.State.PersistentPhenomena);
    }

    [Fact]
    public void Official_PickToTopReencountersPersistentPhenomenon_ListedOnce_ConservesCards()
    {
        var ph = Phenomenon("ph1", B("persistUntilPlaneswalk"));
        var pick = Phenomenon("pick", B("phenomenonPickToTop", ("reveal", "3")));
        var game = Started([.. Planes(5), ph, pick, .. Planes(7).Skip(5)], Official);
        var total = CardCount.All(game.State).Count;
        Assert.Equal(9, total);

        var r = WalkTo(game, NorthEast);
        Assert.Equal(ph, Assert.Single(r.Events.OfType<PhenomenonEncountered>()).Card);
        Assert.IsType<AcknowledgePhenomenon>(game.State.Pending);
        CardCount.AssertConserved(game, total);

        var pickResult = Choose(game, "continue");
        Assert.Equal(pick, Assert.Single(pickResult.Events.OfType<PhenomenonEncountered>()).Card);
        var pending = Assert.IsType<PickOne>(game.State.Pending);
        Assert.Contains(ph, pending.Options);
        CardCount.AssertConserved(game, total);

        var chosen = Choose(game, "test:ph1");
        Assert.Equal(ph, Assert.Single(chosen.Events.OfType<PhenomenonEncountered>()).Card);
        Assert.IsType<AcknowledgePhenomenon>(game.State.Pending);
        CardCount.AssertConserved(game, total);

        var done = Choose(game, "continue");
        Assert.Single(done.Events.OfType<Planeswalked>());
        Assert.Null(game.State.Pending);
        Assert.Null(game.State.Walk);
        Assert.Equal(ph, Assert.Single(game.State.PersistentPhenomena));
        CardCount.AssertConserved(game, total);
    }

    [Fact]
    public void Official_AllPhenomenaChainCancelled_PersistentPhenomenonStillListed_ConservesCards()
    {
        var ph1 = Phenomenon("ph1", B("persistUntilPlaneswalk"));
        var ph2 = Phenomenon("ph2");
        var game = Started([Plane("p1"), ph1, ph2], Official);
        var total = CardCount.All(game.State).Count;
        Assert.Equal(3, total);

        var r = WalkTo(game, NorthEast);
        var encounters = r.Events.OfType<PhenomenonEncountered>().Count();
        ActionResult last = r;
        for (var i = 0; i < 20 && game.State.Pending is AcknowledgePhenomenon; i++)
        {
            last = Choose(game, "continue");
            encounters += last.Events.OfType<PhenomenonEncountered>().Count();
            CardCount.AssertConserved(game, total);
        }

        Assert.Equal(2, encounters);
        Assert.Null(game.State.Pending);
        Assert.Null(game.State.Walk);
        var reminder = Assert.Single(last.Events.OfType<Reminder>());
        Assert.Equal("No plane could be drawn — the planeswalk is cancelled", reminder.Text);
        Assert.Equal(ph2, reminder.Source);
        Assert.False(reminder.MustAcknowledge);
        Assert.DoesNotContain(last.Events, e => e is Planeswalked);
        Assert.Equal("p1", game.State.Active.Single().Name);
        Assert.Single(game.State.Map);
        Assert.False(game.State.Map.ContainsKey(NorthEast));
        Assert.Equal(ph1, Assert.Single(game.State.PersistentPhenomena));
        Assert.Equal([ph1, ph2], game.State.Deck.Cards);
        CardCount.AssertConserved(game, total);
    }

    [Fact]
    public void Official_MergeWithFewerThanTwoPlanes_FallsBack_ConservesCards()
    {
        var merge = Phenomenon("merge", B("phenomenonMergePlanes"));
        var ph = Phenomenon("ph");
        var game = Started([.. Planes(5), merge, ph, Plane("p6")], Official);
        var total = CardCount.All(game.State).Count;

        WalkTo(game, NorthEast);
        var ack = Assert.IsType<AcknowledgePhenomenon>(game.State.Pending);
        Assert.Equal(merge, ack.Phenomenon);
        Assert.Empty(ack.Revealed); // only one plane found: plain phenomenon instead
        CardCount.AssertConserved(game, total);

        ContinueAll(game, total);
        Assert.Equal("p6", game.State.Active.Single().Name);
        Assert.Null(game.State.Walk);
    }

    // The redraw chain's budget assumes phenomena already met stay behind every card still to be drawn. A merge
    // that finds fewer than two planes must therefore leave the deck order alone: rotating it would bring the
    // earlier phenomenon back in front of the last plane and cancel a walk that could have completed.
    [Fact]
    public void Official_MergeFallbackAfterAnEarlierPhenomenon_StillReachesTheLastPlane()
    {
        var merge = Phenomenon("merge", B("phenomenonMergePlanes"));
        var ph = Phenomenon("ph");
        var game = Started([.. Planes(5), ph, merge, Plane("p6")], Official);
        var total = CardCount.All(game.State).Count;

        var encountered = new List<string>();
        encountered.AddRange(WalkTo(game, NorthEast).Events.OfType<PhenomenonEncountered>().Select(e => e.Card.Name));
        for (var i = 0; i < total && game.State.Pending is AcknowledgePhenomenon; i++)
            encountered.AddRange(Choose(game, "continue").Events.OfType<PhenomenonEncountered>().Select(e => e.Card.Name));

        Assert.Equal([ph.Name, merge.Name], encountered); // each phenomenon met exactly once
        Assert.Equal("p6", game.State.Active.Single().Name);
        Assert.Null(game.State.Walk);
        CardCount.AssertConserved(game, total);
    }

    [Fact]
    public void Classic_BrokenEncounterBehaviour_FallsBackToAcknowledge()
    {
        var registry = Core.Behaviours.BehaviourRegistry.CreateDefault();
        registry.Register("claimsWithoutPending", _ => new ClaimsWithoutPending());
        var ph = Phenomenon("ph", B("claimsWithoutPending"));
        var cards = Planes(12).Append(ph).ToList();
        var settings = Classic(hellride: 100);
        var identity = Enumerable.Range(1, 11).Reverse();
        var game = GameFactory.Create(cards, settings, new ScriptedRandom([.. identity, 0, 0]), registry: registry);
        Assert.True(game.Start().Ok);

        var r = WalkTo(game, NorthEast);
        Assert.Equal(ph, Assert.Single(r.Events.OfType<PhenomenonEncountered>()).Card);
        var ack = Assert.IsType<AcknowledgePhenomenon>(game.State.Pending);
        Assert.Equal(ph, ack.Phenomenon);
        Assert.True(game.Choose("continue").Ok);
        Assert.Null(game.State.Pending);
        Assert.Null(game.State.Walk);
    }

    private sealed class ClaimsWithoutPending : Core.Behaviours.IBehaviour
    {
        public bool OnEncounteredAsPhenomenon(Core.Behaviours.IBehaviourContext ctx, CardDef self) => true;
    }

    // ---- pick to top ----

    [Fact]
    public void PickToTop_ChosenBecomesHellrideDestination()
    {
        var pick = Phenomenon("pick", B("phenomenonPickToTop", ("reveal", "3")));
        var game = Started([.. Planes(12), pick], Classic(), 0, 0);

        WalkTo(game, NorthEast);
        var pending = Assert.IsType<PickOne>(game.State.Pending);
        Assert.Equal(pick, pending.Source);
        Assert.Equal(PickPurpose, pending.Purpose);
        Assert.Equal(["p6", "p7", "p8"], pending.Options.Select(c => c.Name));
        Assert.Equal(["p9", "p10", "p11", "p12"], game.State.Deck.Cards.Select(c => c.Name)); // held out

        var done = Choose(game, "test:p8");
        Assert.Single(done.Events.OfType<Planeswalked>());
        Assert.Equal("p8", game.State.Active.Single().Name);
        // Others went to the bottom in revealed order; filling after the walk then drew p9 and p10.
        Assert.Equal(["p11", "p12", "p6", "p7"], game.State.Deck.Cards.Select(c => c.Name));
    }

    [Fact]
    public void PickToTop_EmitsCardMovedInDeck_OthersBottomChosenTop()
    {
        var pick = Phenomenon("pick", B("phenomenonPickToTop", ("reveal", "3")));
        var game = Started([.. Planes(12), pick], Classic(), 0, 0);
        WalkTo(game, NorthEast);

        var done = Choose(game, "test:p7");
        Assert.Equal(["p6:False", "p8:False", "p7:True"],
            done.Events.OfType<CardMovedInDeck>().Select(e => $"{e.Card.Name}:{e.ToTop}"));
    }

    [Fact]
    public void PickToTop_OrthogonalWalk_ChosenOnTopThenWalkCompletesWithoutDrawing()
    {
        var pick = Phenomenon("pick", B("phenomenonPickToTop", ("reveal", "3")));
        var game = Started([.. Planes(12), pick], Classic(walk: 100), 0, 0);

        WalkTo(game, East);
        Choose(game, "test:p7");

        Assert.Equal("p4", game.State.Active.Single().Name);
        // Filling after the walk drew the chosen card first (into north).
        Assert.Equal("p7", game.State.CellOrNull(Coord.Orthogonals[0])![0].Name);
    }

    [Fact]
    public void PickToTop_InvalidChoice_Refused()
    {
        var pick = Phenomenon("pick", B("phenomenonPickToTop", ("reveal", "3")));
        var game = Started([.. Planes(12), pick], Classic(), 0, 0);
        WalkTo(game, NorthEast);
        var pending = game.State.Pending;

        var r = game.Choose("test:p12");
        Assert.False(r.Ok);
        Assert.Equal("That isn't one of the choices", r.Reason);
        Assert.Same(pending, game.State.Pending);
        Assert.Equal("That isn't one of the choices", game.Choose("continue").Reason);
    }

    // ---- merge ----

    [Fact]
    public void MergedPlanes_BothActive_AfterWalk()
    {
        var merge = Phenomenon("merge", B("phenomenonMergePlanes"));
        var game = Started([.. Planes(12), merge], Classic(), 0, 0);
        var total = Total(game);

        WalkTo(game, NorthEast);
        var ack = Assert.IsType<AcknowledgePhenomenon>(game.State.Pending);
        Assert.Equal(merge, ack.Phenomenon);
        Assert.Equal(["p6", "p7"], ack.Revealed.Select(c => c.Name));
        Assert.Equal(5, game.State.Deck.Count); // both held out

        var done = Choose(game, "continue");
        Assert.Equal(["p6", "p7"], game.State.Active.Select(c => c.Name));
        Assert.Equal(["p6", "p7"], Assert.Single(done.Events.OfType<Planeswalked>()).To.Select(c => c.Name));
        Assert.Equal(total, Total(game));
        Assert.Equal("p8", game.State.CellOrNull(Coord.Orthogonals[0])![0].Name); // no extra draw
    }

    [Fact]
    public void MergedPlanes_ChaosAndLeaveFireForBoth()
    {
        BehaviourDef[] special = [B("counterOnChaos", ("amount", "1")), B("onLeaveReminder", ("message", "{card} had {counters}"))];
        var a = new CardDef("test:a", "a", CardKind.Plane, "c", special);
        var b = new CardDef("test:b", "b", CardKind.Plane, "c", special);
        var merge = Phenomenon("merge", B("phenomenonMergePlanes"));
        var game = Started([.. Planes(5), a, b, .. Planes(12).Skip(5), merge], Classic(), 0, 0);

        WalkTo(game, NorthEast);
        Choose(game, "continue");
        Assert.Equal([a, b], game.State.Active);

        var chaos = game.RollChaos();
        Assert.True(chaos.Ok, chaos.Reason);
        Assert.Equal(1, game.State.GetCounters(a));
        Assert.Equal(1, game.State.GetCounters(b));
        Assert.Equal(2, chaos.Events.OfType<ChaosRolled>().Count(e => e.Automated));

        // West is p2 after the hellride; walking there culls nothing.
        var away = WalkTo(game, West);
        var reminders = away.Events.OfType<Reminder>().ToList();
        Assert.Equal(["a had 1", "b had 1"], reminders.Select(r => r.Text));
        Assert.Equal("p2", game.State.Active.Single().Name);
        Assert.Equal([a, b], game.State.CellOrNull(East));
        Assert.Equal(0, game.State.GetCounters(a));
        Assert.Equal(0, game.State.GetCounters(b));
    }

    [Fact]
    public void MergedPlanes_OrthogonalTarget_ExistingCardReturnedToBottom()
    {
        var merge = Phenomenon("merge", B("phenomenonMergePlanes"));
        var game = Started([.. Planes(20), merge], Classic(walk: 100), 0, 0);
        var total = Total(game);

        WalkTo(game, East);
        var done = Choose(game, "continue");

        Assert.Equal(["p6", "p7"], game.State.Active.Select(c => c.Name));
        Assert.Equal("p4", game.State.Deck.Cards[^1].Name);
        Assert.Contains(done.Events.OfType<CardsReturned>(), e => e.Cards.Any(c => c.Name == "p4"));
        Assert.Equal(total, Total(game));
        Assert.Equal("p1", game.State.CellOrNull(new Coord(-1, 0))![0].Name);
    }

    // ---- persist ----

    [Fact]
    public void Persist_ShownUntilNextWalk()
    {
        var ph = Phenomenon("ph", B("persistUntilPlaneswalk"));
        var game = Started([.. Planes(20), ph], Classic(), 0, 0);

        WalkTo(game, NorthEast);
        Assert.Empty(game.State.PersistentPhenomena); // only once the walk completes
        Choose(game, "continue");
        Assert.Equal([ph], game.State.PersistentPhenomena);

        WalkTo(game, West); // walk chance 0: no roll; nothing culled
        Assert.Empty(game.State.PersistentPhenomena);
    }

    [Fact]
    public void Persist_Behaviour_SetsFlag()
    {
        Assert.True(BehaviourRegistryTryCreate("persistUntilPlaneswalk").PersistsUntilPlaneswalk);
        Assert.False(BehaviourRegistryTryCreate("phenomenonMergePlanes").PersistsUntilPlaneswalk);
        Assert.Equal(2, BehaviourRegistryTryCreate("phenomenonMergePlanes").RequiredDeckCards);
        Assert.Equal(5, BehaviourRegistryTryCreate("phenomenonPickToTop").RequiredDeckCards);
    }

    private static IBehaviour BehaviourRegistryTryCreate(string type)
    {
        Assert.True(BehaviourRegistry.CreateDefault().TryCreate(B(type), out var b, out var error), error);
        return b!;
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public void PickToTop_RevealBelowOne_Rejected(string reveal)
    {
        var ok = BehaviourRegistry.CreateDefault()
            .TryCreate(B("phenomenonPickToTop", ("reveal", reveal)), out _, out var error);
        Assert.False(ok);
        Assert.Equal("Behaviour \"phenomenonPickToTop\": \"reveal\" must be at least 1", error);
    }

    // ---- off ----

    [Fact]
    public void Off_NoEncounters_PoolEmpty()
    {
        var settings = new GameSettings { PhenomenonMode = PhenomenonMode.Off, PhenomenonWalkChance = 100, PhenomenonHellrideChance = 100 };
        var game = Started([.. Planes(20), Phenomenon("ph")], settings);
        Assert.Empty(game.State.PhenomenonPool);

        var r1 = WalkTo(game, NorthEast);
        var r2 = WalkTo(game, West);
        Assert.DoesNotContain(r1.Events.Concat(r2.Events), e => e is PhenomenonEncountered);
        Assert.Null(game.State.Pending);
    }

    // ---- state ----

    [Fact]
    public void Clone_IncludesWalkInProgress()
    {
        var game = Started([.. Planes(20), Phenomenon("ph")], Classic(), 0, 0);
        WalkTo(game, NorthEast);
        var walk = game.State.Walk;
        Assert.Equal(new WalkInProgress(NorthEast, true, game.State.PhenomenonPool[0]), walk);

        var clone = game.State.Clone();
        Choose(game, "continue");
        Assert.Null(game.State.Walk);
        Assert.Equal(walk, clone.Walk);
    }
}
