using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Randomness;

namespace EternitiesMap.Core.Deck;

public sealed class PlanarDeck
{
    private readonly List<CardDef> _cards;

    public PlanarDeck(IEnumerable<CardDef> cards) => _cards = [.. cards];

    public int Count => _cards.Count;

    /// <summary>Index 0 = top.</summary>
    public IReadOnlyList<CardDef> Cards => _cards.AsReadOnly();

    public CardDef? Peek() => _cards.Count > 0 ? _cards[0] : null;

    public CardDef Draw()
    {
        if (_cards.Count == 0) throw new InvalidOperationException("The planar deck is empty.");
        var card = _cards[0];
        _cards.RemoveAt(0);
        return card;
    }

    public void PutBottom(CardDef card) => _cards.Add(card);

    public void PutTop(CardDef card) => _cards.Insert(0, card);

    public void Shuffle(IRandom random)
    {
        for (var i = _cards.Count - 1; i >= 1; i--)
        {
            var j = random.NextInt(i + 1);
            (_cards[i], _cards[j]) = (_cards[j], _cards[i]);
        }
    }

    public PlanarDeck Clone() => new(_cards);
}
