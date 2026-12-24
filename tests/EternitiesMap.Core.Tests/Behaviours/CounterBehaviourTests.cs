using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Engine;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Core.Settings;
using EternitiesMap.Core.State;
using EternitiesMap.Core.Tests.TestSupport;
using static EternitiesMap.Core.Tests.TestSupport.TestCards;

namespace EternitiesMap.Core.Tests.Behaviours;

public class CounterBehaviourTests
{
    private sealed class NeedsCards : IBehaviour
    {
        public int RequiredDeckCards => 99;
        public void OnChaos(IBehaviourContext ctx, CardDef self) => ctx.SetCounters(self, 50);
    }

    private sealed class WalkOnEnter : IBehaviour
    {
        public void OnEnterActive(IBehaviourContext ctx, CardDef self) => ctx.RequestPlaneswalk();
    }

    private sealed class NoSettings : IPackSettings
    {
        public string? Get(string packId, string settingId) => null;
    }

    private static CardDef Special(string name, string? counterName, params BehaviourDef[] b) =>
        new($"test:{name}", name, CardKind.Plane, counterName, b);

    /// <summary>Starts a game whose origin is <paramref name="special"/>, surrounded by plain planes.</summary>
    private static Game StartedWith(CardDef special, BehaviourRegistry? registry = null,
        IDictionary<string, string>? packSettings = null, int fillers = 12)
    {
        for (var seed = 1; seed < 500; seed++)
        {
            var cards = new List<CardDef> { special };
            cards.AddRange(Enumerable.Range(1, fillers).Select(i => Plane($"f{i}")));
            var ps = new Dictionary<string, string>(packSettings ?? new Dictionary<string, string>());
            var game = registry is null
                ? GameFactory.Create(cards, null, new SystemRandom(seed), null, ps)
                : new Game(cards, new GameSettings(), new SystemRandom(seed), registry, new DictSettings(ps));
            Assert.True(game.Start().Ok);
            if (game.State.Active[0] == special) return game;
        }
        throw new InvalidOperationException("No seed put the special card at the origin");
    }

    private sealed class DictSettings(IDictionary<string, string> v) : IPackSettings
    {
        public string? Get(string packId, string settingId) => v.TryGetValue($"{packId}/{settingId}", out var s) ? s : null;
    }

    private static ActionResult WalkAway(Game g)
    {
        Assert.True(g.BeginWalk().Ok);
        var target = ((ChoosingWalkTarget)g.State.Pending!).Targets[0];
        return g.WalkTo(target);
    }

    private static BehaviourContext Ctx(Game g, List<GameEvent> events) => g.CreateContext(events);

    private static IBehaviour Make(BehaviourDef def)
    {
        Assert.True(BehaviourRegistry.CreateDefault().TryCreate(def, out var b, out var error), error);
        return b!;
    }

    [Fact]
    public void CounterOnChaos_AddsAmount()
    {
        var card = Special("A", "charge", B("counterOnChaos", ("amount", "2")));
        var game = StartedWith(card);
        var r = game.RollChaos();
        Assert.True(r.Ok);
        Assert.Equal(2, game.State.GetCounters(card));
        Assert.Contains(r.Events, e => e is CountersChanged c && c.Card == card && c.From == 0 && c.To == 2);
        Assert.Contains(r.Events, e => e is ChaosRolled { Automated: true } c && c.Card == card);
        game.RollChaos();
        Assert.Equal(4, game.State.GetCounters(card));
    }

    [Fact]
    public void CounterOnUpkeep_AddsAmount_NoMessage()
    {
        var card = Special("A", "charge", B("counterOnUpkeep", ("amount", "1")));
        var game = StartedWith(card);
        var events = new List<GameEvent>();
        Make(card.Behaviours[0]).OnUpkeep(Ctx(game, events), card);
        Assert.Equal(1, game.State.GetCounters(card));
        Assert.DoesNotContain(events, e => e is Reminder);
    }

    [Fact]
    public void CounterOnUpkeep_WithMessage_EmitsReminderAfterAdding()
    {
        var card = Special("A", "charge", B("counterOnUpkeep", ("amount", "1"), ("message", "{card} now has {counters} {counterName}")));
        var game = StartedWith(card);
        var events = new List<GameEvent>();
        Make(card.Behaviours[0]).OnUpkeep(Ctx(game, events), card);
        var reminder = Assert.Single(events.OfType<Reminder>());
        Assert.Equal("A now has 1 charge", reminder.Text);
        Assert.False(reminder.MustAcknowledge);
        Assert.IsType<CountersChanged>(events[0]);
    }

    [Fact]
    public void CounterOnEnter_NoMessage_EmitsNoReminder()
    {
        var card = Special("A", "charge", B("counterOnEnter", ("amount", "1")));
        var game = StartedWith(card);
        var events = new List<GameEvent>();
        Make(card.Behaviours[0]).OnEnterActive(Ctx(game, events), card);
        Assert.Equal(2, game.State.GetCounters(card));
        Assert.DoesNotContain(events, e => e is Reminder);
    }

    [Fact]
    public void CounterOnEnter_WithMessage_EmitsReminderAfterAdding()
    {
        var card = Special("A", "charge", B("counterOnEnter", ("amount", "1"), ("message", "{card} now has {counters} {counterName}")));
        var game = StartedWith(card);
        var events = new List<GameEvent>();
        Make(card.Behaviours[0]).OnEnterActive(Ctx(game, events), card);
        var reminder = Assert.Single(events.OfType<Reminder>());
        Assert.Equal("A now has 2 charge", reminder.Text);
        Assert.False(reminder.MustAcknowledge);
        Assert.IsType<CountersChanged>(events[0]);
    }

    [Fact]
    public void CounterOnEnter_AddsWhenBecomingActive()
    {
        var all = Enumerable.Range(1, 12).Select(i => Special($"p{i}", "c", B("counterOnEnter", ("amount", "2")))).ToList();
        var game = GameFactory.Create(all, null, new SystemRandom(3));
        game.Start();
        Assert.Equal(2, game.State.GetCounters(game.State.Active[0])); // the starting plane's enter hooks run too
        var left = game.State.Active[0];
        var r = WalkAway(game);
        Assert.True(r.Ok);
        var now = game.State.Active[0];
        Assert.NotEqual(left, now);
        Assert.Equal(2, game.State.GetCounters(now));
    }

    [Fact]
    public void ThresholdPlaneswalk_UsesPackSetting_NotHardcoded10()
    {
        var card = Special("A", "charge", B("counterOnChaos", ("amount", "1")),
            B("thresholdPlaneswalk", ("count", "setting:threshold")));
        var game = StartedWith(card, packSettings: new Dictionary<string, string> { ["test/threshold"] = "3" });
        game.RollChaos();
        game.RollChaos();
        Assert.Null(game.State.Pending);
        var r = game.RollChaos();
        var forced = Assert.Single(r.Events.OfType<ForcedPlaneswalk>());
        Assert.Equal(card, forced.Source);
        Assert.Equal("A has 3 charge counters — planeswalk now", forced.Message);
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
    }

    [Theory]
    [InlineData(null, "A has 2 counters — planeswalk now")]
    [InlineData("", "A has 2 counters — planeswalk now")]
    [InlineData("   ", "A has 2 counters — planeswalk now")]
    [InlineData("counters", "A has 2 counters — planeswalk now")]
    [InlineData("counter", "A has 2 counters — planeswalk now")]
    [InlineData("charge", "A has 2 charge counters — planeswalk now")]
    [InlineData("time", "A has 2 time counters — planeswalk now")]
    [InlineData("{card}", "A has 2 {card} counters — planeswalk now")]
    public void ThresholdPlaneswalk_Message_IncludesCountersWithoutDuplicating(string? counterName, string expected)
    {
        var card = Special("A", counterName, B("thresholdPlaneswalk", ("count", "2")));
        var game = StartedWith(card);

        var r = game.AdjustCounter(card.Id, 2);

        Assert.True(r.Ok, r.Reason);
        Assert.Equal(expected, Assert.Single(r.Events.OfType<ForcedPlaneswalk>()).Message);
    }

    [Fact]
    public void Walk_Planeswalked_IsBeforeEnterEffectsAndForcedPlaneswalk()
    {
        var all = Enumerable.Range(1, 12).Select(i => Special($"p{i}", "charge",
            B("counterOnEnter", ("amount", "2"), ("message", "{card} enters with {counters} {counterName}")),
            B("thresholdPlaneswalk", ("count", "2")))).ToList();
        var game = GameFactory.Create(all, null, new SystemRandom(3));
        Assert.True(game.Start().Ok);
        game.CancelWalk(); // the starting plane's enter hook forced a walk
        Assert.True(game.BeginWalk().Ok);
        var target = ((ChoosingWalkTarget)game.State.Pending!).Targets[0];

        var r = game.WalkTo(target);

        Assert.True(r.Ok, r.Reason);
        var events = r.Events.ToList();
        var arrived = game.State.Active.Single();
        var walked = events.FindIndex(e => e is Planeswalked);
        var changed = events.FindIndex(e => e is CountersChanged c && c.Card == arrived);
        var forced = events.FindIndex(e => e is ForcedPlaneswalk f && f.Source == arrived);
        var reminder = events.FindIndex(e => e is Reminder rem && rem.Source == arrived);
        Assert.True(walked >= 0, "no Planeswalked event");
        Assert.True(changed > walked, $"CountersChanged at {changed}, Planeswalked at {walked}");
        Assert.True(forced > walked, $"ForcedPlaneswalk at {forced}, Planeswalked at {walked}");
        Assert.True(reminder > walked, $"Reminder at {reminder}, Planeswalked at {walked}");
        Assert.Equal($"{arrived.Name} enters with 2 charge", ((Reminder)events[reminder]).Text);
    }

    [Theory]
    [InlineData("phenomenonPickToTop", "reveal", "2")]
    [InlineData("phenomenonMergePlanes", null, null)]
    public void ChaosBlockedReason_IgnoresPhenomenonOnlyDeckRequirements(string type, string? key, string? value)
    {
        var def = key is null ? B(type) : B(type, (key, value!));
        var card = Special("A", "c", def);
        var game = StartedWith(card, fillers: 2);
        Assert.Equal(0, game.State.Deck.Count);

        Assert.Null(game.ChaosBlockedReason);
        var r = game.RollChaos();
        Assert.True(r.Ok, r.Reason);
        Assert.Empty(r.Events.OfType<ForcedPlaneswalk>());
    }

    [Fact]
    public void ChaosBlockedReason_CombinedCard_UsesOnlyChaosRequirement()
    {
        var card = Special("A", "c",
            B("chaosRevealResolve", ("count", "2")),
            B("phenomenonPickToTop", ("reveal", "5")));
        var game = StartedWith(card, fillers: 6);
        Assert.Equal(2, game.State.Deck.Count);

        Assert.Null(game.ChaosBlockedReason);
        var r = game.RollChaos();
        Assert.True(r.Ok, r.Reason);
        Assert.Equal(card, Assert.IsType<RevealResolve>(game.State.Pending).Source);
    }

    [Fact]
    public void ThresholdPlaneswalk_ResetAfterWalk()
    {
        var card = Special("A", "charge", B("thresholdPlaneswalk", ("count", "3")));
        var game = StartedWith(card);
        game.AdjustCounter(card.Id, 3);
        game.CancelWalk();
        var r = WalkAway(game);
        Assert.Equal(0, game.State.GetCounters(card));
        Assert.Contains(r.Events, e => e is CountersReset c && c.Card == card);
    }

    [Fact]
    public void ThresholdPlaneswalk_ResetAfterFalse_KeepsCounters()
    {
        var card = Special("A", "charge", B("thresholdPlaneswalk", ("count", "3"), ("resetAfter", "false")));
        var game = StartedWith(card);
        game.AdjustCounter(card.Id, 3);
        game.CancelWalk();
        WalkAway(game);
        Assert.Equal(3, game.State.GetCounters(card));
    }

    [Fact]
    public void ThresholdPlaneswalk_BelowCount_DoesNotResetOnLeave()
    {
        var card = Special("A", "charge", B("thresholdPlaneswalk", ("count", "3")));
        var game = StartedWith(card);
        game.AdjustCounter(card.Id, 2);
        WalkAway(game);
        Assert.Equal(2, game.State.GetCounters(card));
    }

    [Fact]
    public void ThresholdPlaneswalk_CardNotActive_DoesNotFire()
    {
        var card = Special("A", "charge", B("thresholdPlaneswalk", ("count", "3")));
        var game = StartedWith(card);
        WalkAway(game); // A stays on the map next to the new active plane
        Assert.DoesNotContain(card, game.State.Active);

        var r = game.AdjustCounter(card.Id, 3);
        Assert.True(r.Ok, r.Reason);
        Assert.Equal(3, game.State.GetCounters(card));
        Assert.DoesNotContain(r.Events, e => e is ForcedPlaneswalk);
        Assert.Null(game.State.Pending);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("setting:missing")]
    public void ThresholdPlaneswalk_CountZeroOrLess_Disabled(string count)
    {
        var card = Special("A", "charge", B("thresholdPlaneswalk", ("count", count)));
        var game = StartedWith(card);

        var r = game.AdjustCounter(card.Id, 2);
        Assert.DoesNotContain(r.Events, e => e is ForcedPlaneswalk);
        Assert.Null(game.State.Pending);

        WalkAway(game); // no reset on leave either
        Assert.Equal(2, game.State.GetCounters(card));
    }

    [Fact]
    public void AdjustCounter_FiresCounterChangedHook()
    {
        var card = Special("A", "charge", B("thresholdPlaneswalk", ("count", "2")));
        var game = StartedWith(card);
        var r = game.AdjustCounter(card.Id, 2);
        Assert.True(r.Ok);
        Assert.Single(r.Events.OfType<ForcedPlaneswalk>());
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
    }

    [Fact]
    public void AdjustCounter_ZeroDelta_OkWithNoEvents()
    {
        var card = Special("A", "charge");
        var game = StartedWith(card);
        var r = game.AdjustCounter(card.Id, 0);
        Assert.True(r.Ok);
        Assert.Empty(r.Events);
    }

    [Fact]
    public void OnLeaveReset_ResetsCounters()
    {
        var card = Special("A", "charge", B("onLeaveReset"));
        var game = StartedWith(card);
        game.AdjustCounter(card.Id, 4);
        var r = WalkAway(game);
        Assert.Equal(0, game.State.GetCounters(card));
        Assert.Contains(r.Events, e => e is CountersReset c && c.Card == card);
    }

    [Fact]
    public void OnLeaveReset_Disabled_KeepsCounters()
    {
        var card = Special("A", "charge", B("onLeaveReset", ("enabled", "false")));
        var game = StartedWith(card);
        game.AdjustCounter(card.Id, 4);
        WalkAway(game);
        Assert.Equal(4, game.State.GetCounters(card));
    }

    [Fact]
    public void OnLeaveReminder_MountKeraliaStyle_FiresOnRealCard()
    {
        var card = Special("Mount Keralia", "pummel",
            B("onLeaveReminder", ("message", "{card} deals {counters} damage to each creature and planeswalker")));
        var game = StartedWith(card);
        game.AdjustCounter(card.Id, 3);
        var r = WalkAway(game);
        var reminder = Assert.Single(r.Events.OfType<Reminder>());
        Assert.Equal("Mount Keralia deals 3 damage to each creature and planeswalker", reminder.Text);
        Assert.True(reminder.MustAcknowledge);
        Assert.Equal(card, reminder.Source);
        Assert.Equal(0, game.State.GetCounters(card));
    }

    [Fact]
    public void OnLeaveReminder_NoCounters_StaysSilentByDefault()
    {
        var card = Special("A", "c", B("onLeaveReminder", ("message", "boom")));
        var game = StartedWith(card);
        var r = WalkAway(game);
        Assert.DoesNotContain(r.Events, e => e is Reminder);
    }

    [Fact]
    public void OnLeaveReminder_OnlyIfCountersFalse_FiresWithNone()
    {
        var card = Special("A", "c", B("onLeaveReminder", ("message", "boom"), ("onlyIfCounters", "false")));
        var game = StartedWith(card);
        var r = WalkAway(game);
        Assert.Contains(r.Events, e => e is Reminder { Text: "boom", MustAcknowledge: true });
    }

    [Fact]
    public void OnLeaveReminder_ResetAfterFalse_KeepsCounters()
    {
        var card = Special("A", "c", B("onLeaveReminder", ("message", "boom"), ("resetAfter", "false")));
        var game = StartedWith(card);
        game.AdjustCounter(card.Id, 2);
        WalkAway(game);
        Assert.Equal(2, game.State.GetCounters(card));
    }

    [Fact]
    public void ChaosReminder_EmitsReminder()
    {
        var card = Special("A", "c", B("chaosReminder", ("message", "{player} rolls chaos on {card}")));
        var game = StartedWith(card);
        var r = game.RollChaos();
        Assert.Contains(r.Events, e => e is Reminder { Text: "the active player rolls chaos on A", MustAcknowledge: false });
        Assert.Contains(r.Events, e => e is ChaosRolled { Automated: true });
    }

    [Fact]
    public void RollChaos_PlainPlane_EmitsNotAutomated()
    {
        var card = Special("A", null);
        var game = StartedWith(card);
        var r = game.RollChaos();
        Assert.True(r.Ok);
        var e = Assert.Single(r.Events);
        Assert.Equal(new ChaosRolled(card, false), e);
    }

    [Fact]
    public void RollChaos_RefusedDuringPending()
    {
        var card = Special("A", "c", B("counterOnChaos", ("amount", "1")));
        var game = StartedWith(card);
        game.BeginWalk();
        Assert.Equal("Finish the current step first", game.ChaosBlockedReason);
        var r = game.RollChaos();
        Assert.False(r.Ok);
        Assert.Equal("Finish the current step first", r.Reason);
        Assert.Empty(r.Events);
        Assert.Equal(0, game.State.GetCounters(card));
    }

    [Fact]
    public void ChaosBlockedReason_NullWhenAllowed()
    {
        var game = StartedWith(Special("A", null));
        Assert.Null(game.ChaosBlockedReason);
    }

    [Fact]
    public void RollChaos_RefusedWhenDeckTooSmall_ChangesNothing()
    {
        var registry = BehaviourRegistry.CreateDefault();
        registry.Register("needs", _ => new NeedsCards());
        var card = Special("A", "c", B("needs"));
        var game = StartedWith(card, registry);
        Assert.Equal("The planar deck has too few cards for this chaos ability", game.ChaosBlockedReason);
        var r = game.RollChaos();
        Assert.False(r.Ok);
        Assert.Equal("The planar deck has too few cards for this chaos ability", r.Reason);
        Assert.Empty(r.Events);
        Assert.Equal(0, game.State.GetCounters(card));
    }

    [Fact]
    public void EnterHook_RequestingPlaneswalk_IsNotClobbered()
    {
        var registry = BehaviourRegistry.CreateDefault();
        registry.Register("walkOnEnter", _ => new WalkOnEnter());
        var all = Enumerable.Range(1, 12).Select(i => Special($"p{i}", null, B("walkOnEnter"))).ToList();
        var game = new Game(all, new GameSettings(), new SystemRandom(2), registry, new NoSettings());
        game.Start();
        game.CancelWalk(); // the starting plane's enter hook already asked for a walk
        Assert.True(WalkAway(game).Ok);
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
    }

    [Fact]
    public void EnterHook_ThresholdReachedOnEnter_ForcesWalk()
    {
        var all = Enumerable.Range(1, 12).Select(i => Special($"p{i}", "c",
            B("counterOnEnter", ("amount", "3")), B("thresholdPlaneswalk", ("count", "3")))).ToList();
        var game = GameFactory.Create(all, null, new SystemRandom(2));
        game.Start();
        game.CancelWalk(); // the starting plane's enter hook already forced a walk
        var r = WalkAway(game);
        Assert.Single(r.Events.OfType<ForcedPlaneswalk>());
        Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
    }

    // ---- fixes carried from the Task 6 review ----

    [Fact]
    public void ThresholdPlaneswalk_CounterChangeWhilePendingOpen_DoesNotOverwritePending()
    {
        var card = Special("A", "charge",
            B("counterOnUpkeep", ("amount", "1")),
            B("thresholdPlaneswalk", ("count", "1")));
        var game = StartedWith(card);
        var events = new List<GameEvent>();
        var reveal = new RevealResolve(card, game.State.Deck.Cards.Take(2).ToList());
        var ctx = Ctx(game, events);
        ctx.SetPending(reveal);

        Make(card.Behaviours[0]).OnUpkeep(ctx, card);

        Assert.Equal(1, game.State.GetCounters(card));
        Assert.Same(reveal, game.State.Pending);
        Assert.DoesNotContain(events, e => e is ForcedPlaneswalk);
    }

    [Fact]
    public void RequestPlaneswalk_NothingReachable_DoesNotSetPending()
    {
        var game = GameFactory.Create([Plane("only")]);
        game.Start();
        Ctx(game, []).RequestPlaneswalk();
        Assert.Null(game.State.Pending);
    }

    [Fact]
    public void Format_IsSinglePass_CardNameStaysLiteral()
    {
        var card = Special("{counters}", "charge");
        var game = StartedWith(card);
        game.AdjustCounter(card.Id, 5);
        Assert.Equal("{counters} has 5", Ctx(game, []).Format("{card} has {counters}", card));
    }

    [Fact]
    public void Game_DuplicateCardId_ThrowsNamingId()
    {
        var ex = Assert.Throws<GameSetupException>(() => GameFactory.Create([Plane("dup"), Plane("dup")]));
        Assert.Contains("test:dup", ex.Message);
    }

    [Fact]
    public void TryCreate_ThrowingFactory_ReturnsError()
    {
        var registry = new BehaviourRegistry();
        registry.Register("boom", _ => throw new InvalidOperationException("kaboom"));
        var ok = registry.TryCreate(B("boom"), out var b, out var error);
        Assert.False(ok);
        Assert.Null(b);
        Assert.Equal("Behaviour \"boom\": kaboom", error);
    }
}
