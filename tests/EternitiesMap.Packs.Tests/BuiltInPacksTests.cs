using EternitiesMap.Core;
using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Packs.Loading;
using EternitiesMap.Packs.Manifest;
using EternitiesMap.Packs.Settings;
using EternitiesMap.Packs.Tests.TestSupport;

namespace EternitiesMap.Packs.Tests;

public class BuiltInPacksTests
{
    private static readonly Lazy<PackCatalog> Catalog = new(() => PackCatalog.Load(
        new FolderPackSource(RepoPaths.BuiltInPacks, "built-in"),
        new FolderPackSource(Path.Combine(Path.GetTempPath(), "em-no-user-packs-" + Guid.NewGuid().ToString("N")), "user"),
        BehaviourRegistry.CreateDefault()));

    // pack id → (1.x number range size, unsupported cards in it)
    public static TheoryData<string, int, int> Expected => new()
    {
        { "pca", 86, 0 }, { "moc", 25, 1 }, { "amonkhet-me", 5, 0 }, { "fiora-me", 5, 0 },
        { "ixalan", 14, 0 }, { "geekchase", 30, 0 }, { "pc2019", 43, 6 }, { "pc2017", 40, 0 },
        { "ixalan-me", 4, 0 }, { "kaladesh-me", 5, 0 }, { "extras-me", 7, 0 }, { "phenomena-me", 4, 0 },
        { "tarkir-me", 5, 0 }, { "theros-me", 5, 0 },
    };

    [Fact]
    public void BuiltInPacks_LoadWithoutFailuresOrWarnings()
    {
        var catalog = Catalog.Value;
        Assert.Empty(catalog.Failures);
        Assert.Equal(14, catalog.Packs.Count);
        Assert.All(catalog.Packs, e => Assert.Empty(e.Pack.Warnings));
    }

    [Theory]
    [MemberData(nameof(Expected))]
    public void BuiltInPacks_CardCounts_MatchRangesMinusUnsupported(string packId, int range, int unsupported)
    {
        var pack = Catalog.Value.Find(packId);
        Assert.NotNull(pack);
        Assert.Equal(range - unsupported, pack.Cards.Count);
    }

    [Fact]
    public void BuiltInPacks_DefaultEnabled_OnlyPcaAndMoc()
    {
        var catalog = Catalog.Value;
        var enabled = catalog.Packs.Where(e => e.Pack.Manifest.DefaultEnabled).Select(e => e.Pack.Manifest.Id).Order();
        Assert.Equal(["moc", "pca"], enabled);
    }

    [Fact]
    public void BuiltInPacks_EveryPack_HasKindOptionsDefaultOn()
    {
        foreach (var entry in Catalog.Value.Packs)
        {
            var id = entry.Pack.Manifest.Id;
            var options = entry.Pack.Manifest.Options;
            var planes = Assert.Single(options, o => o.Id == StandardPackOptions.IncludePlanesId);
            Assert.Equal("Include planes", planes.Label);
            Assert.True(planes.Default, $"{id}: Include planes should default on");
            var phenomena = Assert.Single(options, o => o.Id == StandardPackOptions.IncludePhenomenaId);
            Assert.Equal("Include phenomena", phenomena.Label);
            Assert.True(phenomena.Default, $"{id}: Include phenomena should default on");
        }
    }

    [Fact]
    public void BuiltInPacks_KindOptions_FilterMixedPackAndReportNoPlanes()
    {
        var catalog = Catalog.Value;
        var onlyPc2017 = catalog.Packs.ToDictionary(e => e.Pack.Manifest.Id, e => e.Pack.Manifest.Id == "pc2017");
        var settings = new ResolvedPackSettings(catalog, new UserSettings
        {
            PackEnabled = onlyPc2017,
            Options = new Dictionary<string, bool> { ["pc2017/includePlanes"] = false },
        });
        var cards = DeckAssembler.EnabledCards(catalog, settings);
        Assert.NotEmpty(cards);
        Assert.All(cards, c => Assert.Equal(CardKind.Phenomenon, c.Kind));
        var deck = DeckAssembler.Assemble(catalog, settings);
        Assert.Empty(deck.Cards);
        Assert.Equal("No planes are enabled — turn on at least one card set with planes", deck.Reason);

        var phenomenaOff = new ResolvedPackSettings(catalog, new UserSettings
        {
            PackEnabled = onlyPc2017,
            Options = new Dictionary<string, bool> { ["pc2017/includePhenomena"] = false },
        });
        var planesOnly = DeckAssembler.EnabledCards(catalog, phenomenaOff);
        Assert.NotEmpty(planesOnly);
        Assert.All(planesOnly, c => Assert.Equal(CardKind.Plane, c.Kind));
    }

    [Fact]
    public void BuiltInPacks_DefaultDeck_StartsGame()
    {
        var catalog = Catalog.Value;
        var settings = new ResolvedPackSettings(catalog, new UserSettings());
        var deck = DeckAssembler.Assemble(catalog, settings);

        Assert.Null(deck.Reason);
        Assert.Equal(86 + 24, deck.Cards.Count);
        Assert.All(deck.Cards, c => Assert.True(c.PackId is "pca" or "moc"));
        var game = new Game(deck.Cards, new GameSettings(), new SystemRandom(7),
            BehaviourRegistry.CreateDefault(), settings);
        Assert.True(game.Start().Ok);
    }

    [Theory]
    [InlineData("pca", "Aretopolis", "thresholdPlaneswalk", null, null)]
    [InlineData("pca", "Pools of Becoming", "chaosRevealResolve", "count", "3")]
    [InlineData("pca", "Stairs to Infinity", "chaosScryTop", null, null)]
    [InlineData("pca", "Interplanar Tunnel", "phenomenonPickToTop", null, null)]
    [InlineData("pca", "Spatial Merging", "phenomenonMergePlanes", null, null)]
    [InlineData("pca", "Mount Keralia", "onLeaveReminder", null, null)]
    [InlineData("geekchase", "The Holodeck", "chaosPlaneswalkThenChaos", null, null)]
    [InlineData("moc", "The Fertile Lands of Saulvinia", "chaosRevealResolve", "count", "1")]
    public void BuiltInPacks_SpecialCardsHaveBehaviours(string packId, string name, string type, string? param, string? value)
    {
        var card = Catalog.Value.Find(packId)!.Cards.Single(c => c.Name == name);
        var behaviour = Assert.Single(card.Behaviours, b => b.Type == type);
        if (param is not null) Assert.Equal(value, behaviour.Params[param]);
    }

    [Fact]
    public void BuiltInPacks_Pc2019Options_AreTopLevelAndOffWhilePackOff()
    {
        var catalog = Catalog.Value;
        var pc2019 = catalog.Find("pc2019")!;
        Assert.Equal(["ixalanGame", "monarch", "contraption", "commanderCards", "includePlanes", "includePhenomena"],
            pc2019.Manifest.Options.Select(o => o.Id));
        Assert.All(pc2019.Manifest.Options, o => Assert.Null(o.Parent));
        var saved = new UserSettings
        {
            Options = pc2019.Manifest.Options.ToDictionary(o => "pc2019/" + o.Id, _ => true),
        };
        var settings = new ResolvedPackSettings(catalog, saved);
        Assert.False(settings.IsPackEnabled("pc2019"));
        Assert.All(pc2019.Manifest.Options, o => Assert.False(settings.IsOptionOn("pc2019", o.Id)));
        var deck = DeckAssembler.EnabledCards(catalog, settings);
        Assert.DoesNotContain(deck, c => c.PackId == "pc2019");
    }

    [Fact]
    public void BuiltInPacks_UnsupportedCards_AreExcluded_AndImagesResolve()
    {
        var pc2019 = Catalog.Value.Find("pc2019")!;
        Assert.DoesNotContain(pc2019.Cards, c => c.Name == "Glacial Prison");
        Assert.All(Catalog.Value.Packs.SelectMany(e => e.Pack.Cards), c => Assert.False(string.IsNullOrEmpty(c.ImagePath)));
    }
}
