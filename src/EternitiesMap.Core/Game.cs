using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Deck;
using EternitiesMap.Core.Engine;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Geometry;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Core.Settings;
using EternitiesMap.Core.State;

namespace EternitiesMap.Core;

public sealed class Game
{
    private readonly GameSettings _settings;
    private readonly IRandom _random;
    private readonly BehaviourRegistry _registry;
    private readonly IPackSettings _packSettings;
    private readonly IReadOnlyList<string> _players;
    private readonly WalkEngine _walk;
    private readonly PhenomenonEngine _phenomena;
    internal IReadOnlyDictionary<string, IReadOnlyList<IBehaviour>> Behaviours { get; }

    public Game(IReadOnlyList<CardDef> cards, GameSettings settings, IRandom random,
                BehaviourRegistry registry, IPackSettings packSettings, IReadOnlyList<string>? players = null)
    {
        if (settings.PhenomenonWalkChance is < 0 or > 100)
            throw new ArgumentException("PhenomenonWalkChance must be between 0 and 100.", nameof(settings));
        if (settings.PhenomenonHellrideChance is < 0 or > 100)
            throw new ArgumentException("PhenomenonHellrideChance must be between 0 and 100.", nameof(settings));

        _settings = settings;
        _random = random;
        _registry = registry;
        _packSettings = packSettings;
        _players = players is null ? [] : [.. players];

        var built = new Dictionary<string, IReadOnlyList<IBehaviour>>();
        foreach (var card in cards)
        {
            if (built.ContainsKey(card.Id))
                throw new ArgumentException($"Duplicate card id \"{card.Id}\".", nameof(cards));
            var list = new List<IBehaviour>();
            foreach (var def in card.Behaviours)
            {
                if (!registry.TryCreate(def, out var behaviour, out var error))
                    throw new ArgumentException($"Card \"{card.Id}\": {error}", nameof(cards));
                list.Add(behaviour!);
            }
            built[card.Id] = list;
        }
        Behaviours = built;

        var deckCards = new List<CardDef>();
        var pool = new List<CardDef>();
        foreach (var card in cards)
        {
            if (card.Kind == CardKind.Plane) deckCards.Add(card);
            else if (settings.PhenomenonMode == PhenomenonMode.Official) deckCards.Add(card);
            else if (settings.PhenomenonMode == PhenomenonMode.Classic) pool.Add(card);
        }

        State = new GameState(new PlanarDeck(deckCards));
        foreach (var p in pool) State.AddToPool(p);
        _phenomena = new PhenomenonEngine(State, settings, random, Behaviours, CreateContext,
            (target, hellride, events) => _walk!.CompleteWalk(target, hellride, events));
        _walk = new WalkEngine(State, settings, random, Behaviours, CreateContext, _phenomena);
    }

    public ActionResult Start() => _walk.Start();

    /// <summary>Sets Pending = ChoosingWalkTarget.</summary>
    public ActionResult BeginWalk() => _walk.BeginWalk();

    public ActionResult CancelWalk() => _walk.CancelWalk();

    public ActionResult WalkTo(Coord target) => _walk.WalkTo(target);

    /// <summary>Null when <see cref="BeginWalk"/> is allowed.</summary>
    public string? WalkBlockedReason => _walk.WalkBlockedReason;

    /// <summary>Manual counter adjustment for any card on the map; negative totals are allowed.</summary>
    public ActionResult AdjustCounter(string cardId, int delta)
    {
        if (State.Pending is not null) return ActionResult.Refused("Finish the current step first");
        var card = State.Cells.SelectMany(kv => kv.Value).FirstOrDefault(c => c.Id == cardId);
        if (card is null) return ActionResult.Refused("That card isn't on the map");

        if (delta == 0) return new ActionResult(true, null, []);

        var events = new List<GameEvent>();
        CreateContext(events).SetCounters(card, State.GetCounters(card) + delta);
        return new ActionResult(true, null, events);
    }

    /// <summary>Behaviour context writing into <paramref name="events"/>; the active player is null until the tracker exists.</summary>
    internal BehaviourContext CreateContext(List<GameEvent> events) =>
        new(State, events, _packSettings, Behaviours, null);

    /// <summary>Null when <see cref="RollChaos"/> is allowed.</summary>
    public string? ChaosBlockedReason
    {
        get
        {
            if (State.Pending is not null) return "Finish the current step first";
            if (State.Active.Count == 0) return "The game has not started";
            var needed = State.Active.Max(c => Behaviours[c.Id].Select(b => b.RequiredDeckCards).DefaultIfEmpty(0).Max());
            return needed > State.Deck.Count ? "The planar deck has too few cards for this chaos ability" : null;
        }
    }

    /// <summary>
    /// Runs every behaviour's OnChaos for every active card. A card is "automated" when its hooks emitted
    /// an event or set a Pending; otherwise the UI is told to zoom the card so the players can read it.
    /// </summary>
    public ActionResult RollChaos()
    {
        var blocked = ChaosBlockedReason;
        if (blocked is not null) return ActionResult.Refused(blocked);

        var events = new List<GameEvent>();
        var ctx = CreateContext(events);
        foreach (var card in State.Active.ToList())
        {
            var before = events.Count;
            var pendingBefore = State.Pending;
            foreach (var b in Behaviours[card.Id]) b.OnChaos(ctx, card);
            var automated = events.Count > before || !ReferenceEquals(State.Pending, pendingBefore);
            events.Add(new ChaosRolled(card, automated));
        }
        return new ActionResult(true, null, events);
    }

    /// <summary>Resolves the current Pending choice; each Pending type accepts its own ids.</summary>
    public ActionResult Choose(string choiceId)
    {
        const string invalid = "That isn't one of the choices";
        return State.Pending switch
        {
            null => ActionResult.Refused("Nothing to choose right now"),
            RevealResolve reveal when choiceId == "done" => ResolveReveal(reveal),
            ScryTop when choiceId == "top" => FinishChoice(),
            ScryTop when choiceId == "bottom" => ResolveScryBottom(),
            AcknowledgePhenomenon ack when choiceId == "continue" => _phenomena.Continue(ack),
            PickOne pick => _phenomena.Pick(pick, choiceId),
            _ => ActionResult.Refused(invalid),
        };
    }

    private ActionResult FinishChoice()
    {
        State.Pending = null;
        return new ActionResult(true, null, []);
    }

    private ActionResult ResolveReveal(RevealResolve reveal)
    {
        foreach (var card in reveal.Cards) State.Deck.PutBottom(card);
        return FinishChoice();
    }

    private ActionResult ResolveScryBottom()
    {
        State.Deck.PutBottom(State.Deck.Draw());
        return FinishChoice();
    }

    public GameState State { get; }
}
