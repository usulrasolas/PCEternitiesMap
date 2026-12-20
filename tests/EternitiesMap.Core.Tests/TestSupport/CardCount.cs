using EternitiesMap.Core.Cards;
using EternitiesMap.Core.State;

namespace EternitiesMap.Core.Tests.TestSupport;

/// <summary>Card conservation: every card is in exactly one zone (deck, map, pool or held out by a Pending/walk).</summary>
public static class CardCount
{
    /// <summary>Every card instance in deck, map, phenomenon pool, the Pending's held-out cards and a held-out walk phenomenon.</summary>
    public static List<CardDef> All(GameState s)
    {
        var all = new List<CardDef>();
        all.AddRange(s.Deck.Cards);
        all.AddRange(s.Map.Values.SelectMany(l => l));
        all.AddRange(s.PhenomenonPool);
        all.AddRange(s.Pending switch
        {
            RevealResolve r => r.Cards,
            AcknowledgePhenomenon a => a.Revealed,
            PickOne o => o.Options,
            _ => [],
        });
        // Official mode holds the encountered phenomenon out of the deck while it resolves.
        if (s.Walk?.Phenomenon is { } ph && !all.Contains(ph)) all.Add(ph);
        return all;
    }

    /// <summary>Asserts the total is <paramref name="expected"/> and no card is in two zones at once.</summary>
    public static void AssertConserved(Game game, int expected)
    {
        var all = All(game.State);
        Assert.Equal(expected, all.Count);
        Assert.Equal(all.Count, all.Distinct().Count());
    }
}
