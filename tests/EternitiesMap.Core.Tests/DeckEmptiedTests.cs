using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Geometry;

using EternitiesMap.Core.Tests.TestSupport;

namespace EternitiesMap.Core.Tests;

/// <summary>The engine says once, in the action that does it, when the last card leaves the planar deck.</summary>
public class DeckEmptiedTests
{
    private static Game Create(int planes, bool cull) =>
        GameFactory.Create(Enumerable.Range(1, planes).Select(i => TestSupport.TestCards.Plane($"p{i}")).ToList(),
            new GameSettings { CullDistantPlanes = cull }, new Randomness.SystemRandom(1));

    [Fact]
    public void Start_ThatUsesTheLastCard_ReportsDeckEmptied()
    {
        var r = Create(5, cull: false).Start();
        Assert.Single(r.Events.OfType<DeckEmptied>());
    }

    [Fact]
    public void Start_WithCardsLeft_DoesNotReport()
    {
        Assert.Empty(Create(10, cull: false).Start().Events.OfType<DeckEmptied>());
    }

    [Fact]
    public void PersistentMap_ReportsOnce_InTheWalkThatDrawsTheLastCard()
    {
        // Start uses 5 cards; walking east reveals 3 new neighbours per step: 8 → 5 → 2 → 0.
        // Step 4 walks back west: the plane just left is always still there on a persistent map.
        var game = Create(13, cull: false);
        Assert.Empty(game.Start().Events.OfType<DeckEmptied>());
        var reports = new List<int>();
        for (var step = 1; step <= 4; step++)
        {
            Assert.True(game.BeginWalk().Ok);
            var r = game.WalkTo(new Coord(step < 4 ? 1 : -1, 0));
            Assert.True(r.Ok, r.Reason);
            if (r.Events.OfType<DeckEmptied>().Any()) reports.Add(step);
            if (step < 3) Assert.True(game.State.Deck.Count > 0);
        }
        Assert.Equal(0, game.State.Deck.Count);
        Assert.Equal([3], reports); // once, in the walk that emptied it; not again while it stays empty
    }

    [Fact]
    public void Culling_KeepsTheDeckFilled_NoReport()
    {
        var game = Create(13, cull: true);
        game.Start();
        for (var step = 0; step < 10; step++)
        {
            game.BeginWalk();
            Assert.Empty(game.WalkTo(new Coord(1, 0)).Events.OfType<DeckEmptied>());
        }
    }
}
