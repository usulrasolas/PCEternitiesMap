using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Core.State;
using EternitiesMap.Core.Tests.TestSupport;
using static EternitiesMap.Core.Tests.TestSupport.TestCards;

namespace EternitiesMap.Core.Tests.Behaviours;

public class ChaosPickTests
{
    private static CardDef Special(params BehaviourDef[] b) => new("test:special", "Special", CardKind.Plane, "c", b);

    /// <summary>Starts a game with <paramref name="special"/> at the origin and <paramref name="deckAfterStart"/> cards left in the deck.</summary>
    private static Game StartedWith(CardDef special, int deckAfterStart)
    {
        for (var seed = 1; seed < 500; seed++)
        {
            var cards = new List<CardDef> { special };
            cards.AddRange(Enumerable.Range(1, 4 + deckAfterStart).Select(i => Plane($"f{i}")));
            var game = GameFactory.Create(cards, null, new SystemRandom(seed));
            Assert.True(game.Start().Ok);
            if (game.State.Active[0] == special && game.State.Deck.Count == deckAfterStart) return game;
        }
        throw new InvalidOperationException("No seed put the special card at the origin");
    }

    [Fact]
    public void ChaosReveal_ThreeCards_DoneReturnsToBottomInOrder()
    {
        var card = Special(B("chaosRevealResolve", ("count", "3")));
        var game = StartedWith(card, 5);
        var before = game.State.Deck.Cards.ToList();

        var r = game.RollChaos();
        Assert.True(r.Ok);
        Assert.Contains(r.Events, e => e is ChaosRolled { Automated: true });
        var pending = Assert.IsType<RevealResolve>(game.State.Pending);
        Assert.Equal(card, pending.Source);
        Assert.Equal(before.Take(3), pending.Cards);
        Assert.Equal(before.Skip(3), game.State.Deck.Cards); // held out of the deck while pending

        var done = game.Choose("done");
        Assert.True(done.Ok);
        Assert.Null(game.State.Pending);
        Assert.Equal(before.Skip(3).Concat(before.Take(3)), game.State.Deck.Cards);
    }

    [Fact]
    public void ChaosReveal_RefusedWhenDeckTooSmall()
    {
        var card = Special(B("chaosRevealResolve", ("count", "3")));
        var game = StartedWith(card, 2);
        var before = game.State.Deck.Cards.ToList();
        var reason = game.ChaosBlockedReason;
        Assert.NotNull(reason);

        var r = game.RollChaos();
        Assert.False(r.Ok);
        Assert.Equal(reason, r.Reason);
        Assert.Equal(before, game.State.Deck.Cards);
        Assert.Null(game.State.Pending);
    }

    [Fact]
    public void ChaosScry_Bottom_MovesTopToBottom()
    {
        var card = Special(B("chaosScryTop", ("count", "1")));
        var game = StartedWith(card, 4);
        var before = game.State.Deck.Cards.ToList();

        var r = game.RollChaos();
        var pending = Assert.IsType<ScryTop>(game.State.Pending);
        Assert.Equal(before[0], pending.Card);
        Assert.Equal(before, game.State.Deck.Cards); // stays in the deck
        Assert.Contains(r.Events, e => e is ChaosRolled { Automated: true });

        Assert.True(game.Choose("bottom").Ok);
        Assert.Null(game.State.Pending);
        Assert.Equal(before.Skip(1).Append(before[0]), game.State.Deck.Cards);
    }

    [Fact]
    public void ChaosScry_Top_KeepsOrder()
    {
        var card = Special(B("chaosScryTop", ("count", "1")));
        var game = StartedWith(card, 4);
        var before = game.State.Deck.Cards.ToList();
        game.RollChaos();
        Assert.True(game.Choose("top").Ok);
        Assert.Null(game.State.Pending);
        Assert.Equal(before, game.State.Deck.Cards);
    }

    [Theory]
    [InlineData("top", true)]
    [InlineData("bottom", false)]
    public void ChaosScry_Choice_EmitsCardMovedInDeck(string choice, bool toTop)
    {
        var card = Special(B("chaosScryTop", ("count", "1")));
        var game = StartedWith(card, 4);
        var top = game.State.Deck.Cards[0];
        game.RollChaos();
        var r = game.Choose(choice);
        Assert.Equal(new CardMovedInDeck(top, toTop), Assert.Single(r.Events.OfType<CardMovedInDeck>()));
    }

    [Fact]
    public void ChaosReveal_Done_EmitsCardMovedToBottomForEach()
    {
        var card = Special(B("chaosRevealResolve", ("count", "3")));
        var game = StartedWith(card, 5);
        var revealed = game.State.Deck.Cards.Take(3).ToList();
        game.RollChaos();
        var r = game.Choose("done");
        Assert.Equal(revealed.Select(c => new CardMovedInDeck(c, false)), r.Events.OfType<CardMovedInDeck>());
    }

    [Fact]
    public void ChaosScry_CountOtherThanOne_IsRejectedAtCreation()
    {
        var registry = EternitiesMap.Core.Behaviours.BehaviourRegistry.CreateDefault();
        Assert.False(registry.TryCreate(B("chaosScryTop", ("count", "2")), out _, out var error));
        Assert.Contains("count", error);
    }

    [Fact]
    public void ChaosScry_MissingOrNonNumericCount_UsesStandardParameterErrors()
    {
        var registry = EternitiesMap.Core.Behaviours.BehaviourRegistry.CreateDefault();
        Assert.False(registry.TryCreate(B("chaosScryTop"), out _, out var missing));
        Assert.Equal("Behaviour \"chaosScryTop\" needs parameter \"count\"", missing);
        Assert.False(registry.TryCreate(B("chaosScryTop", ("count", "lots")), out _, out var bad));
        Assert.Equal("Behaviour \"chaosScryTop\": \"count\" must be a whole number", bad);
    }

    [Fact]
    public void Chaos_TwoPendingBehavioursOnOneCard_FirstPendingKept_CardsConserved()
    {
        var card = Special(B("chaosRevealResolve", ("count", "2")), B("chaosScryTop", ("count", "1")));
        var game = StartedWith(card, 2);
        var total = CardCount.All(game.State).Count;

        var r = game.RollChaos();
        Assert.True(r.Ok, r.Reason);
        var reveal = Assert.IsType<RevealResolve>(game.State.Pending);
        Assert.Equal(2, reveal.Cards.Count);
        CardCount.AssertConserved(game, total);

        Assert.True(game.Choose("done").Ok);
        Assert.Null(game.State.Pending);
        CardCount.AssertConserved(game, total);
    }

    [Fact]
    public void Chaos_ThresholdReachedWhileRevealPending_DoesNotReplacePendingOrLoseCards()
    {
        var card = Special(
            B("chaosRevealResolve", ("count", "2")),
            B("counterOnChaos", ("amount", "1")),
            B("thresholdPlaneswalk", ("count", "1")));
        var game = StartedWith(card, 5);
        var total = CardCount.All(game.State).Count;
        var deckBefore = game.State.Deck.Cards.ToList();

        var r = game.RollChaos();
        Assert.True(r.Ok, r.Reason);

        var reveal = Assert.IsType<RevealResolve>(game.State.Pending);
        Assert.Equal(card, reveal.Source);
        Assert.Equal(deckBefore.Take(2), reveal.Cards);
        Assert.Equal(deckBefore.Skip(2), game.State.Deck.Cards);
        Assert.Equal(1, game.State.GetCounters(card));
        Assert.DoesNotContain(r.Events, e => e is ForcedPlaneswalk);
        Assert.Contains(r.Events, e => e is ChaosRolled { Automated: true } c && c.Card == card);
        CardCount.AssertConserved(game, total);

        Assert.True(game.Choose("done").Ok);
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending); // the deferred forced walk
        Assert.Equal(deckBefore.Skip(2).Concat(deckBefore.Take(2)), game.State.Deck.Cards);
        CardCount.AssertConserved(game, total);
    }

    /// <summary>A card whose threshold is met by its own chaos while its reveal is still pending.</summary>
    private static CardDef RevealThenThreshold() => Special(
        B("chaosRevealResolve", ("count", "2")),
        B("counterOnChaos", ("amount", "1")),
        B("thresholdPlaneswalk", ("count", "1")));

    [Fact]
    public void Threshold_ReachedWhilePending_ForcesWalkOnceTheStepResolves()
    {
        var card = RevealThenThreshold();
        var game = StartedWith(card, 5);
        game.RollChaos();

        var done = game.Choose("done");

        Assert.True(done.Ok, done.Reason);
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
        Assert.Equal(card, Assert.Single(done.Events.OfType<ForcedPlaneswalk>()).Source);
    }

    [Fact]
    public void Threshold_DeferredThenForced_IsNotForcedAgainAfterCancel()
    {
        var game = StartedWith(RevealThenThreshold(), 5);
        game.RollChaos();
        game.Choose("done");

        var cancel = game.CancelWalk();

        Assert.True(cancel.Ok, cancel.Reason);
        Assert.Null(game.State.Pending);
        Assert.DoesNotContain(cancel.Events, e => e is ForcedPlaneswalk);
    }

    [Fact]
    public void Threshold_Deferred_SurvivesUndoOfTheResolvingChoice()
    {
        var game = StartedWith(RevealThenThreshold(), 5);
        game.RollChaos();
        game.Choose("done");

        Assert.True(game.Undo().Ok);
        Assert.IsType<RevealResolve>(game.State.Pending);
        var again = game.Choose("done");

        Assert.Contains(again.Events, e => e is ForcedPlaneswalk);
    }

    [Fact]
    public void Holodeck_SetsChoosingWalkTarget()
    {
        var card = Special(B("chaosPlaneswalkThenChaos", ("message", "{card}: planeswalk, then chaos again")));
        var game = StartedWith(card, 4);
        var r = game.RollChaos();
        Assert.Contains(r.Events, e => e is Reminder { Text: "Special: planeswalk, then chaos again", MustAcknowledge: false });
        Assert.Contains(r.Events, e => e is ChaosRolled { Automated: true });
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
    }

    [Fact]
    public void Chaos_OnlySettingPending_StillAutomated()
    {
        var card = Special(B("chaosScryTop", ("count", "1")));
        var game = StartedWith(card, 4);
        var r = game.RollChaos();
        var e = Assert.Single(r.Events);
        Assert.Equal(new ChaosRolled(card, true), e);
    }

    [Fact]
    public void Choose_InvalidId_Refused()
    {
        var card = Special(B("chaosScryTop", ("count", "1")));
        var game = StartedWith(card, 4);
        game.RollChaos();
        var r = game.Choose("sideways");
        Assert.False(r.Ok);
        Assert.Equal("That isn't one of the choices", r.Reason);
        Assert.IsType<ScryTop>(game.State.Pending);
    }

    [Fact]
    public void Choose_NothingPending_Refused()
    {
        var game = StartedWith(Special(), 4);
        var r = game.Choose("done");
        Assert.False(r.Ok);
        Assert.Equal("Nothing to choose right now", r.Reason);
    }

    [Fact]
    public void Choose_RevealResolve_RejectsScryChoice()
    {
        var card = Special(B("chaosRevealResolve", ("count", "1")));
        var game = StartedWith(card, 4);
        game.RollChaos();
        var r = game.Choose("top");
        Assert.False(r.Ok);
        Assert.Equal("That isn't one of the choices", r.Reason);
        Assert.IsType<RevealResolve>(game.State.Pending);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-2")]
    public void ChaosReveal_CountBelowOne_Rejected(string count)
    {
        var ok = Core.Behaviours.BehaviourRegistry.CreateDefault()
            .TryCreate(B("chaosRevealResolve", ("count", count)), out var b, out var error);
        Assert.False(ok);
        Assert.Null(b);
        Assert.Equal("Behaviour \"chaosRevealResolve\": \"count\" must be at least 1", error);
    }

    // ---- carried rulings ----

    [Fact]
    public void Start_RunsEnterHooksForStartingPlane()
    {
        var all = Enumerable.Range(1, 12).Select(i =>
            new CardDef($"test:p{i}", $"p{i}", CardKind.Plane, "c", [B("counterOnEnter", ("amount", "2"))])).ToList();
        var game = GameFactory.Create(all, null, new SystemRandom(3));
        var r = game.Start();
        Assert.Equal(2, game.State.GetCounters(game.State.Active[0]));
        Assert.Contains(r.Events, e => e is CountersChanged { From: 0, To: 2 });
    }

    [Fact]
    public void Start_EnterHookForcedWalk_TargetsReflectFilledMap()
    {
        var all = Enumerable.Range(1, 12).Select(i =>
            new CardDef($"test:p{i}", $"p{i}", CardKind.Plane, "c",
                [B("counterOnEnter", ("amount", "3")), B("thresholdPlaneswalk", ("count", "3"))])).ToList();
        var game = GameFactory.Create(all, null, new SystemRandom(3));
        game.Start();
        var pending = Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
        Assert.Equal(4, pending.Targets.Count);
        Assert.All(pending.Targets, t => Assert.NotNull(game.State.CellOrNull(t)));
    }

    [Fact]
    public void Threshold_FiresOnAnyIncreaseAtOrAboveCount_NotOnlyCrossing()
    {
        var card = Special(B("thresholdPlaneswalk", ("count", "2")));
        var game = StartedWith(card, 8);
        Assert.Single(game.AdjustCounter(card.Id, 2).Events.OfType<ForcedPlaneswalk>());
        Assert.True(game.CancelWalk().Ok);

        var r = game.AdjustCounter(card.Id, 1); // 2 -> 3, already past the threshold
        Assert.Single(r.Events.OfType<ForcedPlaneswalk>());
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
    }

    [Fact]
    public void Threshold_Decrease_DoesNotFire()
    {
        var card = Special(B("thresholdPlaneswalk", ("count", "2")));
        var game = StartedWith(card, 8);
        game.AdjustCounter(card.Id, 5);
        game.CancelWalk();
        var r = game.AdjustCounter(card.Id, -1);
        Assert.DoesNotContain(r.Events, e => e is ForcedPlaneswalk);
        Assert.Null(game.State.Pending);
    }

    [Fact]
    public void Threshold_NoPlaneswalkPossible_NoForcedEvent()
    {
        var card = Special(B("thresholdPlaneswalk", ("count", "2")));
        var game = GameFactory.Create([card]);
        game.Start();
        var r = game.AdjustCounter(card.Id, 2);
        Assert.True(r.Ok);
        Assert.DoesNotContain(r.Events, e => e is ForcedPlaneswalk);
        Assert.Null(game.State.Pending);
    }
}
