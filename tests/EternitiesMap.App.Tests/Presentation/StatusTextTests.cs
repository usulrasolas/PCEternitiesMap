using EternitiesMap.Core;
using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Geometry;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Core.Settings;
using EternitiesMap.Core.State;
using EternitiesMap.App.Presentation;

namespace EternitiesMap.App.Tests.Presentation;

public class StatusTextTests
{
    private sealed class NoPackSettings : IPackSettings
    {
        public string? Get(string packId, string settingId) => null;
    }

    private static GameState NewState(IReadOnlyList<string>? players)
    {
        var cards = Enumerable.Range(0, 12).Select(i => TestCards.Plane("P" + i)).ToList();
        var game = new Game(cards, new GameSettings(), new SystemRandom(1),
            BehaviourRegistry.CreateDefault(), new NoPackSettings(), players);
        return game.State;
    }

    [Fact]
    public void Idle_TrackerOn_NamesActivePlayer()
    {
        var state = NewState(["Ann", "Bob"]);
        Assert.Null(state.Pending);
        Assert.Equal("Ann's turn — Planeswalk, roll Chaos, or Next turn", StatusText.For(state));
    }

    [Fact]
    public void Idle_TrackerOff()
    {
        var state = NewState(null);
        Assert.Equal("Planeswalk or roll Chaos", StatusText.For(state));
    }

    [Fact]
    public void ChoosingWalkTarget_WithHellride()
    {
        var p = new ChoosingWalkTarget([new Coord(1, 0)], [new Coord(1, 1)]);
        Assert.Equal("Planeswalk: tap a glowing plane (diagonals = hellride)", StatusText.For(p, null));
    }

    [Fact]
    public void ChoosingWalkTarget_NoHellride()
    {
        var p = new ChoosingWalkTarget([new Coord(1, 0)], []);
        Assert.Equal("Planeswalk: tap a glowing plane", StatusText.For(p, "Ann"));
    }

    [Fact]
    public void AcknowledgePhenomenon_Plain()
    {
        var p = new AcknowledgePhenomenon(TestCards.Phen("Storm"), []);
        Assert.Equal("Phenomenon: Storm — resolve it, then tap Continue", StatusText.For(p, null));
    }

    [Fact]
    public void AcknowledgePhenomenon_Merge()
    {
        var p = new AcknowledgePhenomenon(TestCards.Phen("Storm"), [TestCards.Plane("A")]);
        Assert.Equal("Storm: both planes will be active — tap Continue", StatusText.For(p, null));
    }

    [Fact]
    public void PickOne()
    {
        var p = new PickOne(TestCards.Plane("Src"), "Choose a plane", [TestCards.Plane("A")]);
        Assert.Equal("Src: Choose a plane", StatusText.For(p, null));
    }

    [Fact]
    public void RevealResolve_Many()
    {
        var p = new RevealResolve(TestCards.Plane("Src"), [TestCards.Plane("A"), TestCards.Plane("B"), TestCards.Plane("C")]);
        Assert.Equal("Src: resolve all 3 chaos abilities in any order, then tap Done", StatusText.For(p, null));
    }

    [Fact]
    public void RevealResolve_One()
    {
        var p = new RevealResolve(TestCards.Plane("Src"), [TestCards.Plane("A")]);
        Assert.Equal("Src: resolve the revealed plane's chaos ability, then tap Done", StatusText.For(p, null));
    }

    [Fact]
    public void ScryTop()
    {
        var p = new ScryTop(TestCards.Plane("Src"), TestCards.Plane("Top"));
        Assert.Equal("Src: keep Top on top or put it on the bottom?", StatusText.For(p, null));
    }

    [Fact]
    public void EveryPendingType_IsMapped()
    {
        var factories = new Dictionary<Type, Pending>
        {
            [typeof(ChoosingWalkTarget)] = new ChoosingWalkTarget([], []),
            [typeof(AcknowledgePhenomenon)] = new AcknowledgePhenomenon(TestCards.Phen("X"), []),
            [typeof(PickOne)] = new PickOne(TestCards.Plane("S"), "p", []),
            [typeof(RevealResolve)] = new RevealResolve(TestCards.Plane("S"), []),
            [typeof(ScryTop)] = new ScryTop(TestCards.Plane("S"), TestCards.Plane("C")),
        };
        var types = typeof(Pending).Assembly.GetTypes().Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(Pending)));
        foreach (var t in types)
        {
            Assert.True(factories.ContainsKey(t), $"No test factory for Pending type {t.Name}");
            Assert.False(string.IsNullOrWhiteSpace(StatusText.For(factories[t], null)));
        }
    }
}
