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

public class RegistryTests
{
    private sealed class AmountBehaviour(int amount) : IBehaviour
    {
        public int Amount { get; } = amount;
    }

    private sealed class Recorder : IBehaviour
    {
        public List<(int From, int To)> Calls { get; } = [];
        public void OnCounterChanged(IBehaviourContext ctx, CardDef self, int from, int to) => Calls.Add((from, to));
    }

    private sealed class Echo : IBehaviour
    {
        public int Calls;
        public void OnCounterChanged(IBehaviourContext ctx, CardDef self, int from, int to)
        {
            Calls++;
            ctx.SetCounters(self, to + 1);
        }
    }

    private sealed class FakeSettings(params (string Pack, string Id, string Value)[] values) : IPackSettings
    {
        public string? Get(string packId, string settingId) =>
            values.Where(v => v.Pack == packId && v.Id == settingId).Select(v => v.Value).FirstOrDefault();
    }

    private static BehaviourRegistry TestRegistry()
    {
        var r = new BehaviourRegistry();
        r.Register("amount", p => new AmountBehaviour(p.RequiredInt("amount")));
        return r;
    }

    private static BehaviourContext Ctx(IPackSettings? settings = null, List<GameEvent>? events = null,
        IReadOnlyDictionary<string, IReadOnlyList<IBehaviour>>? behaviours = null,
        IReadOnlyList<CardDef>? cards = null, GameState? state = null) =>
        new(state ?? new GameState(new Core.Deck.PlanarDeck([])), events ?? [], settings ?? new FakeSettings(),
            behaviours ?? new Dictionary<string, IReadOnlyList<IBehaviour>>(), null);

    [Fact]
    public void TryCreate_UnknownType_ReturnsError()
    {
        var ok = TestRegistry().TryCreate(B("nope"), out var b, out var error);
        Assert.False(ok);
        Assert.Null(b);
        Assert.Equal("Unknown behaviour \"nope\"", error);
    }

    [Fact]
    public void TryCreate_FactoryReturnsNull_ReturnsError()
    {
        var registry = new BehaviourRegistry();
        registry.Register("nothing", _ => null!);
        var ok = registry.TryCreate(B("nothing"), out var b, out var error);
        Assert.False(ok);
        Assert.Null(b);
        Assert.Equal("Behaviour \"nothing\" returned null", error);
    }

    [Fact]
    public void TryCreate_MissingParam_ReturnsError()
    {
        var ok = TestRegistry().TryCreate(B("amount"), out var b, out var error);
        Assert.False(ok);
        Assert.Null(b);
        Assert.Equal("Behaviour \"amount\" needs parameter \"amount\"", error);
    }

    [Theory]
    [InlineData("chaosReminder")]
    [InlineData("chaosPlaneswalkThenChaos")]
    [InlineData("onLeaveReminder")]
    public void TryCreate_RequiredMessage_Missing_ReturnsError(string type)
    {
        var ok = BehaviourRegistry.CreateDefault().TryCreate(B(type), out var b, out var error);
        Assert.False(ok);
        Assert.Null(b);
        Assert.Equal($"Behaviour \"{type}\" needs parameter \"message\"", error);
    }

    [Theory]
    [InlineData("chaosReminder", "")]
    [InlineData("chaosReminder", "   ")]
    [InlineData("chaosPlaneswalkThenChaos", "")]
    [InlineData("chaosPlaneswalkThenChaos", " \t ")]
    [InlineData("onLeaveReminder", "")]
    [InlineData("onLeaveReminder", "  ")]
    public void TryCreate_RequiredMessage_Blank_ReturnsError(string type, string message)
    {
        var ok = BehaviourRegistry.CreateDefault().TryCreate(B(type, ("message", message)), out var b, out var error);
        Assert.False(ok);
        Assert.Null(b);
        Assert.Equal($"Behaviour \"{type}\": \"message\" must not be blank", error);
    }

    [Fact]
    public void Game_BlankRequiredMessage_ThrowsNamingCard()
    {
        var card = Plane("bad", null, B("chaosReminder", ("message", "  ")));
        var ex = Assert.Throws<GameSetupException>(() =>
            new Game([card], new GameSettings(), new SystemRandom(1), BehaviourRegistry.CreateDefault(), new FakeSettings()));
        Assert.Contains("test:bad", ex.Message);
        Assert.Contains("must not be blank", ex.Message);
    }

    [Fact]
    public void TryCreate_BadInt_ReturnsError()
    {
        var ok = TestRegistry().TryCreate(B("amount", ("amount", "lots")), out _, out var error);
        Assert.False(ok);
        Assert.Equal("Behaviour \"amount\": \"amount\" must be a whole number", error);
    }

    [Fact]
    public void TryCreate_ValidDef_CreatesBehaviour()
    {
        var ok = TestRegistry().TryCreate(B("amount", ("amount", "-3")), out var b, out var error);
        Assert.True(ok);
        Assert.Null(error);
        Assert.Equal(-3, Assert.IsType<AmountBehaviour>(b).Amount);
    }

    [Fact]
    public void TryCreate_UnknownParam_ReturnsError()
    {
        var ok = TestRegistry().TryCreate(B("amount", ("amount", "2"), ("extra", "1")), out var b, out var error);
        Assert.False(ok);
        Assert.Null(b);
        Assert.Equal("Behaviour \"amount\": unknown parameter \"extra\"", error);
    }

    [Fact]
    public void TryCreate_MultipleUnknownParams_ReportsFirstInDefinitionOrder()
    {
        var ok = TestRegistry().TryCreate(B("amount", ("amount", "2"), ("zeta", "1"), ("alpha", "1")), out _, out var error);
        Assert.False(ok);
        Assert.Equal("Behaviour \"amount\": unknown parameter \"zeta\"", error);
    }

    [Fact]
    public void TryCreate_MissingRequiredWithUnknownParam_ReportsMissing()
    {
        var ok = TestRegistry().TryCreate(B("amount", ("extra", "1")), out _, out var error);
        Assert.False(ok);
        Assert.Equal("Behaviour \"amount\" needs parameter \"amount\"", error);
    }

    [Fact]
    public void TryCreate_OnLeaveReset_LegacyWhenParam_Rejected()
    {
        var ok = BehaviourRegistry.CreateDefault().TryCreate(B("onLeaveReset", ("when", "leaveActive")), out var b, out var error);
        Assert.False(ok);
        Assert.Null(b);
        Assert.Equal("Behaviour \"onLeaveReset\": unknown parameter \"when\"", error);
    }

    [Fact]
    public void TryCreate_KnownBuiltInParams_Accepted()
    {
        var registry = BehaviourRegistry.CreateDefault();
        Assert.True(registry.TryCreate(B("onLeaveReset", ("enabled", "false")), out _, out var error), error);
        Assert.True(registry.TryCreate(B("onLeaveReminder", ("message", "m"), ("onlyIfCounters", "false"), ("resetAfter", "false")), out _, out error), error);
        Assert.True(registry.TryCreate(B("chaosReminder", ("message", "m")), out _, out error), error);
        Assert.True(registry.TryCreate(B("chaosPlaneswalkThenChaos", ("message", "m")), out _, out error), error);
        Assert.True(registry.TryCreate(B("thresholdPlaneswalk", ("count", "3"), ("resetAfter", "false")), out _, out error), error);
        Assert.True(registry.TryCreate(B("counterOnEnter", ("amount", "1"), ("message", "m")), out _, out error), error);
        Assert.True(registry.TryCreate(B("phenomenonPickToTop", ("reveal", "3")), out _, out error), error);
        Assert.True(registry.TryCreate(B("chaosScryTop", ("count", "1")), out _, out error), error);
        Assert.True(registry.TryCreate(B("chaosRevealResolve", ("count", "2")), out _, out error), error);
        Assert.True(registry.TryCreate(B("persistUntilPlaneswalk"), out _, out error), error);
    }

    [Fact]
    public void KnownTypes_ListsRegisteredTypes() =>
        Assert.Equal(["amount"], TestRegistry().KnownTypes);

    [Fact]
    public void Game_InvalidBehaviour_ThrowsNamingCard()
    {
        var card = Plane("bad", null, B("nope"));
        var ex = Assert.Throws<GameSetupException>(() =>
            new Game([card], new GameSettings(), new SystemRandom(1), TestRegistry(), new FakeSettings()));
        Assert.Contains("test:bad", ex.Message);
        Assert.Contains("Unknown behaviour \"nope\"", ex.Message);
    }

    [Fact]
    public void Game_ValidBehaviours_AreBuiltPerCard()
    {
        var card = Plane("ok", null, B("amount", ("amount", "2")));
        var game = new Game([card], new GameSettings(), new SystemRandom(1), TestRegistry(), new FakeSettings());
        var guarded = Assert.IsType<EternitiesMap.Core.Engine.GuardedBehaviour>(Assert.Single(game.Behaviours[card.Id]));
        Assert.IsType<AmountBehaviour>(guarded.Inner);
    }

    [Fact]
    public void Context_Setting_ResolvesPackSettingReference()
    {
        var card = Plane("c");
        var ctx = Ctx(new FakeSettings(("test", "flag", "true"), ("test", "n", "7")));
        Assert.True(ctx.Setting(card, "setting:flag"));
        Assert.True(ctx.Setting(card, "true"));
        Assert.False(ctx.Setting(card, "false"));
        Assert.Equal(7, ctx.SettingInt(card, "setting:n"));
        Assert.Equal(5, ctx.SettingInt(card, "5"));
    }

    [Fact]
    public void Context_Setting_MissingOrUnparsable_DoesNotThrow()
    {
        var card = Plane("c");
        var ctx = Ctx(new FakeSettings(("test", "word", "banana")));
        Assert.False(ctx.Setting(card, "setting:missing"));
        Assert.False(ctx.Setting(card, "setting:word"));
        Assert.False(ctx.Setting(card, "maybe"));
        Assert.Equal(0, ctx.SettingInt(card, "setting:missing"));
        Assert.Equal(0, ctx.SettingInt(card, "setting:word"));
        Assert.Equal(0, ctx.SettingInt(card, "abc"));
    }

    [Fact]
    public void Context_Format_BlankCounterName_UsesCounters()
    {
        var ctx = Ctx();
        Assert.Equal("counters", ctx.Format("{counterName}", Plane("x")));
        Assert.Equal("counters", ctx.Format("{counterName}", Plane("x", "")));
        Assert.Equal("counters", ctx.Format("{counterName}", Plane("x", "   ")));
        Assert.Equal("charge", ctx.Format("{counterName}", Plane("x", "charge")));
    }

    [Fact]
    public void Context_Format_ReplacesPlaceholders()
    {
        var card = Plane("Akoum", "charge");
        var state = new GameState(new Core.Deck.PlanarDeck([]));
        state.SetCounters(card, 3);
        var ctx = Ctx(state: state);
        Assert.Equal("Akoum has 3 charge for the active player", ctx.Format("{card} has {counters} {counterName} for {player}", card));
        Assert.Equal("counters", Ctx().Format("{counterName}", Plane("x")));
    }

    [Fact]
    public void Context_Format_UsesActivePlayerWhenPresent()
    {
        var ctx = new BehaviourContext(new GameState(new Core.Deck.PlanarDeck([])), [], new FakeSettings(),
            new Dictionary<string, IReadOnlyList<IBehaviour>>(), "Ana");
        Assert.Equal("Ana", ctx.Format("{player}", Plane("x")));
    }

    [Fact]
    public void Context_SetCounters_EmitsChangedAndNotifiesBehaviours()
    {
        var card = Plane("c");
        var rec = new Recorder();
        var events = new List<GameEvent>();
        var ctx = Ctx(events: events, behaviours: new Dictionary<string, IReadOnlyList<IBehaviour>> { [card.Id] = [rec] });
        ctx.SetCounters(card, 2);
        ctx.SetCounters(card, 2); // unchanged: nothing
        Assert.Equal(2, ctx.GetCounters(card));
        Assert.Equal(new CountersChanged(card, 0, 2), Assert.Single(events));
        Assert.Equal([(0, 2)], rec.Calls);
    }

    [Fact]
    public void Context_SetCounters_ResetReasonToZero_EmitsCountersReset()
    {
        var card = Plane("c");
        var state = new GameState(new Core.Deck.PlanarDeck([]));
        state.SetCounters(card, 4);
        var events = new List<GameEvent>();
        var ctx = Ctx(events: events, state: state);
        ctx.SetCounters(card, 0, "Planeswalk");
        Assert.Equal(new CountersReset(card, "Planeswalk"), Assert.Single(events));
    }

    [Fact]
    public void Context_SetCounters_ResetReasonWithNonZero_EmitsChanged()
    {
        var card = Plane("c");
        var events = new List<GameEvent>();
        var ctx = Ctx(events: events);
        ctx.SetCounters(card, 1, "Planeswalk");
        Assert.Equal(new CountersChanged(card, 0, 1), Assert.Single(events));
    }

    [Fact]
    public void Context_SetCounters_RecursiveHook_IsBoundedAtDepth8()
    {
        var card = Plane("c");
        var echo = new Echo();
        var ctx = Ctx(behaviours: new Dictionary<string, IReadOnlyList<IBehaviour>> { [card.Id] = [echo] });
        ctx.SetCounters(card, 1);
        Assert.Equal(8, echo.Calls);
        Assert.Equal(9, ctx.GetCounters(card)); // 1 + one increment per hook call
    }

    [Fact]
    public void Context_RequestPlaneswalk_SetsSamePendingAsBeginWalk()
    {
        var game = GameFactory.Create([Plane("a"), Plane("b"), Plane("c"), Plane("d"), Plane("e"), Plane("f")]);
        game.Start();
        var ctx = game.CreateContext([]);
        ctx.RequestPlaneswalk();
        var viaContext = game.State.Pending;
        game.State.Pending = null;
        Assert.True(game.BeginWalk().Ok);
        var viaBegin = Assert.IsType<ChoosingWalkTarget>(game.State.Pending);
        var ctxPending = Assert.IsType<ChoosingWalkTarget>(viaContext);
        Assert.Equal(viaBegin.Targets, ctxPending.Targets);
        Assert.Equal(viaBegin.HellrideTargets, ctxPending.HellrideTargets);
    }

    [Fact]
    public void Context_RequestPlaneswalk_WhilePendingOpen_IsNoOp()
    {
        var game = GameFactory.Create([Plane("a"), Plane("b"), Plane("c"), Plane("d"), Plane("e"), Plane("f")]);
        game.Start();
        var reveal = new RevealResolve(game.State.Active[0], []);
        var ctx = game.CreateContext([]);
        ctx.SetPending(reveal);

        ctx.RequestPlaneswalk();

        Assert.Same(reveal, game.State.Pending);
    }

    [Fact]
    public void Context_Emit_AndSetPending_Work()
    {
        var card = Plane("c");
        var state = new GameState(new Core.Deck.PlanarDeck([]));
        var events = new List<GameEvent>();
        var ctx = Ctx(events: events, state: state);
        var e = new Reminder(card, "hi", false);
        ctx.Emit(e);
        var p = new RevealResolve(card, []);
        ctx.SetPending(p);
        Assert.Same(e, Assert.Single(events));
        Assert.Same(p, state.Pending);
    }
}
