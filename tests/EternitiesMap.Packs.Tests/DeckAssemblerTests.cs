using EternitiesMap.Core;
using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Packs.Loading;
using EternitiesMap.Packs.Settings;
using EternitiesMap.Packs.Tests.TestSupport;

namespace EternitiesMap.Packs.Tests;

public class DeckAssemblerTests
{
    private const string Empty = "No cards are enabled — turn on at least one card set";
    private const string NoPlanes = "No planes are enabled — turn on at least one card set with planes";

    private static PackCatalog Catalog()
    {
        var on = """
            { "formatVersion": 1, "id": "p1", "name": "P1", "defaultEnabled": true,
              "options": [ { "id": "opt", "label": "Opt", "default": false } ],
              "cards": [
                { "id": "a", "name": "A", "kind": "plane", "image": "a.jpg" },
                { "id": "b", "name": "B", "kind": "plane", "image": "a.jpg", "requiresOption": "opt" },
                { "id": "c", "name": "C", "kind": "phenomenon", "image": "a.jpg" } ] }
            """;
        var off = """
            { "formatVersion": 1, "id": "p2", "name": "P2",
              "cards": [ { "id": "d", "name": "D", "kind": "plane", "image": "a.jpg" } ] }
            """;
        var src = new InMemoryPackSource("built-in").Add("p1", on, "a.jpg").Add("p2", off, "a.jpg");
        return PackCatalog.Load(src, new InMemoryPackSource("user"), BehaviourRegistry.CreateDefault());
    }

    private static ResolvedPackSettings Resolve(PackCatalog c, UserSettings? s = null) => new(c, s ?? new UserSettings());

    [Fact]
    public void Assemble_DefaultEnabledPacks_Only()
    {
        var c = Catalog();
        var deck = DeckAssembler.Assemble(c, Resolve(c));
        Assert.Null(deck.Reason);
        Assert.Equal(["p1:a", "p1:c"], deck.Cards.Select(x => x.Id));
    }

    [Fact]
    public void Assemble_OptionOff_DropsCard()
    {
        var c = Catalog();
        var deck = DeckAssembler.Assemble(c, Resolve(c));
        Assert.DoesNotContain(deck.Cards, x => x.Id == "p1:b");
    }

    [Fact]
    public void Assemble_OptionOn_IncludesCard()
    {
        var c = Catalog();
        var s = new UserSettings { Options = new Dictionary<string, bool> { ["p1/opt"] = true } };
        var deck = DeckAssembler.Assemble(c, Resolve(c, s));
        Assert.Equal(["p1:a", "p1:b", "p1:c"], deck.Cards.Select(x => x.Id));
    }

    [Fact]
    public void Assemble_NothingEnabled_ReturnsReason()
    {
        var c = Catalog();
        var s = new UserSettings { PackEnabled = new Dictionary<string, bool> { ["p1"] = false } };
        var deck = DeckAssembler.Assemble(c, Resolve(c, s));
        Assert.Empty(deck.Cards);
        Assert.Equal(Empty, deck.Reason);
    }

    [Fact]
    public void Assemble_EveryEnabledCardFiltered_ReturnsReason()
    {
        var json = """
            { "formatVersion": 1, "id": "p1", "name": "P1", "defaultEnabled": true,
              "options": [ { "id": "opt", "label": "Opt", "default": false } ],
              "cards": [ { "id": "b", "name": "B", "kind": "plane", "image": "a.jpg", "requiresOption": "opt" } ] }
            """;
        var c = PackCatalog.Load(new InMemoryPackSource("built-in").Add("p1", json, "a.jpg"),
            new InMemoryPackSource("user"), BehaviourRegistry.CreateDefault());
        var deck = DeckAssembler.Assemble(c, Resolve(c));
        Assert.Empty(deck.Cards);
        Assert.Equal(Empty, deck.Reason);
    }

    [Fact]
    public void Assemble_OnlyPhenomenaEnabled_ReturnsNoPlanesReason()
    {
        var json = """
            { "formatVersion": 1, "id": "p1", "name": "P1", "defaultEnabled": true,
              "cards": [ { "id": "c", "name": "C", "kind": "phenomenon", "image": "a.jpg" } ] }
            """;
        var c = PackCatalog.Load(new InMemoryPackSource("built-in").Add("p1", json, "a.jpg"),
            new InMemoryPackSource("user"), BehaviourRegistry.CreateDefault());
        var deck = DeckAssembler.Assemble(c, Resolve(c));
        Assert.Empty(deck.Cards);
        Assert.Equal(NoPlanes, deck.Reason);
    }

    [Fact]
    public void Assemble_BuiltInsWithOnlyPhenomenaMe_ReturnsNoPlanesReason()
    {
        var c = PackCatalog.Load(
            new FolderPackSource(RepoPaths.BuiltInPacks, "built-in"),
            new FolderPackSource(Path.Combine(Path.GetTempPath(), "em-no-user-packs-" + Guid.NewGuid().ToString("N")), "user"),
            BehaviourRegistry.CreateDefault());
        var enabled = c.Packs.ToDictionary(p => p.Pack.Manifest.Id, p => p.Pack.Manifest.Id == "phenomena-me");
        var settings = Resolve(c, new UserSettings { PackEnabled = enabled });
        var deck = DeckAssembler.Assemble(c, settings);
        Assert.Empty(deck.Cards);
        Assert.Equal(NoPlanes, deck.Reason);
    }

    [Fact]
    public void Assemble_ResultStartsAGame()
    {
        var c = Catalog();
        var settings = Resolve(c);
        var deck = DeckAssembler.Assemble(c, settings);
        var game = new Game(deck.Cards, new GameSettings(), new SystemRandom(1),
            BehaviourRegistry.CreateDefault(), settings);
        Assert.True(game.Start().Ok);
    }
    [Fact]
    public void EnabledCards_IncludePhenomenaOff_DropsOnlyThatPacksPhenomena()
    {
        var c = Catalog();
        var off = new UserSettings { Options = new Dictionary<string, bool> { ["p1/includePhenomena"] = false } };
        Assert.Equal(["p1:a"], DeckAssembler.EnabledCards(c, Resolve(c, off)).Select(x => x.Id));

        var backOn = new UserSettings { Options = new Dictionary<string, bool> { ["p1/includePhenomena"] = true } };
        Assert.Equal(["p1:a", "p1:c"], DeckAssembler.EnabledCards(c, Resolve(c, backOn)).Select(x => x.Id));
    }

    [Fact]
    public void Assemble_IncludePlanesOff_DropsOnlyThatPacksPlanes()
    {
        var c = Catalog();
        var s = new UserSettings
        {
            PackEnabled = new Dictionary<string, bool> { ["p2"] = true },
            Options = new Dictionary<string, bool> { ["p1/includePlanes"] = false },
        };
        var deck = DeckAssembler.Assemble(c, Resolve(c, s));
        Assert.Null(deck.Reason);
        Assert.Equal(["p1:c", "p2:d"], deck.Cards.Select(x => x.Id));

        s = s with { Options = new Dictionary<string, bool> { ["p1/includePlanes"] = true } };
        Assert.Equal(["p1:a", "p1:c", "p2:d"], DeckAssembler.Assemble(c, Resolve(c, s)).Cards.Select(x => x.Id));
    }

    [Fact]
    public void Assemble_AllPlanesExcluded_ReturnsNoPlanesReason()
    {
        var c = Catalog();
        var s = new UserSettings
        {
            PackEnabled = new Dictionary<string, bool> { ["p2"] = true },
            Options = new Dictionary<string, bool> { ["p1/includePlanes"] = false, ["p2/includePlanes"] = false },
        };
        var deck = DeckAssembler.Assemble(c, Resolve(c, s));
        Assert.Empty(deck.Cards);
        Assert.Equal(NoPlanes, deck.Reason);
        Assert.Equal(["p1:c"], DeckAssembler.EnabledCards(c, Resolve(c, s)).Select(x => x.Id));
    }

    [Fact]
    public void Assemble_AllKindsExcluded_ReturnsNothingEnabledReason()
    {
        var c = Catalog();
        var s = new UserSettings
        {
            Options = new Dictionary<string, bool> { ["p1/includePlanes"] = false, ["p1/includePhenomena"] = false },
        };
        var resolved = Resolve(c, s);
        Assert.Empty(DeckAssembler.EnabledCards(c, resolved));
        var deck = DeckAssembler.Assemble(c, resolved);
        Assert.Empty(deck.Cards);
        Assert.Equal(Empty, deck.Reason);
    }

    [Fact]
    public void EnabledCards_SameFilterAsAssemble_EvenWithoutPlanes()
    {
        var c = Catalog();
        var s = new UserSettings { Options = new Dictionary<string, bool> { ["p1/opt"] = true } };
        Assert.Equal(["p1:a", "p1:b", "p1:c"], DeckAssembler.EnabledCards(c, Resolve(c, s)).Select(x => x.Id));
        Assert.Equal(["p1:a", "p1:c"], DeckAssembler.EnabledCards(c, Resolve(c)).Select(x => x.Id));

        var phenomenaOnly = new UserSettings { PackEnabled = new Dictionary<string, bool> { ["p1"] = true } };
        var json = """
            { "formatVersion": 1, "id": "p1", "name": "P1", "defaultEnabled": true,
              "cards": [ { "id": "c", "name": "C", "kind": "phenomenon", "image": "a.jpg" } ] }
            """;
        var only = PackCatalog.Load(new InMemoryPackSource("built-in").Add("p1", json, "a.jpg"),
            new InMemoryPackSource("user"), BehaviourRegistry.CreateDefault());
        Assert.Equal(["p1:c"], DeckAssembler.EnabledCards(only, Resolve(only, phenomenaOnly)).Select(x => x.Id));
    }
}
