using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Geometry;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Core.State;

namespace EternitiesMap.Core.Engine;

/// <summary>Start, walking, hellriding, filling and culling.</summary>
internal sealed class WalkEngine(
    GameState state,
    GameSettings settings,
    IRandom random,
    IReadOnlyDictionary<string, IReadOnlyList<IBehaviour>> behaviours,
    Func<List<GameEvent>, BehaviourContext> createContext)
{
    private const int VisibleDistance = 3;

    public ActionResult Start()
    {
        if (state.Cells.Any()) return ActionResult.Refused("The game has already started");

        var events = new List<GameEvent>();
        state.Deck.Shuffle(random);
        events.Add(new DeckShuffled());

        CardDef? origin = null;
        var attempts = state.Deck.Count;
        for (var i = 0; i < attempts && state.Deck.Count > 0; i++)
        {
            var card = state.Deck.Draw();
            if (settings.PhenomenonMode == PhenomenonMode.Official && card.Kind == CardKind.Phenomenon)
            {
                state.Deck.PutBottom(card);
                continue;
            }
            origin = card;
            break;
        }

        if (origin is not null)
        {
            state.AddToCell(Coord.Origin, origin);
            events.Add(new PlaneRevealed(origin, Coord.Origin));
            OnEnterPlanes(events);
            Fill(events);
            // An enter hook ran before the map was filled; refresh any walk it requested.
            if (state.Pending is ChoosingWalkTarget)
            {
                var (targets, hellride) = ComputeTargets(state);
                state.Pending = targets.Count == 0 && hellride.Count == 0 ? null : new ChoosingWalkTarget(targets, hellride);
            }
        }
        return new ActionResult(true, null, events);
    }

    public string? WalkBlockedReason
    {
        get
        {
            if (state.Pending is not null) return "Finish the current step first";
            var (targets, hellride) = ComputeTargets(state);
            return targets.Count == 0 && hellride.Count == 0 ? "No plane can be reached" : null;
        }
    }

    public ActionResult BeginWalk()
    {
        var blocked = WalkBlockedReason;
        if (blocked is not null) return ActionResult.Refused(blocked);
        var (targets, hellride) = ComputeTargets(state);
        state.Pending = new ChoosingWalkTarget(targets, hellride);
        return new ActionResult(true, null, []);
    }

    public ActionResult CancelWalk()
    {
        if (state.Pending is not ChoosingWalkTarget) return ActionResult.Refused("No planeswalk to cancel");
        state.Pending = null;
        return new ActionResult(true, null, []);
    }

    public ActionResult WalkTo(Coord target)
    {
        if (state.Pending is not ChoosingWalkTarget choosing) return ActionResult.Refused("Start a planeswalk first");
        var hellride = choosing.HellrideTargets.Contains(target);
        if (!hellride && !choosing.Targets.Contains(target))
            return ActionResult.Refused("That plane can't be reached from here");

        // Task 9: the phenomenon encounter hooks in here, before the walk is completed.
        var events = new List<GameEvent>();
        CompleteWalk(target, hellride, events);
        return new ActionResult(true, null, events);
    }

    /// <summary>Walk steps 1–9. Internal so a suspended walk (phenomenon) can resume here.</summary>
    internal void CompleteWalk(Coord target, bool hellride, List<GameEvent> events)
    {
        // 1. leave hooks, PreTranslateReset
        OnLeavePlanes(events);
        if (settings.PreTranslateReset)
            foreach (var card in state.Active) ResetCounters(card, "Planeswalk", events);

        // 2. hellride draws into the target
        if (hellride) state.AddToCell(target, state.Deck.Draw());

        // 3. translate
        state.TranslateAll(target);

        // 4. fill
        Fill(events);

        // 5. distance reset
        if (settings.DistanceReset)
            foreach (var card in CardsBeyondVisible())
                ResetCounters(card, "Too far away", events);

        // 6. cull
        if (settings.CullDistantPlanes) Cull(events);

        // 7. persistent phenomena end
        foreach (var p in state.PersistentPhenomena.ToList()) state.RemovePersistent(p);

        // 8. enter hooks (Pending is cleared first so a hook may request a planeswalk)
        state.Pending = null;
        OnEnterPlanes(events);

        // 9. done
        events.Add(new Planeswalked([.. state.Active], hellride));
    }

    private void OnLeavePlanes(List<GameEvent> events)
    {
        var ctx = createContext(events);
        foreach (var card in state.Active.ToList())
            foreach (var b in BehavioursOf(card)) b.OnLeaveActive(ctx, card);
    }

    private void OnEnterPlanes(List<GameEvent> events)
    {
        var ctx = createContext(events);
        foreach (var card in state.Active.ToList())
            foreach (var b in BehavioursOf(card)) b.OnEnterActive(ctx, card);
    }

    private IReadOnlyList<IBehaviour> BehavioursOf(CardDef card) =>
        behaviours.TryGetValue(card.Id, out var list) ? list : [];

    /// <summary>Orthogonal occupied cells to walk to, and empty diagonals to hellride into (needs a card in the deck).</summary>
    internal static (IReadOnlyList<Coord> Targets, IReadOnlyList<Coord> Hellride) ComputeTargets(GameState state)
    {
        var targets = Coord.Orthogonals.Where(c => state.CellOrNull(c) is not null).ToList();
        var hellride = state.Deck.Count > 0
            ? Coord.Diagonals.Where(c => state.CellOrNull(c) is null).ToList()
            : [];
        return (targets, hellride);
    }

    private void Fill(List<GameEvent> events)
    {
        foreach (var c in Coord.Orthogonals)
        {
            if (state.CellOrNull(c) is not null || state.Deck.Count == 0) continue;
            var card = state.Deck.Draw();
            state.AddToCell(c, card);
            events.Add(new PlaneRevealed(card, c));
        }
    }

    /// <summary>Occupied cells beyond the visible distance, ordered Y descending then X ascending.</summary>
    private List<(Coord At, List<CardDef> Cards)> FarCells() =>
        state.Cells.Where(kv => kv.Key.Distance > VisibleDistance)
            .OrderByDescending(kv => kv.Key.Y).ThenBy(kv => kv.Key.X)
            .Select(kv => (kv.Key, kv.Value.ToList())).ToList();

    private List<CardDef> CardsBeyondVisible() => FarCells().SelectMany(f => f.Cards).ToList();

    private void Cull(List<GameEvent> events)
    {
        var far = FarCells();
        if (far.Count == 0) return;

        var returned = new List<CardDef>();
        foreach (var (at, cards) in far)
        {
            state.ClearCell(at);
            foreach (var card in cards)
            {
                if (settings.ResetOnReturn) ResetCounters(card, "Returned to the deck", events);
                state.Deck.PutBottom(card);
                returned.Add(card);
            }
        }
        events.Add(new CardsReturned(returned));
        state.Deck.Shuffle(random);
        events.Add(new DeckShuffled());
    }

    private void ResetCounters(CardDef card, string reason, List<GameEvent> events)
    {
        if (state.GetCounters(card) == 0) return;
        state.SetCounters(card, 0);
        events.Add(new CountersReset(card, reason));
    }
}
