using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Geometry;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Core.State;

namespace EternitiesMap.Core.Engine;

/// <summary>
/// Phenomenon encounters on a planeswalk (spec §6.3): decides whether the walk meets a phenomenon,
/// suspends it while the phenomenon resolves, then completes it through <paramref name="completeWalk"/>
/// (walk steps 1–9). Every planeswalk to a chosen target goes through <see cref="Walk"/>.
/// </summary>
internal sealed class PhenomenonEngine(
    GameState state,
    GameSettings settings,
    IRandom random,
    IReadOnlyDictionary<string, IReadOnlyList<IBehaviour>> behaviours,
    Func<List<GameEvent>, BehaviourContext> createContext,
    Action<Coord, bool, List<GameEvent>> completeWalk)
{
    private const string Invalid = "That isn't one of the choices";
    private const string NoPlane = "No plane could be drawn — the planeswalk is cancelled";

    /// <summary>Walks to a validated target, unless a phenomenon is met first (then the walk is suspended).</summary>
    public void Walk(Coord target, bool hellride, List<GameEvent> events)
    {
        switch (settings.PhenomenonMode)
        {
            case PhenomenonMode.Official or PhenomenonMode.OnMap when hellride:
                DrawDestination(target, hellride, state.Deck.Count, events);
                break;
            case PhenomenonMode.OnMap when MapPhenomenon(target) is { } card:
                // Held out while it resolves; then the redraw chain fills the cell. It joins the deck's bottom
                // only after resolving, so the chain never draws it again.
                state.RemoveFromCell(target, card);
                Encounter(card, new WalkInProgress(target, hellride, card, state.Deck.Count), events);
                break;
            case PhenomenonMode.Classic when RollClassic(hellride) is { } card:
                Encounter(card, new WalkInProgress(target, hellride, card), events);
                break;
            default:
                Finish(target, hellride, null, events);
                break;
        }
    }

    /// <summary>Resolves "continue" on an <see cref="AcknowledgePhenomenon"/>: its revealed planes (if any) become the destination.</summary>
    public ActionResult Continue(AcknowledgePhenomenon ack)
    {
        if (state.Walk is not { } walk) return ActionResult.Refused(Invalid);
        var events = new List<GameEvent>();
        if (ack.Revealed.Count > 0) Merge(walk, ack.Revealed, events);
        else Resume(walk, events);
        return new ActionResult(true, null, events);
    }

    /// <summary>Resolves a <see cref="PickOne"/> from pick-to-top: chosen on top, the rest to the bottom in order.</summary>
    public ActionResult Pick(PickOne pick, string choiceId)
    {
        if (state.Walk is not { } walk) return ActionResult.Refused(Invalid);
        var chosen = pick.Options.FirstOrDefault(c => c.Id == choiceId);
        if (chosen is null) return ActionResult.Refused(Invalid);

        var events = new List<GameEvent>();
        foreach (var card in pick.Options)
        {
            if (card == chosen) continue;
            state.Deck.PutBottom(card);
            events.Add(new CardMovedInDeck(card, false));
        }
        state.Deck.PutTop(chosen);
        events.Add(new CardMovedInDeck(chosen, true));

        Resume(walk, events);
        return new ActionResult(true, null, events);
    }

    /// <summary>OnMap: the phenomenon lying face up in the cell being walked into, if any.</summary>
    private CardDef? MapPhenomenon(Coord target) =>
        state.CellOrNull(target)?.FirstOrDefault(c => c.Kind == CardKind.Phenomenon);

    /// <summary>Official and OnMap modes: phenomena are planar-deck cards, encountered then redrawn for.</summary>
    private bool PhenomenaInDeck => settings.PhenomenonMode is PhenomenonMode.Official or PhenomenonMode.OnMap;

    /// <summary>Classic roll; no random call when the chance is 0 or no pool card is eligible.</summary>
    private CardDef? RollClassic(bool hellride)
    {
        var chance = hellride ? settings.PhenomenonHellrideChance : settings.PhenomenonWalkChance;
        if (chance == 0) return null;
        var eligible = state.PhenomenonPool
            .Where(c => behaviours.For(c).All(b => b.RequiredDeckCards <= state.Deck.Count))
            .ToList();
        if (eligible.Count == 0) return null;
        if (random.NextInt(100) >= chance) return null;
        return eligible[random.NextInt(eligible.Count)];
    }

    /// <summary>
    /// Official hellride, and OnMap replacement of a phenomenon walked into: draws for the destination; a plane
    /// takes the cell, a phenomenon is encountered (and redrawn for after it resolves). Gives up after
    /// <paramref name="drawsLeft"/> draws, leaving the cell empty and the players on their current plane.
    /// </summary>
    private void DrawDestination(Coord target, bool hellride, int drawsLeft, List<GameEvent> events)
    {
        var prior = state.Walk;
        while (drawsLeft > 0 && state.Deck.Count > 0)
        {
            var card = state.Deck.Draw();
            drawsLeft--;
            if (card.Kind == CardKind.Phenomenon)
            {
                // Phenomena already met on this walk stay recorded so each persisting one is kept.
                IReadOnlyList<CardDef>? earlier = prior?.Phenomenon is { } met ? [.. prior.EarlierPhenomena ?? [], met] : null;
                Encounter(card, new WalkInProgress(target, hellride, card, drawsLeft, earlier), events);
                return;
            }
            state.AddToCell(target, card);
            Finish(target, hellride, prior, events);
            return;
        }

        var walk = state.Walk;
        var last = walk?.Phenomenon;
        RecordPersisting(walk);
        state.Walk = null;
        state.Pending = null;
        if (last is not null) events.Add(new Reminder(last, NoPlane, false));
    }

    private void Encounter(CardDef card, WalkInProgress walk, List<GameEvent> events)
    {
        state.Walk = walk;
        events.Add(new PhenomenonEncountered(card));
        var ctx = createContext(events);
        var previous = state.Pending;
        var claimed = false;
        foreach (var b in behaviours.For(card))
            if (b.OnEncounteredAsPhenomenon(ctx, card)) { claimed = true; break; }
        // Never leave a walk suspended without a pending step (a broken/custom behaviour could return true
        // without setting one): fall back to the plain acknowledge step.
        if (!claimed || state.Pending is null || ReferenceEquals(state.Pending, previous))
            state.Pending = new AcknowledgePhenomenon(card, []);
    }

    /// <summary>Continues a suspended walk at step 2 once its phenomenon has resolved.</summary>
    private void Resume(WalkInProgress walk, List<GameEvent> events)
    {
        if (PhenomenaInDeck && walk.Phenomenon is not null)
        {
            state.Deck.PutBottom(walk.Phenomenon);
            DrawDestination(walk.Target, walk.Hellride, walk.DrawsLeft, events);
            return;
        }
        Finish(walk.Target, walk.Hellride, walk, events);
    }

    /// <summary>Places both planes at the target (an orthogonal target's card goes to the bottom) and completes the walk.</summary>
    private void Merge(WalkInProgress walk, IReadOnlyList<CardDef> planes, List<GameEvent> events)
    {
        if (PhenomenaInDeck && walk.Phenomenon is not null)
            state.Deck.PutBottom(walk.Phenomenon);

        if (state.CellOrNull(walk.Target) is not null)
        {
            var returned = new List<CardDef>();
            var ctx = createContext(events);
            WalkEngine.ReturnCellToBottom(state, ctx, walk.Target, settings.ResetOnReturn, returned);
            events.Add(new CardsReturned(returned, Distant: false));
        }
        foreach (var plane in planes) state.AddToCell(walk.Target, plane);
        Finish(walk.Target, walk.Hellride, walk, events);
    }

    /// <summary>
    /// Completes the walk (steps 1–9; step 7 clears old persistent phenomena), then records every persisting
    /// phenomenon met on it (<paramref name="walk"/>, when the walk was suspended).
    /// </summary>
    private void Finish(Coord target, bool hellride, WalkInProgress? walk, List<GameEvent> events)
    {
        state.Walk = null;
        completeWalk(target, hellride, events);
        RecordPersisting(walk);
    }

    /// <summary>Records every phenomenon met on <paramref name="walk"/> that persists until the next planeswalk.</summary>
    private void RecordPersisting(WalkInProgress? walk)
    {
        if (walk is null) return;
        IEnumerable<CardDef> met = walk.EarlierPhenomena ?? [];
        if (walk.Phenomenon is { } current) met = met.Append(current);
        foreach (var phenomenon in met.Distinct())
            if (behaviours.For(phenomenon).Any(b => b.PersistsUntilPlaneswalk))
                state.AddPersistent(phenomenon);
    }
}
