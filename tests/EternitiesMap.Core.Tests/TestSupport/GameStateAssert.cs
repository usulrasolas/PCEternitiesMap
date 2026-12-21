using EternitiesMap.Core.Cards;
using EternitiesMap.Core.State;

namespace EternitiesMap.Core.Tests.TestSupport;

/// <summary>Structural state equality (records holding lists compare by reference, so we describe them as text).</summary>
public static class GameStateAssert
{
    public static void Equal(GameState expected, GameState actual)
    {
        Assert.Equal(Ids(expected.Deck.Cards), Ids(actual.Deck.Cards));
        Assert.Equal(MapText(expected), MapText(actual));
        Assert.Equal(CounterText(expected), CounterText(actual));
        Assert.Equal(Ids(expected.PhenomenonPool), Ids(actual.PhenomenonPool));
        Assert.Equal(Ids(expected.PersistentPhenomena), Ids(actual.PersistentPhenomena));
        Assert.Equal(Describe(expected.Pending), Describe(actual.Pending));
        Assert.Equal(TurnsText(expected), TurnsText(actual));
        Assert.Equal(WalkText(expected), WalkText(actual));
        Assert.Equal(Ids(expected.ChaosQueue), Ids(actual.ChaosQueue));
    }

    private static string Ids(IEnumerable<CardDef> cards) => string.Join(",", cards.Select(c => c.Id));

    private static string MapText(GameState s) =>
        string.Join(";", s.Map.OrderBy(kv => kv.Key.X).ThenBy(kv => kv.Key.Y)
            .Select(kv => $"{kv.Key.X},{kv.Key.Y}=[{Ids(kv.Value)}]"));

    private static string CounterText(GameState s)
    {
        var cards = s.Map.Values.SelectMany(l => l).Concat(s.Deck.Cards).Concat(s.PhenomenonPool)
            .Concat(s.PersistentPhenomena).Concat(PendingCards(s)).DistinctBy(c => c.Id).OrderBy(c => c.Id);
        return string.Join(";", cards.Select(c => $"{c.Id}={s.GetCounters(c)}"));
    }

    private static IEnumerable<CardDef> PendingCards(GameState s)
    {
        var pending = s.Pending switch
        {
            RevealResolve r => r.Cards,
            AcknowledgePhenomenon a => a.Revealed.Prepend(a.Phenomenon),
            PickOne p => p.Options.Append(p.Source),
            ScryTop t => [t.Card, t.Source],
            _ => Enumerable.Empty<CardDef>(),
        };
        var walk = s.Walk is { } w
            ? (w.Phenomenon is null ? [] : new[] { w.Phenomenon }).Concat(w.EarlierPhenomena ?? [])
            : Enumerable.Empty<CardDef>();
        return pending.Concat(walk);
    }

    private static string TurnsText(GameState s) =>
        s.Turns is null ? "off"
        : $"{string.Join(",", s.Turns.Players)}|{s.Turns.Active}|{s.Turns.NextOverride}";

    private static string WalkText(GameState s) =>
        s.Walk is null ? "none" : $"{s.Walk.Target}|{s.Walk.Hellride}|{s.Walk.Phenomenon?.Id}|{s.Walk.DrawsLeft}|{Ids(s.Walk.EarlierPhenomena ?? [])}";

    private static string Describe(Pending? p) => p switch
    {
        null => "none",
        ChoosingWalkTarget w => $"walk[{string.Join(",", w.Targets)}|{string.Join(",", w.HellrideTargets)}]",
        AcknowledgePhenomenon a => $"ack[{a.Phenomenon.Id}|{Ids(a.Revealed)}]",
        PickOne o => $"pick[{o.Source.Id}|{o.Purpose}|{Ids(o.Options)}]",
        RevealResolve r => $"reveal[{r.Source.Id}|{Ids(r.Cards)}]",
        ScryTop t => $"scry[{t.Source.Id}|{t.Card.Id}]",
        _ => p.GetType().Name,
    };
}
