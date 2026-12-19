using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Deck;
using EternitiesMap.Core.Engine;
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
        _walk = new WalkEngine(State, settings, random);
    }

    private readonly WalkEngine _walk;

    public ActionResult Start() => _walk.Start();

    /// <summary>Sets Pending = ChoosingWalkTarget.</summary>
    public ActionResult BeginWalk() => _walk.BeginWalk();

    public ActionResult CancelWalk() => _walk.CancelWalk();

    public ActionResult WalkTo(Coord target) => _walk.WalkTo(target);

    /// <summary>Null when <see cref="BeginWalk"/> is allowed.</summary>
    public string? WalkBlockedReason => _walk.WalkBlockedReason;

    public GameState State { get; }
}
