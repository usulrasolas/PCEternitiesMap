using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Randomness;

namespace EternitiesMap.Core.Deck;

/// <summary>The planar deck. Read-only outside the engine: only engine code draws, moves or shuffles cards.</summary>
public sealed class PlanarDeck
{
    private readonly List<CardDef> _cards;

    public PlanarDeck(IEnumerable<CardDef> cards) => _cards = [.. cards];

    public int Count => _cards.Count;

    /// <summary>Snapshot of the deck order: index 0 = top. Later deck changes do not affect it.</summary>
    public IReadOnlyList<CardDef> Cards => Array.AsReadOnly(_cards.ToArray());

    public CardDef? Peek() => _cards.Count > 0 ? _cards[0] : null;

    internal CardDef Draw()
    {
        if (_cards.Count == 0) throw new InvalidOperationException("The planar deck is empty.");
        var card = _cards[0];
        _cards.RemoveAt(0);
        return card;
    }

    internal void PutBottom(CardDef card) => _cards.Add(card);

    /// <summary>
    /// Draws until <paramref name="count"/> planes are found, looking at each card at most once;
    /// phenomena met on the way go to the bottom. Returns the planes drawn (possibly fewer).
    /// </summary>
    internal List<CardDef> DrawPlanes(int count)
    {
        var planes = new List<CardDef>();
        for (var looked = _cards.Count; looked > 0 && planes.Count < count; looked--)
        {
            var card = Draw();
            if (card.Kind == CardKind.Plane) planes.Add(card);
            else PutBottom(card);
        }
        return planes;
    }

    internal void PutTop(CardDef card) => _cards.Insert(0, card);

    internal void Shuffle(IRandom random)
    {
        for (var i = _cards.Count - 1; i >= 1; i--)
        {
            var j = random.NextInt(i + 1);
            (_cards[i], _cards[j]) = (_cards[j], _cards[i]);
        }
    }

    internal void RestoreFrom(PlanarDeck other)
    {
        _cards.Clear();
        _cards.AddRange(other._cards);
    }

    public PlanarDeck Clone() => new(_cards);
}
