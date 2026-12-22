using System.Text.Json;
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
    public void BuiltInPacks_PcaSpecialCards_HaveCompleteBehavioursAndSettings()
    {
        var catalog = Catalog.Value;

        var aretopolis = catalog.Find("pca")!.Cards.Single(c => c.Name == "Aretopolis");
        Assert.Equal("scroll", aretopolis.CounterName);
        Assert.Equal(["counterOnEnter", "counterOnUpkeep", "counterOnChaos", "chaosReminder", "thresholdPlaneswalk"],
            aretopolis.Behaviours.Select(b => b.Type));
        AssertBehaviour(aretopolis, "counterOnEnter",
            ("amount", "1"), ("message", "{player} gains {counters} life ({card})"));
        AssertBehaviour(aretopolis, "counterOnUpkeep",
            ("amount", "1"), ("message", "{player} gains {counters} life ({card})"));
        AssertBehaviour(aretopolis, "counterOnChaos", ("amount", "1"));
        AssertBehaviour(aretopolis, "chaosReminder",
            ("message", "Draw a card for each {counterName} counter on {card} ({counters})"));
        AssertBehaviour(aretopolis, "thresholdPlaneswalk",
            ("count", "setting:aretopolisMax"), ("resetAfter", "setting:aretopolisReset"));

        var naar = catalog.Find("pca")!.Cards.Single(c => c.Name == "Naar Isle");
        Assert.Equal("flame", naar.CounterName);
        Assert.Equal(["counterOnUpkeep", "onLeaveReset"], naar.Behaviours.Select(b => b.Type));
        AssertBehaviour(naar, "counterOnUpkeep",
            ("amount", "1"), ("message", "{card} deals {counters} damage to {player}"));
        AssertBehaviour(naar, "onLeaveReset", ("enabled", "setting:naarReset"));

        var keralia = catalog.Find("pca")!.Cards.Single(c => c.Name == "Mount Keralia");
        Assert.Equal("pressure", keralia.CounterName);
        AssertBehaviour(keralia, "onLeaveReminder",
            ("message", "{card} deals {counters} damage to each creature and each planeswalker"));

        var kilnspire = catalog.Find("pca")!.Cards.Single(c => c.Name == "Kilnspire District");
        Assert.Equal("charge", kilnspire.CounterName);
        Assert.Equal(["counterOnEnter"], kilnspire.Behaviours.Select(b => b.Type));
        AssertBehaviour(kilnspire, "counterOnEnter", ("amount", "1"));

        AssertBehaviour(catalog.Find("pca")!.Cards.Single(c => c.Name == "Pools of Becoming"),
            "chaosRevealResolve", ("count", "3"));
        AssertBehaviour(catalog.Find("pca")!.Cards.Single(c => c.Name == "Stairs to Infinity"),
            "chaosScryTop", ("count", "1"));
        AssertBehaviour(catalog.Find("pca")!.Cards.Single(c => c.Name == "Interplanar Tunnel"),
            "phenomenonPickToTop", ("reveal", "5"));
        AssertBehaviour(catalog.Find("pca")!.Cards.Single(c => c.Name == "Spatial Merging"),
            "phenomenonMergePlanes");
        AssertBehaviour(catalog.Find("moc")!.Cards.Single(c => c.Name == "The Fertile Lands of Saulvinia"),
            "chaosRevealResolve", ("count", "1"));
        AssertBehaviour(catalog.Find("geekchase")!.Cards.Single(c => c.Name == "The Holodeck"),
            "chaosPlaneswalkThenChaos",
            ("message", "Planeswalk, then treat any planar die result as chaos and resolve the new plane's chaos ability"));

        var settings = catalog.Find("pca")!.Manifest.Settings.ToDictionary(s => s.Id);
        Assert.Equal(PackSettingType.Int, settings["aretopolisMax"].Type);
        Assert.Equal("10", settings["aretopolisMax"].Default);
        Assert.Equal(1, settings["aretopolisMax"].Min);
        Assert.Equal(99, settings["aretopolisMax"].Max);
        Assert.Equal(PackSettingType.Bool, settings["aretopolisReset"].Type);
        Assert.Equal("true", settings["aretopolisReset"].Default);
        Assert.Equal(PackSettingType.Bool, settings["naarReset"].Type);
        Assert.Equal("false", settings["naarReset"].Default);
    }

    [Fact]
    public void BuiltInPacks_PersistentPhenomena_AreExactlyTheReviewedCards()
    {
        var persistent = Catalog.Value.Packs
            .SelectMany(e => e.Pack.Cards)
            .Where(c => c.Behaviours.Any(b => b.Type == "persistUntilPlaneswalk"))
            .Select(c => c.Id)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal([
            "ixalan:blessing-of-the-shapers", "ixalan:bloodfast", "ixalan:savage-instinct",
            "pc2017:planar-flooding", "pc2017:titan-s-landing", "pc2019:spatial-twining",
            "pca:chaotic-aether",
        ], persistent);
        Assert.All(Catalog.Value.Packs.SelectMany(e => e.Pack.Cards)
            .Where(c => persistent.Contains(c.Id)),
            c => Assert.Equal(["persistUntilPlaneswalk"], c.Behaviours.Select(b => b.Type)));
    }

    [Fact]
    public void BuiltInPacks_Pc2019CardGateOptions_MatchReviewedData()
    {
        var pc2019 = Catalog.Value.Find("pc2019")!;
        var gated = pc2019.RequiredOptionByCardId.OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => (kv.Key, kv.Value)).ToList();

        Assert.Equal([
            ("direct-order", "commanderCards"),
            ("ixalan-the-binding-isle", "ixalanGame"),
            ("skylight-tower", "commanderCards"),
            ("steamflogger-workshop", "contraption"),
            ("throne-room-of-paliano", "monarch"),
        ], gated);
    }

    private static void AssertBehaviour(CardDef card, string type, params (string Key, string Value)[] expected)
    {
        var behaviour = Assert.Single(card.Behaviours, b => b.Type == type);
        Assert.Equal(
            expected.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => (x.Key, x.Value)),
            behaviour.Params.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => (kv.Key, kv.Value)));
    }

    [Fact]
    public void BuiltInPacks_UnsupportedCards_AreExcluded_AndImagesResolve()
    {
        var pc2019 = Catalog.Value.Find("pc2019")!;
        Assert.DoesNotContain(pc2019.Cards, c => c.Name == "Glacial Prison");
        Assert.All(Catalog.Value.Packs.SelectMany(e => e.Pack.Cards), c => Assert.False(string.IsNullOrEmpty(c.ImagePath)));
    }

    [Fact]
    public void BuiltInPacks_UnsupportedCards_AreExactlyTheReviewedSeven()
    {
        var expected = new (int Number, string Pack, string Id, string Name)[]
        {
            (149, "pc2019", "glacial-prison", "Glacial Prison"),
            (164, "pc2019", "past-blast", "Past Blast!"),
            (166, "pc2019", "salivation-chamber", "Salivation Chamber"),
            (167, "pc2019", "digestion-chamber", "Digestion Chamber"),
            (168, "pc2019", "eradication-chamber", "Eradication Chamber"),
            (183, "pc2019", "your-god-pharaoh-has-returned", "Your God-Pharaoh Has Returned"),
            (267, "moc", "norn-s-seedcore", "Norn's Seedcore"),
        };
        using var doc = JsonDocument.Parse(File.ReadAllText(RepoPaths.DataFile));
        var actual = doc.RootElement.GetProperty("cards").EnumerateArray()
            .Where(c => c.TryGetProperty("status", out var s) && s.ValueKind == JsonValueKind.String && s.GetString() == "unsupported")
            .Select(c => (
                Number: c.GetProperty("n").GetInt32(),
                Pack: c.GetProperty("pack").GetString()!,
                Id: c.GetProperty("id").GetString()!,
                Name: c.GetProperty("name").GetString()!))
            .OrderBy(x => x.Number)
            .ToList();
        Assert.Equal(expected, actual);

        foreach (var (_, packId, id, name) in expected)
        {
            var pack = Catalog.Value.Find(packId);
            Assert.NotNull(pack);
            Assert.DoesNotContain(pack.Cards, c => c.Id == packId + ":" + id || c.Name == name);
        }
        Assert.Equal(271, Catalog.Value.Packs.Sum(e => e.Pack.Cards.Count));
    }

    [Fact]
    public void BuiltInPacks_SettingReferences_LabelsAndCounterNames_AreValid()
    {
        static PackSettingType? ExpectedSettingType(string behaviour, string parameter) => (behaviour, parameter) switch
        {
            ("thresholdPlaneswalk", "count") => PackSettingType.Int,
            ("thresholdPlaneswalk", "resetAfter") => PackSettingType.Bool,
            ("onLeaveReset", "enabled") => PackSettingType.Bool,
            ("onLeaveReminder", "onlyIfCounters") => PackSettingType.Bool,
            ("onLeaveReminder", "resetAfter") => PackSettingType.Bool,
            _ => null,
        };

        foreach (var entry in Catalog.Value.Packs)
        {
            var pack = entry.Pack;
            var declared = pack.Manifest.Settings.ToDictionary(s => s.Id, StringComparer.Ordinal);
            Assert.All(pack.Manifest.Options, o => Assert.False(string.IsNullOrWhiteSpace(o.Label)));
            Assert.All(pack.Manifest.Settings, s => Assert.False(string.IsNullOrWhiteSpace(s.Label)));
            foreach (var card in pack.Cards)
            {
                Assert.True(card.CounterName is null || !string.IsNullOrWhiteSpace(card.CounterName));
                foreach (var behaviour in card.Behaviours)
                foreach (var (parameter, value) in behaviour.Params)
                {
                    if (ExpectedSettingType(behaviour.Type, parameter) is not { } expected
                        || !value.StartsWith("setting:", StringComparison.Ordinal))
                        continue;
                    var settingId = value["setting:".Length..];
                    Assert.True(declared.TryGetValue(settingId, out var setting), $"{card.Id}: undeclared setting {settingId}");
                    Assert.Equal(expected, setting!.Type);
                }
            }
        }
    }
}
