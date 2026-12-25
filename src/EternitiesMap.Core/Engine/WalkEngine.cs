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
    Func<List<GameEvent>, BehaviourContext> createContext,
    PhenomenonEngine phenomena)
{
    private const int VisibleDistance = 3;
    internal static string NotStarted => CoreStrings.Walk_NotStarted;

    public ActionResult Start()
    {
        if (state.Cells.Any()) return ActionResult.Refused(CoreStrings.Walk_AlreadyStarted);
        // Every mode needs a plane at the origin; refuse before shuffling so nothing changes.
        if (!state.Deck.Cards.Any(c => c.Kind == CardKind.Plane))
            return ActionResult.Refused(CoreStrings.Walk_NoPlanesInDeck);

        var events = new List<GameEvent>();
        state.Deck.Shuffle(random);
        events.Add(new DeckShuffled());

        CardDef? origin = null;
        var attempts = state.Deck.Count;
        for (var i = 0; i < attempts && state.Deck.Count > 0; i++)
        {
            var card = state.Deck.Draw();
            // Official and OnMap: the origin is always a plane.
            if ((settings.PhenomenonMode is PhenomenonMode.Official or PhenomenonMode.OnMap) && card.Kind == CardKind.Phenomenon)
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
            Fill(events);
            OnEnterPlanes(events);
            // Enter hooks see the filled map, like a completed walk.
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
            if (state.Pending is not null) return CoreStrings.Game_FinishStep;
            if (!state.Cells.Any()) return NotStarted;
            var (targets, hellride) = ComputeTargets(state);
            return targets.Count == 0 && hellride.Count == 0 ? CoreStrings.Walk_Unreachable : null;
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
        if (state.Pending is not ChoosingWalkTarget) return ActionResult.Refused(CoreStrings.Walk_NothingToCancel);
        state.Pending = null;
        return new ActionResult(true, null, [new WalkCancelled()]);
    }

    public ActionResult WalkTo(Coord target)
    {
        if (state.Pending is not ChoosingWalkTarget choosing) return ActionResult.Refused(CoreStrings.Walk_StartFirst);
        var hellride = choosing.HellrideTargets.Contains(target);
        if (!hellride && !choosing.Targets.Contains(target))
            return ActionResult.Refused(CoreStrings.Walk_NotFromHere);

        // A phenomenon may be met first (before walk step 2); the walk then waits for Choose.
        var events = new List<GameEvent>();
        phenomena.Walk(target, hellride, events);
        return new ActionResult(true, null, events);
    }

    /// <summary>Walk steps 1–9; called by <see cref="PhenomenonEngine"/>. The target may already hold planes (Official redraw, merge).</summary>
    internal void CompleteWalk(Coord target, bool hellride, List<GameEvent> events)
    {
        // Chaos abilities still queued belonged to the planes being left.
        state.ChaosQueue = [];
        var ctx = createContext(events);

        // 1. leave hooks, PreTranslateReset
        OnLeavePlanes(events);
        if (settings.PreTranslateReset)
            foreach (var card in state.Active.ToList()) ctx.SetCounters(card, 0, CoreStrings.Reset_Walk);

        // 2. hellride draws into the target, unless the phenomenon engine already placed planes there
        if (hellride && state.CellOrNull(target) is null) state.AddToCell(target, state.Deck.Draw());

        // 3. translate
        state.TranslateAll(target);

        // 4. fill
        Fill(events);

        // 5. distance reset
        if (settings.DistanceReset)
            foreach (var card in CardsBeyondVisible())
                ctx.SetCounters(card, 0, CoreStrings.Reset_TooFar);

        // 6. cull, then fill again: with a small deck the first fill can run dry, and the cards the cull just
        // returned would otherwise leave a neighbour empty (and unwalkable) while the deck holds cards for it.
        if (settings.CullDistantPlanes && Cull(ctx, events)) Fill(events);

        // 7. persistent phenomena end
        foreach (var p in state.PersistentPhenomena.ToList()) state.RemovePersistent(p);

        // 8. arrival is logged before enter hooks so effects and forced-planeswalk messages follow it
        state.Pending = null;
        events.Add(new Planeswalked([.. state.Active], hellride, target));
        OnEnterPlanes(events);
    }

    private void OnLeavePlanes(List<GameEvent> events)
    {
        var ctx = createContext(events);
        foreach (var card in state.Active.ToList())
            foreach (var b in behaviours.For(card)) b.OnLeaveActive(ctx, card);
    }

    private void OnEnterPlanes(List<GameEvent> events)
    {
        var ctx = createContext(events);
        foreach (var card in state.Active.ToList())
            foreach (var b in behaviours.For(card)) b.OnEnterActive(ctx, card);
    }

    /// <summary>Orthogonal occupied cells to walk to, and empty diagonals to hellride into (needs a card in the deck).</summary>
    internal static (IReadOnlyList<Coord> Targets, IReadOnlyList<Coord> Hellride) ComputeTargets(GameState state)
    {
        var targets = Coord.Orthogonals.Where(c => state.CellOrNull(c) is not null).ToList();
        var hellride = state.Deck.Count > 0
            ? Coord.Diagonals.Where(c => state.CellOrNull(c) is null).ToList()
            : [];
        // Read-only views: Pending records are shared by reference with undo snapshots.
        return (targets.AsReadOnly(), hellride.AsReadOnly());
    }

    private void Fill(List<GameEvent> events)
    {
        foreach (var c in Coord.Orthogonals)
        {
            if (state.CellOrNull(c) is not null) continue;
            // Official: phenomena drawn while filling go to the bottom; each card is looked at once per cell.
            // OnMap places them face up like planes; they are encountered when walked into.
            for (var looked = state.Deck.Count; looked > 0; looked--)
            {
                var card = state.Deck.Draw();
                if (settings.PhenomenonMode == PhenomenonMode.Official && card.Kind == CardKind.Phenomenon)
                {
                    state.Deck.PutBottom(card);
                    continue;
                }
                state.AddToCell(c, card);
                events.Add(new PlaneRevealed(card, c));
                break;
            }
        }
    }

    /// <summary>Occupied cells beyond the visible distance, ordered Y descending then X ascending.</summary>
    private List<(Coord At, List<CardDef> Cards)> FarCells() =>
        state.Cells.Where(kv => kv.Key.Distance > VisibleDistance)
            .OrderByDescending(kv => kv.Key.Y).ThenBy(kv => kv.Key.X)
            .Select(kv => (kv.Key, kv.Value.ToList())).ToList();

    private List<CardDef> CardsBeyondVisible() => FarCells().SelectMany(f => f.Cards).ToList();

    /// <summary>Returns distant cards to the deck and shuffles; false when there was nothing to return.</summary>
    private bool Cull(BehaviourContext ctx, List<GameEvent> events)
    {
        var far = FarCells();
        if (far.Count == 0) return false;

        var returned = new List<CardDef>();
        foreach (var (at, _) in far) ReturnCellToBottom(state, ctx, at, settings.ResetOnReturn, returned);
        events.Add(new CardsReturned(returned));
        state.Deck.Shuffle(random);
        events.Add(new DeckShuffled());
        return true;
    }

    internal static string ReturnedToDeck => CoreStrings.Reset_Returned;

    /// <summary>
    /// Empties the cell at <paramref name="at"/>: each card (counters reset first through <paramref name="ctx"/>
    /// when <paramref name="resetOnReturn"/>) goes to the bottom of the deck and is appended to <paramref name="returned"/>.
    /// </summary>
    internal static void ReturnCellToBottom(GameState state, BehaviourContext ctx, Coord at, bool resetOnReturn,
        List<CardDef> returned)
    {
        if (state.CellOrNull(at) is not { } cell) return;
        var cards = cell.ToList();
        state.ClearCell(at);
        foreach (var card in cards)
        {
            if (resetOnReturn) ctx.SetCounters(card, 0, ReturnedToDeck);
            state.Deck.PutBottom(card);
            returned.Add(card);
        }
    }
}
