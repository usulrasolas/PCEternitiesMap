using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Deck;
using EternitiesMap.Core.Engine;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Geometry;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Core.Settings;
using EternitiesMap.Core.State;
using EternitiesMap.Core.Turns;

namespace EternitiesMap.Core;

public sealed class Game
{
    private readonly GameSettings _settings;
    private readonly IRandom _random;
    private readonly BehaviourRegistry _registry;
    private readonly IPackSettings _packSettings;
    private readonly WalkEngine _walk;
    private readonly PhenomenonEngine _phenomena;
    internal IReadOnlyDictionary<string, IReadOnlyList<IBehaviour>> Behaviours { get; }

    public Game(IReadOnlyList<CardDef> cards, GameSettings settings, IRandom random,
                BehaviourRegistry registry, IPackSettings packSettings, IReadOnlyList<string>? players = null)
    {
        if (settings.PhenomenonWalkChance is < 0 or > 100)
            throw new GameSetupException("PhenomenonWalkChance must be between 0 and 100.");
        if (settings.PhenomenonHellrideChance is < 0 or > 100)
            throw new GameSetupException("PhenomenonHellrideChance must be between 0 and 100.");

        _settings = settings;
        _random = random;
        _registry = registry;
        _packSettings = packSettings;

        var built = new Dictionary<string, IReadOnlyList<IBehaviour>>();
        foreach (var card in cards)
        {
            if (built.ContainsKey(card.Id))
                throw new GameSetupException($"Duplicate card id \"{card.Id}\".");
            var list = new List<IBehaviour>();
            foreach (var def in card.Behaviours)
            {
                if (!registry.TryCreate(def, out var behaviour, out var error))
                    throw new GameSetupException($"Card \"{card.Id}\": {error}");
                // Guarded: a behaviour that throws names its card, and a card switched off stops running (see Quarantined).
                list.Add(new GuardedBehaviour(card, behaviour!, () => _quarantinedIds.Contains(card.Id)));
            }
            built[card.Id] = list;
        }
        Behaviours = built;

        var deckCards = new List<CardDef>();
        var pool = new List<CardDef>();
        foreach (var card in cards)
        {
            if (card.Kind == CardKind.Plane) deckCards.Add(card);
            else if (settings.PhenomenonMode is PhenomenonMode.Official or PhenomenonMode.OnMap) deckCards.Add(card);
            else if (settings.PhenomenonMode == PhenomenonMode.Classic) pool.Add(card);
        }

        State = new GameState(new PlanarDeck(deckCards));
        if (players is not null) State.Turns = CreateTracker(players);
        foreach (var p in pool) State.AddToPool(p);
        _phenomena = new PhenomenonEngine(State, settings, random, Behaviours, CreateContext,
            (target, hellride, events) => _walk!.CompleteWalk(target, hellride, events));
        _walk = new WalkEngine(State, settings, random, Behaviours, CreateContext, _phenomena);
    }

    private readonly HashSet<string> _quarantinedIds = new(StringComparer.Ordinal);
    private readonly List<CardDef> _quarantined = [];

    /// <summary>
    /// Cards whose behaviour threw, in the order it happened. Each stays where it is (deck, map, pool) but its
    /// behaviours no longer run, for the rest of the game: undo does not bring them back, because the bug would
    /// come back with them.
    /// </summary>
    public IReadOnlyList<CardDef> Quarantined => _quarantined.AsReadOnly();

    public bool IsQuarantined(CardDef card) => _quarantinedIds.Contains(card.Id);

    /// <summary>Puts the state back as it was and switches the failing card off, so the action can be tried again.</summary>
    private void RecoverFrom(BehaviourFailedException failure, GameState before)
    {
        State.RestoreFrom(before);
        if (_quarantinedIds.Add(failure.Card.Id)) _quarantined.Add(failure.Card);
    }

    private const int UndoDepth = 20;
    private readonly List<(GameState State, string Description)> _undo = [];

    /// <summary>
    /// Runs <paramref name="action"/>; when it succeeds, the state from before it ran becomes an undo snapshot.
    /// When it throws, the state is put back as it was and the exception propagates; when a card's behaviour threw
    /// (<see cref="BehaviourFailedException"/>), that card is also switched off first.
    /// </summary>
    private ActionResult Undoable(string description, Func<ActionResult> action)
    {
        var before = State.Clone();
        ActionResult result;
        try { result = action(); }
        catch (BehaviourFailedException failure)
        {
            RecoverFrom(failure, before);
            throw;
        }
        catch
        {
            State.RestoreFrom(before);
            throw;
        }
        if (result.Ok)
        {
            if (!State.ContentEquals(before))
            {
                _undo.Add((before, description));
                if (_undo.Count > UndoDepth) _undo.RemoveAt(0);
            }
        }
        return ReportDeckEmptied(EffectiveDeckCount(before), result);
    }

    /// <summary>
    /// Cards in the deck plus cards held out of it that will return: a pending reveal or pick, and the
    /// phenomenon encountered on a walk in the modes where phenomena are deck cards.
    /// </summary>
    private int EffectiveDeckCount(GameState state)
    {
        var count = state.Deck.Count;
        count += state.Pending switch
        {
            RevealResolve reveal => reveal.Cards.Count,
            PickOne pick => pick.Options.Count,
            _ => 0,
        };
        if (_settings.PhenomenonMode is PhenomenonMode.Official or PhenomenonMode.OnMap
            && state.Walk?.Phenomenon is not null)
            count++;
        return count;
    }

    /// <summary>Adds <see cref="DeckEmptied"/> when a successful action took the effective deck from some cards to none.</summary>
    private ActionResult ReportDeckEmptied(int cardsBefore, ActionResult result) =>
        result.Ok && cardsBefore > 0 && EffectiveDeckCount(State) == 0
            ? result with { Events = [.. result.Events, new DeckEmptied()] }
            : result;

    /// <summary>Null when <see cref="Undo"/> is allowed.</summary>
    public string? UndoBlockedReason => _undo.Count == 0 ? CoreStrings.Undo_Nothing : null;

    /// <summary>Restores the state from before the last successful action.</summary>
    public ActionResult Undo()
    {
        if (UndoBlockedReason is { } blocked) return ActionResult.Refused(blocked);
        var (snapshot, description) = _undo[^1];
        // Restore first: if it throws, the snapshot is still there to try again.
        State.RestoreFrom(snapshot);
        _undo.RemoveAt(_undo.Count - 1);
        return new ActionResult(true, null, [new UndoPerformed(description)]);
    }

    public ActionResult Start()
    {
        var cardsBefore = EffectiveDeckCount(State);
        var before = State.Clone();
        ActionResult result;
        try
        {
            result = _walk.Start();
            // The starting plane is face up before the first turn, so the first player's upkeep applies to it.
            if (result.Ok && State.Turns is not null && State.Active.Count > 0)
            {
                var events = result.Events.ToList();
                StartTurn(extra: false, events);
                result = result with { Events = events };
            }
        }
        catch (BehaviourFailedException failure)
        {
            RecoverFrom(failure, before);
            throw;
        }
        catch
        {
            State.RestoreFrom(before);
            throw;
        }
        return ReportDeckEmptied(cardsBefore, result);
    }

    /// <summary>Sets Pending = ChoosingWalkTarget.</summary>
    public ActionResult BeginWalk() => Undoable(CoreStrings.Undo_BeginWalk, _walk.BeginWalk);

    /// <summary>Cancels a planeswalk being chosen; chaos abilities queued behind it then run.</summary>
    public ActionResult CancelWalk() => Undoable(CoreStrings.Undo_CancelWalk, () => ContinueChaos(_walk.CancelWalk()));

    public ActionResult WalkTo(Coord target) => Undoable(CoreStrings.Undo_Walk, () => ContinueChaos(_walk.WalkTo(target)));

    /// <summary>Null when <see cref="BeginWalk"/> is allowed.</summary>
    public string? WalkBlockedReason => _walk.WalkBlockedReason;

    /// <summary>Manual counter adjustment for any card on the map; negative totals are allowed.</summary>
    public ActionResult AdjustCounter(string cardId, int delta) =>
        delta == 0 ? AdjustCounterCore(cardId, delta) : Undoable(CoreStrings.Undo_Counter, () => AdjustCounterCore(cardId, delta));

    private ActionResult AdjustCounterCore(string cardId, int delta)
    {
        if (State.Pending is not null) return ActionResult.Refused(CoreStrings.Game_FinishStep);
        var card = State.Cells.SelectMany(kv => kv.Value).FirstOrDefault(c => c.Id == cardId);
        if (card is null) return ActionResult.Refused(CoreStrings.Game_CardNotOnMap);

        if (delta == 0) return new ActionResult(true, null, []);

        var events = new List<GameEvent>();
        ((IBehaviourContext)CreateContext(events)).AddCounters(card, delta);
        return new ActionResult(true, null, events);
    }

    /// <summary>Behaviour context writing into <paramref name="events"/>; the active player is null when turn tracking is off.</summary>
    internal BehaviourContext CreateContext(List<GameEvent> events) =>
        new(State, events, _packSettings, Behaviours, State.Turns?.Active);

    /// <summary>
    /// Null when <see cref="RollChaos"/> is allowed. Never throws: this is read to draw the Chaos button, outside any
    /// action, where a card's failing requirement could not be put right. Such a card leaves the button enabled, so
    /// that rolling chaos meets the failure inside an action, which switches the card off.
    /// </summary>
    public string? ChaosBlockedReason
    {
        get
        {
            try { return ChaosBlocked; }
            catch (BehaviourFailedException) { return null; }
        }
    }

    private string? ChaosBlocked
    {
        get
        {
            if (State.Pending is not null) return CoreStrings.Game_FinishStep;
            if (State.Active.Count == 0) return WalkEngine.NotStarted;
            // Merged planes resolve one after the other: a pending ability's held-out cards return to the deck
            // before the next card runs, so the largest single card requirement is enough.
            var needed = State.Active.Max(c => Behaviours.For(c).Select(b => b.RequiredDeckCardsForChaos).DefaultIfEmpty(0).Max());
            return needed > State.Deck.Count ? CoreStrings.Game_DeckTooSmallForChaos : null;
        }
    }

    /// <summary>
    /// Runs every behaviour's OnChaos for every active card, in order. A card is "automated" when its hooks
    /// emitted an event or set a Pending; otherwise the UI is told to zoom the card so the players can read it.
    /// When a card sets a Pending, the cards after it wait in <see cref="GameState.ChaosQueue"/> until it resolves.
    /// </summary>
    public ActionResult RollChaos() => Undoable(CoreStrings.Undo_Chaos, RollChaosCore);

    private ActionResult RollChaosCore()
    {
        var blocked = ChaosBlocked;
        if (blocked is not null) return ActionResult.Refused(blocked);

        var events = new List<GameEvent>();
        RunChaos(State.Active.ToList(), events);
        return new ActionResult(true, null, events);
    }

    /// <summary>Runs chaos for <paramref name="cards"/> until one sets a Pending; the rest are queued.</summary>
    private void RunChaos(IReadOnlyList<CardDef> cards, List<GameEvent> events)
    {
        State.ChaosQueue = [];
        var ctx = CreateContext(events);
        for (var i = 0; i < cards.Count; i++)
        {
            var card = cards[i];
            var before = events.Count;
            foreach (var b in Behaviours.For(card))
            {
                // A behaviour that sets a Pending would overwrite an earlier one from the same card (and can
                // strand cards held out by it); skip those while a pending step is already open.
                if (State.Pending is not null && b.SetsPendingOnChaos) continue;
                b.OnChaos(ctx, card);
            }
            var pending = State.Pending is not null;
            events.Add(new ChaosRolled(card, pending || events.Count > before));
            if (!pending) continue;
            State.ChaosQueue = cards.Skip(i + 1).ToArray();
            return;
        }
    }

    /// <summary>
    /// After a successful step: once nothing is pending, forces any planeswalk a threshold deferred, then (if that
    /// left nothing pending) runs the chaos abilities still queued.
    /// </summary>
    private ActionResult ContinueChaos(ActionResult result)
    {
        if (!result.Ok || State.Pending is not null || State.Walk is not null
            || (State.ChaosQueue.Count == 0 && State.DeferredThresholds.Count == 0))
            return result;
        var events = result.Events.ToList();
        ResolveDeferred(events);
        if (State.Pending is null && State.ChaosQueue.Count > 0) RunChaos(State.ChaosQueue, events);
        return result with { Events = events };
    }

    /// <summary>Re-checks the cards that deferred a threshold; those no longer active are forgotten.</summary>
    private void ResolveDeferred(List<GameEvent> events)
    {
        var waiting = State.DeferredThresholds;
        State.DeferredThresholds = [];
        var ctx = CreateContext(events);
        foreach (var card in waiting.Where(State.Active.Contains))
            foreach (var b in Behaviours.For(card)) b.OnStepResolved(ctx, card);
    }

    /// <summary>Resolves the current Pending choice; each Pending type accepts its own ids.</summary>
    public ActionResult Choose(string choiceId) => Undoable(CoreStrings.Undo_Choice, () => ContinueChaos(ChooseCore(choiceId)));

    private ActionResult ChooseCore(string choiceId)
    {
        var invalid = CoreStrings.Game_InvalidChoice;
        return State.Pending switch
        {
            null => ActionResult.Refused(CoreStrings.Game_NothingToChoose),
            RevealResolve reveal when choiceId == "done" => ResolveReveal(reveal),
            ScryTop scry when choiceId == "top" => FinishChoice(new CardMovedInDeck(scry.Card, true)),
            ScryTop when choiceId == "bottom" => ResolveScryBottom(),
            AcknowledgePhenomenon ack when choiceId == "continue" => _phenomena.Continue(ack),
            PickOne pick => _phenomena.Pick(pick, choiceId),
            _ => ActionResult.Refused(invalid),
        };
    }

    private ActionResult FinishChoice(params IReadOnlyList<GameEvent> events)
    {
        State.Pending = null;
        return new ActionResult(true, null, events);
    }

    private ActionResult ResolveReveal(RevealResolve reveal)
    {
        foreach (var card in reveal.Cards) State.Deck.PutBottom(card);
        return FinishChoice([.. reveal.Cards.Select(c => new CardMovedInDeck(c, false))]);
    }

    private ActionResult ResolveScryBottom()
    {
        var card = State.Deck.Draw();
        State.Deck.PutBottom(card);
        return FinishChoice(new CardMovedInDeck(card, false));
    }

    public GameState State { get; }

    /// <summary>Null when a turn action is allowed.</summary>
    public string? NextTurnBlockedReason =>
        State.Turns is null ? CoreStrings.Turns_Off
        : State.Active.Count == 0 ? WalkEngine.NotStarted
        : State.Pending is not null ? CoreStrings.Game_FinishStep
        : null;

    /// <summary>Advances to the next player (or the extra-turn override) and runs upkeep for every active card.</summary>
    public ActionResult NextTurn() => Undoable(CoreStrings.Undo_NextTurn, NextTurnCore);

    private ActionResult NextTurnCore()
    {
        if (NextTurnBlockedReason is { } blocked) return ActionResult.Refused(blocked);
        var turns = State.Turns!;
        var extra = turns.Advance();
        var events = new List<GameEvent>();
        StartTurn(extra, events);
        return new ActionResult(true, null, events);
    }

    /// <summary>Announces the active player's turn and runs upkeep for every active card.</summary>
    private void StartTurn(bool extra, List<GameEvent> events)
    {
        events.Add(new TurnAdvanced(State.Turns!.Active, extra));
        var ctx = CreateContext(events);
        foreach (var card in State.Active.ToList())
            foreach (var b in Behaviours.For(card)) b.OnUpkeep(ctx, card);
    }

    /// <summary>Gives <paramref name="player"/> (default: the current active player) the next turn.</summary>
    public ActionResult ExtraTurn(string? player = null) => Undoable(CoreStrings.Undo_ExtraTurn, () => ExtraTurnCore(player));

    private ActionResult ExtraTurnCore(string? player)
    {
        if (NextTurnBlockedReason is { } blocked) return ActionResult.Refused(blocked);
        var turns = State.Turns!;
        var requested = player?.Trim() ?? turns.Active;
        var canonical = turns.Resolve(requested);
        if (canonical is null) return ActionResult.Refused(string.Format(CoreStrings.Turns_NoPlayer, requested));
        if (turns.NextOverride is { } pending)
            return ActionResult.Refused(string.Format(CoreStrings.Turns_ExtraAlreadySet, pending));
        turns.SetOverride(canonical);
        return new ActionResult(true, null, [new ExtraTurnGranted(canonical)]);
    }

    /// <summary>Makes <paramref name="player"/> active without running upkeep.</summary>
    public ActionResult SetActivePlayer(string player) => Undoable(CoreStrings.Undo_SetActive, () => SetActivePlayerCore(player));

    private ActionResult SetActivePlayerCore(string player)
    {
        if (NextTurnBlockedReason is { } blocked) return ActionResult.Refused(blocked);
        var turns = State.Turns!;
        var requested = player?.Trim() ?? "";
        var canonical = turns.Resolve(requested);
        if (canonical is null) return ActionResult.Refused(string.Format(CoreStrings.Turns_NoPlayer, requested));
        turns.SetActive(canonical);
        return new ActionResult(true, null, [new ActivePlayerSet(canonical)]);
    }

    /// <summary>Removes a player; removing the active player starts the next turn (upkeep runs).</summary>
    public ActionResult RemovePlayer(string player) => Undoable(CoreStrings.Undo_RemovePlayer, () => RemovePlayerCore(player));

    private ActionResult RemovePlayerCore(string player)
    {
        if (NextTurnBlockedReason is { } blocked) return ActionResult.Refused(blocked);
        var turns = State.Turns!;
        var requested = player?.Trim() ?? "";
        var canonical = turns.Resolve(requested);
        if (canonical is null) return ActionResult.Refused(string.Format(CoreStrings.Turns_NoPlayer, requested));
        if (turns.Players.Count == 1) return ActionResult.Refused(CoreStrings.Turns_LastPlayer);
        var (turnStarted, extra) = turns.Remove(canonical);
        var events = new List<GameEvent> { new PlayerRemoved(canonical) };
        // Ruling 10: removing the active player starts the next player's turn, upkeep included.
        if (turnStarted) StartTurn(extra, events);
        return new ActionResult(true, null, events);
    }

    private static TurnTracker CreateTracker(IReadOnlyList<string> players)
    {
        if (players.Count is < 2 or > 12)
            throw new GameSetupException(CoreStrings.Turns_PlayerCount);
        var names = players.Select(p => p?.Trim() ?? "").ToList();
        if (names.Any(n => n.Length == 0))
            throw new GameSetupException(CoreStrings.Turns_BlankName);
        if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count)
            throw new GameSetupException(CoreStrings.Turns_DuplicateName);
        return new TurnTracker(names);
    }
}
