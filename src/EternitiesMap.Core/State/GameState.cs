using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Deck;
using EternitiesMap.Core.Geometry;
using EternitiesMap.Core.Turns;

namespace EternitiesMap.Core.State;

public sealed class GameState
{
    private readonly Dictionary<Coord, List<CardDef>> _map = [];
    private readonly Dictionary<string, int> _counters = [];
    private readonly List<CardDef> _pool = [];
    private readonly List<CardDef> _persistent = [];

    internal GameState(PlanarDeck deck) => Deck = deck;

    public PlanarDeck Deck { get; private set; }

    /// <summary>Snapshot view; usually one card per cell. Later state changes do not affect it and mutating it is impossible.</summary>
    public IReadOnlyDictionary<Coord, IReadOnlyList<CardDef>> Map =>
        _map.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<CardDef>)Array.AsReadOnly(kv.Value.ToArray())).AsReadOnly();

    /// <summary>Snapshot of the cards at the origin.</summary>
    public IReadOnlyList<CardDef> Active =>
        _map.TryGetValue(Coord.Origin, out var l) ? Array.AsReadOnly(l.ToArray()) : Array.AsReadOnly(Array.Empty<CardDef>());

    /// <summary>Snapshot of the phenomenon pool.</summary>
    public IReadOnlyList<CardDef> PhenomenonPool => Array.AsReadOnly(_pool.ToArray());

    /// <summary>Snapshot of the persistent phenomena.</summary>
    public IReadOnlyList<CardDef> PersistentPhenomena => Array.AsReadOnly(_persistent.ToArray());

    public int GetCounters(CardDef card) => _counters.TryGetValue(card.Id, out var n) ? n : 0;

    public Pending? Pending { get; internal set; }

    public TurnTracker? Turns { get; internal set; }

    /// <summary>The planeswalk suspended while a phenomenon resolves; null otherwise.</summary>
    internal WalkInProgress? Walk { get; set; }

    /// <summary>
    /// Active cards whose chaos ability still has to run: when one merged plane's chaos sets a Pending, the
    /// cards after it wait here until that Pending resolves. Always replaced, never mutated in place.
    /// </summary>
    internal IReadOnlyList<CardDef> ChaosQueue { get; set; } = [];

    /// <summary>
    /// Cards that reached their counter threshold while another step was pending; their forced planeswalk is checked
    /// again once that step resolves. Always replaced, never mutated in place.
    /// </summary>
    internal IReadOnlyList<CardDef> DeferredThresholds { get; set; } = [];

    // ---- internal mutators (engine only) ----

    internal void AddToCell(Coord at, CardDef card)
    {
        if (!_map.TryGetValue(at, out var l)) _map[at] = l = [];
        l.Add(card);
    }

    internal bool RemoveFromCell(Coord at, CardDef card)
    {
        if (!_map.TryGetValue(at, out var l) || !l.Remove(card)) return false;
        if (l.Count == 0) _map.Remove(at);
        return true;
    }

    internal void ClearCell(Coord at) => _map.Remove(at);

    /// <summary>Engine-side enumeration of occupied cells (no snapshot allocation).</summary>
    internal IEnumerable<KeyValuePair<Coord, List<CardDef>>> Cells => _map;

    internal IReadOnlyList<CardDef>? CellOrNull(Coord at) => _map.TryGetValue(at, out var l) ? l : null;

    /// <summary>Moves every card by <c>-offset</c>, rebuilding the map.</summary>
    internal void TranslateAll(Coord offset)
    {
        var moved = new List<KeyValuePair<Coord, List<CardDef>>>(_map);
        _map.Clear();
        foreach (var (k, v) in moved) _map[k - offset] = v;
    }

    internal void SetCounters(CardDef card, int value)
    {
        if (value == 0) _counters.Remove(card.Id);
        else _counters[card.Id] = value;
    }

    internal void AddToPool(CardDef card) => _pool.Add(card);
    internal bool RemoveFromPool(CardDef card) => _pool.Remove(card);
    internal void AddPersistent(CardDef card)
    {
        if (!_persistent.Contains(card)) _persistent.Add(card);
    }
    internal bool RemovePersistent(CardDef card) => _persistent.Remove(card);

    /// <summary>Overwrites every field with a deep copy of <paramref name="snapshot"/>, keeping this instance (and its Deck instance) alive for the engines.</summary>
    internal void RestoreFrom(GameState snapshot)
    {
        var c = snapshot.Clone();
        Deck.RestoreFrom(c.Deck);
        _map.Clear();
        foreach (var (k, v) in c._map) _map[k] = v;
        _counters.Clear();
        foreach (var (k, v) in c._counters) _counters[k] = v;
        _pool.Clear();
        _pool.AddRange(c._pool);
        _persistent.Clear();
        _persistent.AddRange(c._persistent);
        Pending = c.Pending;
        Turns = c.Turns;
        Walk = c.Walk;
        ChaosQueue = c.ChaosQueue;
        DeferredThresholds = c.DeferredThresholds;
    }

    /// <summary>Structural comparison, used to avoid pushing an undo snapshot for a successful no-op action.</summary>
    internal bool ContentEquals(GameState other)
    {
        if (!Deck.Cards.SequenceEqual(other.Deck.Cards)) return false;
        if (_map.Count != other._map.Count) return false;
        foreach (var (key, cards) in _map)
            if (!other._map.TryGetValue(key, out var otherCards) || !cards.SequenceEqual(otherCards)) return false;
        if (_counters.Count != other._counters.Count) return false;
        foreach (var (id, value) in _counters)
            if (!other._counters.TryGetValue(id, out var otherValue) || otherValue != value) return false;
        if (!_pool.SequenceEqual(other._pool) || !_persistent.SequenceEqual(other._persistent)) return false;
        if (!Equals(Pending, other.Pending) || !Equals(Walk, other.Walk)) return false;
        if (Turns is null != other.Turns is null) return false;
        if (Turns is { } turns && other.Turns is { } otherTurns
            && (turns.Active != otherTurns.Active || turns.NextOverride != otherTurns.NextOverride
                || !turns.Players.SequenceEqual(otherTurns.Players))) return false;
        return ChaosQueue.SequenceEqual(other.ChaosQueue) && DeferredThresholds.SequenceEqual(other.DeferredThresholds);
    }

    public GameState Clone()
    {
        var c = new GameState(Deck.Clone()) { Pending = Pending, Turns = Turns?.Clone(), Walk = Walk, ChaosQueue = ChaosQueue, DeferredThresholds = DeferredThresholds };
        foreach (var (k, v) in _map) c._map[k] = [.. v];
        foreach (var (k, v) in _counters) c._counters[k] = v;
        c._pool.AddRange(_pool);
        c._persistent.AddRange(_persistent);
        return c;
    }
}
