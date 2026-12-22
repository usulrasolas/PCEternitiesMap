using EternitiesMap.Core.Deck;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Core.Tests.TestSupport;

namespace EternitiesMap.Core.Tests.Deck;

public class PlanarDeckTests
{
    [Theory]
    [InlineData("Draw")]
    [InlineData("PutBottom")]
    [InlineData("PutTop")]
    [InlineData("Shuffle")]
    public void Mutators_AreNotPublic(string name)
    {
        // The UI reads the deck; only the engine may change it.
        Assert.Null(typeof(PlanarDeck).GetMethod(name));
    }

    private static string Names(PlanarDeck d) => string.Join(",", d.Cards.Select(c => c.Name));

    [Fact]
    public void Draw_TakesTop_PutBottom_AppendsLast()
    {
        var deck = new PlanarDeck([TestCards.Plane("a"), TestCards.Plane("b"), TestCards.Plane("c")]);
        var a = deck.Draw();
        Assert.Equal("a", a.Name);
        deck.PutBottom(a);
        Assert.Equal("b,c,a", Names(deck));
    }

    [Fact]
    public void PutTop_MakesCardNextDraw()
    {
        var deck = new PlanarDeck([TestCards.Plane("a"), TestCards.Plane("b")]);
        deck.PutTop(TestCards.Plane("x"));
        Assert.Equal("x", deck.Peek()!.Name);
        Assert.Equal("x", deck.Draw().Name);
        Assert.Equal(2, deck.Count);
    }

    [Fact]
    public void Draw_Empty_Throws()
    {
        var deck = new PlanarDeck([]);
        Assert.Null(deck.Peek());
        Assert.Throws<InvalidOperationException>(() => deck.Draw());
    }

    [Fact]
    public void Shuffle_FisherYates_WithScriptedRandom_ProducesExpectedOrder()
    {
        var deck = new PlanarDeck(new[] { "a", "b", "c", "d" }.Select(n => TestCards.Plane(n)));
        deck.Shuffle(new ScriptedRandom(0, 0, 0));
        Assert.Equal("b,c,d,a", Names(deck));
    }

    [Fact]
    public void Shuffle_IsUniform_ChiSquare()
    {
        var source = new PlanarDeck(new[] { "a", "b", "c" }.Select(n => TestCards.Plane(n)));
        var rng = new SystemRandom(12345);
        var counts = new Dictionary<string, int>();
        const int n = 60_000;
        for (var i = 0; i < n; i++)
        {
            var d = source.Clone();
            d.Shuffle(rng);
            var key = d.Cards[0].Name + d.Cards[1].Name + d.Cards[2].Name;
            counts[key] = counts.GetValueOrDefault(key) + 1;
        }
        Assert.Equal(6, counts.Count);
        var expected = n / 6.0;
        var chi = counts.Values.Sum(o => (o - expected) * (o - expected) / expected);
        Assert.True(chi < 20.5, $"chi-square {chi}");
    }

    [Fact]
    public void Clone_IsIndependent()
    {
        var deck = new PlanarDeck([TestCards.Plane("a"), TestCards.Plane("b")]);
        var clone = deck.Clone();
        clone.Draw();
        clone.PutTop(TestCards.Plane("z"));
        Assert.Equal("a,b", Names(deck));
        Assert.Equal("z,b", Names(clone));
    }

    [Fact]
    public void Cards_IsReadOnlyDetachedSnapshot()
    {
        var deck = new PlanarDeck([TestCards.Plane("a"), TestCards.Plane("b")]);
        var snapshot = deck.Cards;
        var mutable = Assert.IsAssignableFrom<IList<EternitiesMap.Core.Cards.CardDef>>(snapshot);
        Assert.True(mutable.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => mutable.Add(TestCards.Plane("c")));

        deck.Draw();

        Assert.Equal("a,b", string.Join(",", snapshot.Select(c => c.Name)));
        Assert.Equal("b", Names(deck));
    }
}
