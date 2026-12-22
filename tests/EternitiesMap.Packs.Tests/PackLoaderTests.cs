using System.Text.Json;
using EternitiesMap.Core;
using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Core.Settings;
using EternitiesMap.Packs.Loading;
using EternitiesMap.Packs.Manifest;
using EternitiesMap.Packs.Settings;
using EternitiesMap.Packs.Tests.TestSupport;

namespace EternitiesMap.Packs.Tests;

public class PackLoaderTests
{
    private static readonly BehaviourRegistry Registry = BehaviourRegistry.CreateDefault();

    private static string Pack(string cards, string extra = "") =>
        "{ \"formatVersion\": 1, \"id\": \"p\", \"name\": \"P\"" + extra + ", \"cards\": [" + cards + "] }";

    private static string Card(string id, string extra = "", string kind = "plane", string image = "\"image\": \"a.jpg\"") =>
        "{ \"id\": \"" + id + "\", \"name\": \"N " + id + "\", \"kind\": \"" + kind + "\"" + (image == "" ? "" : ", " + image) + extra + " }";

    private static LoadedPack LoadOne(string json, params string[] files)
    {
        var (packs, failures) = PackLoader.LoadAll(new InMemoryPackSource().Add("f", json, files), Registry);
        Assert.Empty(failures);
        return Assert.Single(packs);
    }

    private static void AssertSkipped(string cardJson, string warning, string extraManifest = "")
    {
        var p = LoadOne(Pack(cardJson, extraManifest), "a.jpg");
        Assert.Empty(p.Cards);
        Assert.Contains(warning, p.Warnings);
    }

    [Fact]
    public void Load_ValidPack_BuildsCardDefs()
    {
        var json = Pack("""
            { "id": "x", "name": "X", "kind": "phenomenon", "image": "img/x.jpg", "scryfallId": "0000aaaa-0000-4000-8000-000000000001", "counterName": "scroll",
              "behaviours": [ { "type": "chaosReminder", "message": "hi" } ] }
            """);
        var p = LoadOne(json, "img/x.jpg");
        var c = Assert.Single(p.Cards);
        Assert.Equal("p:x", c.Id);
        Assert.Equal("X", c.Name);
        Assert.Equal(CardKind.Phenomenon, c.Kind);
        Assert.Equal("scroll", c.CounterName);
        Assert.Equal("img/x.jpg", c.ImagePath);
        Assert.Equal("0000aaaa-0000-4000-8000-000000000001", c.ScryfallId);
        var b = Assert.Single(c.Behaviours);
        Assert.Equal("chaosReminder", b.Type);
        Assert.Equal("hi", b.Params["message"]);
        Assert.Empty(p.Warnings);
        Assert.Equal("user", p.SourceName);
        Assert.Equal("f", p.Folder);
    }

    [Fact]
    public void Load_ScryfallIdOnly_IsValid()
    {
        var p = LoadOne(Pack(Card("x", ", \"scryfallId\": \"0000aaaa-0000-4000-8000-000000000001\"", image: "")));
        Assert.Single(p.Cards);
        Assert.Empty(p.Warnings);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData(" ")]
    [InlineData("b6e4-not-a-guid")]
    public void Card_InvalidScryfallId_WithImage_LoadsWithoutIt_AndWarns(string id)
    {
        var p = LoadOne(Pack(Card("x", ", \"scryfallId\": \"" + id + "\"")), "a.jpg");
        var c = Assert.Single(p.Cards);
        Assert.Null(c.ScryfallId);
        Assert.Equal("a.jpg", c.ImagePath);
        Assert.Equal("p/x: scryfallId is not a valid Scryfall id", Assert.Single(p.Warnings));
    }

    [Fact]
    public void Card_InvalidScryfallId_NoImage_Skipped()
    {
        var p = LoadOne(Pack(Card("x", ", \"scryfallId\": \"abc\"", image: "")));
        Assert.Empty(p.Cards);
        Assert.Equal(["p/x: scryfallId is not a valid Scryfall id", "p/x: needs an image or a scryfallId"], p.Warnings);
    }

    [Fact]
    public void Card_EmptyScryfallId_WithImage_LoadsWithoutIt_NoWarning()
    {
        var p = LoadOne(Pack(Card("x", ", \"scryfallId\": \"\"")), "a.jpg");
        var c = Assert.Single(p.Cards);
        Assert.Null(c.ScryfallId);
        Assert.Equal("a.jpg", c.ImagePath);
        Assert.Empty(p.Warnings);
    }

    [Fact]
    public void Card_EmptyScryfallId_NoImage_SkippedNeedsImageOrScryfallId()
    {
        var p = LoadOne(Pack(Card("x", ", \"scryfallId\": \"\"", image: "")), "a.jpg");
        Assert.Empty(p.Cards);
        Assert.Equal("p/x: needs an image or a scryfallId", Assert.Single(p.Warnings));
    }

    [Fact]
    public void Card_BadId_Skipped() =>
        AssertSkipped(Card("Bad Id"), "p/Bad Id: card id may only use lowercase letters, digits and dashes");

    [Fact]
    public void Card_IdWithTrailingNewline_Skipped()
    {
        var p = LoadOne(Pack("{ \"id\": \"x\\n\", \"name\": \"N\", \"kind\": \"plane\", \"image\": \"a.jpg\" }"), "a.jpg");
        Assert.Empty(p.Cards);
        Assert.Contains("card id may only use lowercase letters, digits and dashes", Assert.Single(p.Warnings));
    }

    [Fact]
    public void Card_MissingId_Skipped()
    {
        var p = LoadOne(Pack("{ \"name\": \"N\", \"kind\": \"plane\", \"image\": \"a.jpg\" }"), "a.jpg");
        Assert.Empty(p.Cards);
        Assert.Contains("p/(card #0): missing id", p.Warnings);
    }

    [Fact]
    public void Card_MissingName_Skipped() =>
        AssertSkipped("{ \"id\": \"x\", \"kind\": \"plane\", \"image\": \"a.jpg\" }", "p/x: missing name");

    [Fact]
    public void Card_DuplicateId_SecondSkipped()
    {
        var p = LoadOne(Pack(Card("x") + "," + Card("x")), "a.jpg");
        Assert.Single(p.Cards);
        Assert.Contains("p/x: duplicate card id", p.Warnings);
    }

    [Theory]
    [InlineData("Plane")]
    [InlineData("")]
    [InlineData("scheme")]
    public void Card_BadKind_Skipped(string kind) =>
        AssertSkipped(Card("x", kind: kind), "p/x: kind must be \"plane\" or \"phenomenon\"");

    [Fact]
    public void Card_NoImageNoScryfall_Skipped() =>
        AssertSkipped(Card("x", image: ""), "p/x: needs an image or a scryfallId");

    [Theory]
    [InlineData("\"thresholdPlaneswalk\", \"count\": \"ten\"", "Behaviour \"thresholdPlaneswalk\": \"count\" must be a whole number")]
    [InlineData("\"thresholdPlaneswalk\", \"count\": 2, \"resetAfter\": \"maybe\"", "Behaviour \"thresholdPlaneswalk\": \"resetAfter\" must be true or false")]
    [InlineData("\"onLeaveReset\", \"enabled\": \"yes\"", "Behaviour \"onLeaveReset\": \"enabled\" must be true or false")]
    public void Behaviour_BadLiteralParameter_SkippedWithWarning(string behaviour, string error) =>
        AssertSkipped(Card("x", ", \"behaviours\": [ { \"type\": " + behaviour + " } ]"), "p/x: " + error);

    [Theory]
    [InlineData("a\\u0000b.jpg")]
    [InlineData("a\\u0001b.jpg")]
    public void Card_ImagePathWithControlCharacter_SkippedWithoutThrowing(string image) =>
        AssertSkipped(Card("x", image: "\"image\": \"" + image + "\""), "p/x: image path must stay inside the pack folder");

    [Theory]
    [InlineData("../a.jpg")]
    [InlineData("/a.jpg")]
    [InlineData("C:/a.jpg")]
    [InlineData("a\\\\b.jpg")]
    public void Image_PathEscapingPack_Rejected(string path) =>
        AssertSkipped(Card("x", image: "\"image\": \"" + path + "\""), "p/x: image path must stay inside the pack folder");

    [Fact]
    public void Image_Missing_Skipped()
    {
        var p = LoadOne(Pack(Card("x", image: "\"image\": \"nope.jpg\"")), "a.jpg");
        Assert.Empty(p.Cards);
        Assert.Contains("p/x: image \"nope.jpg\" not found", p.Warnings);
    }

    [Fact]
    public void Image_CaseMismatch_WarnsOnAllPlatforms()
    {
        var p = LoadOne(Pack(Card("x", image: "\"image\": \"A.JPG\"")), "a.jpg");
        Assert.Empty(p.Cards);
        Assert.Contains("p/x: image \"A.JPG\" not found (check upper/lower case)", p.Warnings);
    }

    [Fact]
    public void Card_UnknownOption_Skipped() =>
        AssertSkipped(Card("x", ", \"requiresOption\": \"zz\""), "p/x: requires unknown option \"zz\"");

    [Fact]
    public void Card_RequiredOption_RecordedOnSide()
    {
        var p = LoadOne(Pack(Card("x", ", \"requiresOption\": \"o\""), ", \"options\": [ { \"id\": \"o\", \"label\": \"O\", \"default\": false } ]"), "a.jpg");
        Assert.Single(p.Cards);
        Assert.Equal("o", p.RequiredOptionByCardId["x"]);
    }

    [Fact]
    public void Behaviour_Unknown_RegistryErrorVerbatim() =>
        AssertSkipped(Card("x", ", \"behaviours\": [ { \"type\": \"nope\" } ]"), "p/x: Unknown behaviour \"nope\"");

    [Fact]
    public void Behaviour_MissingParam_RegistryErrorVerbatim()
    {
        var p = LoadOne(Pack(Card("x", ", \"behaviours\": [ { \"type\": \"chaosReminder\" } ]")), "a.jpg");
        Assert.Empty(p.Cards);
        Assert.Matches(@"^p/x: .*message", Assert.Single(p.Warnings));
    }

    [Fact]
    public void Behaviour_UndeclaredSetting_Skipped() =>
        AssertSkipped(Card("x", ", \"behaviours\": [ { \"type\": \"thresholdPlaneswalk\", \"count\": \"setting:zz\" } ]"),
            "p/x: behaviour \"thresholdPlaneswalk\" refers to unknown setting \"zz\"");

    [Fact]
    public void Behaviour_DeclaredSetting_Loads()
    {
        var p = LoadOne(Pack(Card("x", ", \"behaviours\": [ { \"type\": \"thresholdPlaneswalk\", \"count\": \"setting:s\" } ]"),
            ", \"settings\": [ { \"id\": \"s\", \"label\": \"S\", \"type\": \"int\", \"default\": 2, \"min\": 1, \"max\": 5 } ]"), "a.jpg");
        Assert.Single(p.Cards);
        Assert.Empty(p.Warnings);
    }

    [Theory]
    [InlineData("thresholdPlaneswalk", "\"count\": \"setting:s\"", "bool")]
    [InlineData("thresholdPlaneswalk", "\"resetAfter\": \"setting:s\"", "int")]
    [InlineData("onLeaveReset", "\"enabled\": \"setting:s\"", "int")]
    [InlineData("onLeaveReminder", "\"message\": \"m\", \"onlyIfCounters\": \"setting:s\"", "int")]
    [InlineData("onLeaveReminder", "\"message\": \"m\", \"resetAfter\": \"setting:s\"", "int")]
    public void Behaviour_SettingReference_TypeMismatch_Skipped(string behaviourType, string parameters, string wrongSettingType)
    {
        var settingJson = wrongSettingType == "bool"
            ? "{ \"id\": \"s\", \"label\": \"S\", \"type\": \"bool\", \"default\": true }"
            : "{ \"id\": \"s\", \"label\": \"S\", \"type\": \"int\", \"default\": 1 }";
        var p = LoadOne(Pack(Card("x", ", \"behaviours\": [ { \"type\": \"" + behaviourType + "\", " + parameters + " } ]"),
            ", \"settings\": [ " + settingJson + " ]"), "a.jpg");
        Assert.Empty(p.Cards);
        var warning = Assert.Single(p.Warnings);
        Assert.Contains("must reference a setting of type", warning);
        Assert.Contains("\"s\"", warning);
    }

    [Fact]
    public void Behaviour_MessageStartingWithSettingPrefix_IsFreeText()
    {
        var p = LoadOne(Pack(Card("x", ", \"behaviours\": [ { \"type\": \"chaosReminder\", \"message\": \"setting: the sun rises\" } ]")), "a.jpg");
        var card = Assert.Single(p.Cards);
        Assert.Equal("setting: the sun rises", Assert.Single(card.Behaviours).Params["message"]);
        Assert.Empty(p.Warnings);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Card_BlankCounterName_NormalizedToNull(string counterName)
    {
        var json = Pack(Card("x", ", \"counterName\": " + JsonSerializer.Serialize(counterName)));
        var p = LoadOne(json, "a.jpg");
        var card = Assert.Single(p.Cards);
        Assert.Null(card.CounterName);
        Assert.Empty(p.Warnings);
    }

    [Fact]
    public void OptionAndSetting_BlankLabels_Warn()
    {
        var p = LoadOne(Pack(Card("x"),
            ", \"options\": [ { \"id\": \"o\", \"label\": \"  \", \"default\": false } ], "
            + "\"settings\": [ { \"id\": \"s\", \"label\": \"\", \"type\": \"bool\", \"default\": true } ]"), "a.jpg");
        Assert.Contains("p: option \"o\": missing label", p.Warnings);
        Assert.Contains("p: setting \"s\": missing label", p.Warnings);
    }

    [Fact]
    public void BehaviourAndSetting_IntegralJsonNumbers_Accepted()
    {
        var p = LoadOne(Pack(Card("x", ", \"behaviours\": [ { \"type\": \"counterOnUpkeep\", \"amount\": 1.0 } ]"),
            ", \"settings\": [ { \"id\": \"s\", \"label\": \"S\", \"type\": \"int\", \"default\": 2.0, \"min\": 1.0, \"max\": 3.0 } ]"), "a.jpg");
        Assert.Single(p.Cards);
        var setting = Assert.Single(p.Manifest.Settings);
        Assert.Equal("2", setting.Default);
        Assert.Equal(1, setting.Min);
        Assert.Equal(3, setting.Max);
        Assert.Empty(p.Warnings);
    }

    [Fact]
    public void Behaviour_FractionalJsonNumber_Rejected()
    {
        AssertSkipped(Card("x", ", \"behaviours\": [ { \"type\": \"counterOnUpkeep\", \"amount\": 1.5 } ]"),
            "p/x: Behaviour \"counterOnUpkeep\": \"amount\" must be a whole number");
    }

    [Fact]
    public void Card_UnknownStatus_Skipped() =>
        AssertSkipped(Card("x", ", \"status\": \"broken\""), "p/x: unknown status \"broken\"");

    [Fact]
    public void Load_UnsupportedCard_SkippedSilently()
    {
        var p = LoadOne(Pack(Card("x", ", \"status\": \"unsupported\"", image: "")), "a.jpg");
        Assert.Empty(p.Cards);
        Assert.Empty(p.Warnings);
    }

    [Theory]
    [InlineData("\"type\": \"float\", \"default\": 1", "setting \"s\": type must be \"bool\" or \"int\"")]
    [InlineData("\"type\": \"int\", \"default\": \"abc\", \"min\": 1, \"max\": 5", "setting \"s\": default must be a whole number")]
    [InlineData("\"type\": \"int\", \"default\": 1.5, \"min\": 1, \"max\": 5", "setting \"s\": default must be a whole number")]
    [InlineData("\"type\": \"int\", \"default\": 9, \"min\": 1, \"max\": 5", "setting \"s\": default must be between 1 and 5")]
    [InlineData("\"type\": \"int\", \"default\": 3, \"min\": 5, \"max\": 1", "setting \"s\": min must not be greater than max")]
    [InlineData("\"type\": \"bool\", \"default\": \"maybe\"", "setting \"s\": default must be true or false")]
    public void Setting_Invalid_DroppedWithPackWarning(string body, string warning)
    {
        var p = LoadOne(Pack(Card("x", ", \"behaviours\": [ { \"type\": \"thresholdPlaneswalk\", \"count\": \"setting:s\" } ]"),
            ", \"settings\": [ { \"id\": \"s\", \"label\": \"S\", " + body + " } ]"), "a.jpg");
        Assert.Contains("p: " + warning, p.Warnings);
        Assert.Empty(p.Manifest.Settings);
        Assert.Empty(p.Cards);
        Assert.Contains("p/x: behaviour \"thresholdPlaneswalk\" refers to unknown setting \"s\"", p.Warnings);
    }

    [Fact]
    public void SettingAndOption_MissingId_DroppedWithWarning()
    {
        var p = LoadOne(Pack(Card("x"),
            ", \"options\": [ { \"label\": \"O\" } ], \"settings\": [ { \"label\": \"S\", \"type\": \"bool\", \"default\": true } ]"), "a.jpg");
        Assert.Contains("p: option #0: missing id", p.Warnings);
        Assert.Contains("p: setting #0: missing id", p.Warnings);
        Assert.Equal(["includePlanes", "includePhenomena"], p.Manifest.Options.Select(o => o.Id));
        Assert.Empty(p.Manifest.Settings);
    }

    [Theory]
    [InlineData("1abc")]
    [InlineData("-abc")]
    [InlineData("has space")]
    [InlineData("a.b")]
    [InlineData("../x")]
    [InlineData("abc\n")]
    public void OptionAndSetting_InvalidId_DroppedWithSafeWarning(string id)
    {
        var jsonId = System.Text.Json.JsonSerializer.Serialize(id);
        var p = LoadOne(Pack(Card("x"),
            ", \"options\": [ { \"id\": " + jsonId + ", \"label\": \"O\" } ], "
            + "\"settings\": [ { \"id\": " + jsonId + ", \"label\": \"S\", \"type\": \"bool\", \"default\": true } ]"), "a.jpg");
        Assert.Equal([
            "p: option #0: id must start with a letter and use only letters, digits, '-' or '_'",
            "p: setting #0: id must start with a letter and use only letters, digits, '-' or '_'",
        ], p.Warnings);
        Assert.Equal(["includePlanes", "includePhenomena"], p.Manifest.Options.Select(o => o.Id));
        Assert.Empty(p.Manifest.Settings);
        Assert.Single(p.Cards);
    }

    [Fact]
    public void OptionAndSetting_CamelCaseIdsWithDigitsDashUnderscore_Retained()
    {
        var p = LoadOne(Pack(Card("x"),
            ", \"options\": [ { \"id\": \"ixalan_Game-2\", \"label\": \"O\" } ], "
            + "\"settings\": [ { \"id\": \"Aretopolis_Max-2\", \"label\": \"S\", \"type\": \"int\", \"default\": 2 } ]"), "a.jpg");
        Assert.Empty(p.Warnings);
        Assert.Contains(p.Manifest.Options, o => o.Id == "ixalan_Game-2");
        Assert.Equal("Aretopolis_Max-2", Assert.Single(p.Manifest.Settings).Id);
    }

    [Fact]
    public void Option_DuplicateId_SecondDropped()
    {
        var p = LoadOne(Pack(Card("x"), ", \"options\": [ { \"id\": \"o\", \"label\": \"A\" }, { \"id\": \"o\", \"label\": \"B\" } ]"), "a.jpg");
        Assert.Contains("p: option \"o\": duplicate id", p.Warnings);
        Assert.Equal("A", p.Manifest.Options.Single(o => o.Id == "o").Label);
    }

    [Fact]
    public void Load_PackWithoutOptions_GetsStandardKindOptionsDefaultOn()
    {
        var p = LoadOne(Pack(Card("x")), "a.jpg");
        Assert.Empty(p.Warnings);
        Assert.Equal([new PackOption("includePlanes", "Include planes", true),
            new PackOption("includePhenomena", "Include phenomena", true)], p.Manifest.Options);
    }

    [Fact]
    public void Load_PackWithOptions_KeepsThemBeforeSynthesizedKindOptions()
    {
        var p = LoadOne(Pack(Card("x"), ", \"options\": [ { \"id\": \"o\", \"label\": \"O\", \"default\": false } ]"), "a.jpg");
        Assert.Empty(p.Warnings);
        Assert.Equal(["o", "includePlanes", "includePhenomena"], p.Manifest.Options.Select(o => o.Id));
        Assert.False(p.Manifest.Options[0].Default);
        Assert.True(p.Manifest.Options[1].Default);
        Assert.True(p.Manifest.Options[2].Default);
    }

    [Fact]
    public void Load_PackDeclaringStandardKindOption_KeepsItWithoutDuplicating()
    {
        var p = LoadOne(Pack(Card("x"),
            ", \"options\": [ { \"id\": \"includePlanes\", \"label\": \"Include planes\", \"default\": true } ]"), "a.jpg");
        Assert.Empty(p.Warnings);
        Assert.Equal(["includePlanes", "includePhenomena"], p.Manifest.Options.Select(o => o.Id));
        Assert.Equal(StandardPackOptions.IncludePlanes, p.Manifest.Options[0]);
    }

    [Fact]
    public void Load_PackDeclaringLegacyStandardKindOption_ReplacedWithCanonicalAndWarned()
    {
        var json = Pack(
            Card("plain") + "," + Card("gated", ", \"requiresOption\": \"includePlanes\""),
            ", \"defaultEnabled\": true, \"options\": [ { \"id\": \"includePlanes\", \"label\": \"Bonus cards\", \"default\": false } ]");
        var catalog = PackCatalog.Load(new InMemoryPackSource("built-in").Add("f", json, "a.jpg"),
            new InMemoryPackSource("user"), Registry);
        Assert.Empty(catalog.Failures);
        var p = Assert.Single(catalog.Packs).Pack;
        Assert.Equal(["includePlanes", "includePhenomena"], p.Manifest.Options.Select(o => o.Id));
        Assert.Equal(StandardPackOptions.IncludePlanes, p.Manifest.Options[0]);
        Assert.Equal("Include planes", p.Manifest.Options[0].Label);
        Assert.True(p.Manifest.Options[0].Default);
        Assert.Equal(["p: option \"includePlanes\" is reserved; using the standard kind toggle"], p.Warnings);
        Assert.Equal(["p:plain", "p:gated"], p.Cards.Select(c => c.Id));
        Assert.Equal("includePlanes", p.RequiredOptionByCardId["gated"]);
        var settings = new ResolvedPackSettings(catalog, new UserSettings());
        Assert.True(settings.IsOptionOn("p", StandardPackOptions.IncludePlanesId));
        Assert.Equal(["p:plain", "p:gated"], DeckAssembler.EnabledCards(catalog, settings).Select(c => c.Id));
    }

    [Fact]
    public void Card_RequiresStandardKindOption_Loads()
    {
        var p = LoadOne(Pack(Card("x", ", \"requiresOption\": \"includePlanes\"")), "a.jpg");
        Assert.Single(p.Cards);
        Assert.Equal("includePlanes", p.RequiredOptionByCardId["x"]);
        Assert.Empty(p.Warnings);
    }

    [Fact]
    public void Option_ValidParentChain_RetainedWithoutWarnings()
    {
        var p = LoadOne(Pack(Card("x"), ", \"options\": [ { \"id\": \"p\", \"label\": \"P\" }, "
            + "{ \"id\": \"c\", \"label\": \"C\", \"parent\": \"p\" }, "
            + "{ \"id\": \"g\", \"label\": \"G\", \"parent\": \"c\" } ]"), "a.jpg");
        Assert.Empty(p.Warnings);
        Assert.Equal(["p", "c", "g", "includePlanes", "includePhenomena"], p.Manifest.Options.Select(o => o.Id));
        Assert.Null(p.Manifest.Options[0].Parent);
        Assert.Equal("p", p.Manifest.Options[1].Parent);
        Assert.Equal("c", p.Manifest.Options[2].Parent);
    }

    [Fact]
    public void Option_UnknownParent_WarnedAndTreatedAsTopLevel()
    {
        var p = LoadOne(Pack(Card("x"), ", \"options\": [ { \"id\": \"child\", \"label\": \"C\", \"parent\": \"missing\" } ]"), "a.jpg");
        Assert.Equal("p: option \"child\": unknown parent \"missing\"", Assert.Single(p.Warnings));
        var option = Assert.Single(p.Manifest.Options, o => o.Id == "child");
        Assert.Null(option.Parent);
    }

    [Fact]
    public void Option_SelfParent_WarnedAndCleared()
    {
        var p = LoadOne(Pack(Card("x"), ", \"options\": [ { \"id\": \"self\", \"label\": \"S\", \"parent\": \"self\" } ]"), "a.jpg");
        Assert.Equal("p: option \"self\": parent cannot be itself", Assert.Single(p.Warnings));
        Assert.Null(Assert.Single(p.Manifest.Options, o => o.Id == "self").Parent);
    }

    [Fact]
    public void Option_ParentCycle_WarnedAndBrokenWithoutCrash()
    {
        var p = LoadOne(Pack(Card("x"), ", \"options\": [ "
            + "{ \"id\": \"a\", \"label\": \"A\", \"parent\": \"b\" }, "
            + "{ \"id\": \"b\", \"label\": \"B\", \"parent\": \"a\" } ]"), "a.jpg");
        var warning = Assert.Single(p.Warnings);
        Assert.Contains("p: option \"a\": parent hierarchy forms a cycle", warning);
        Assert.Contains("a -> b -> a", warning);
        Assert.All(p.Manifest.Options, o => Assert.Null(o.Parent));
    }

    [Fact]
    public void Option_ParentCycleWithTail_WarnedAndCycleBroken()
    {
        var p = LoadOne(Pack(Card("x"), ", \"options\": [ "
            + "{ \"id\": \"tail\", \"label\": \"T\", \"parent\": \"a\" }, "
            + "{ \"id\": \"a\", \"label\": \"A\", \"parent\": \"b\" }, "
            + "{ \"id\": \"b\", \"label\": \"B\", \"parent\": \"a\" } ]"), "a.jpg");
        Assert.Contains(p.Warnings, w => w.Contains("forms a cycle", StringComparison.Ordinal));
        var options = p.Manifest.Options;
        Assert.Equal("a", options[0].Parent); // tail still points at a, which is now top-level
        Assert.Null(options[1].Parent);
        Assert.Null(options[2].Parent);
    }

    [Fact]
    public void Option_DeepAcyclicParentChain_IsCapped()
    {
        var chain = string.Join(",", Enumerable.Range(0, 40).Select(i =>
            "{ \"id\": \"o" + i + "\", \"label\": \"O" + i + "\""
            + (i == 0 ? "" : ", \"parent\": \"o" + (i - 1) + "\"") + " }"));
        var p = LoadOne(Pack(Card("x"), ", \"options\": [" + chain + "]"), "a.jpg");
        var warning = Assert.Single(p.Warnings);
        Assert.Contains("p: option \"o33\": parent hierarchy is too deep (maximum 32)", warning);
        var byId = p.Manifest.Options.ToDictionary(o => o.Id);
        Assert.Null(byId["o33"].Parent);
        Assert.Equal("o31", byId["o32"].Parent);
        Assert.Equal("o33", byId["o34"].Parent);
        int Depth(PackOption option)
        {
            var depth = 0;
            while (option.Parent is not null) { depth++; option = byId[option.Parent]; }
            return depth;
        }
        Assert.All(p.Manifest.Options, o => Assert.True(Depth(o) <= PackLoader.MaxOptionDepth));
        Assert.Equal(PackLoader.MaxOptionDepth, Depth(byId["o32"]));
    }

    [Fact]
    public void Setting_DuplicateId_SecondDropped()
    {
        var p = LoadOne(Pack(Card("x"), ", \"settings\": [ { \"id\": \"s\", \"label\": \"A\", \"type\": \"bool\", \"default\": true }, { \"id\": \"s\", \"label\": \"B\", \"type\": \"bool\", \"default\": false } ]"), "a.jpg");
        Assert.Contains("p: setting \"s\": duplicate id", p.Warnings);
        Assert.Equal("A", Assert.Single(p.Manifest.Settings).Label);
    }

    [Fact]
    public void Load_ManifestWarnings_SurfacedWithPackPrefix()
    {
        var p = LoadOne(Pack(Card("x"), ", \"defaultEnabled\": \"yes\""), "a.jpg");
        Assert.Contains(p.Warnings, w => w.StartsWith("p: defaultEnabled"));
    }

    [Fact]
    public void Load_MixedGoodAndBadCards_GoodOnesLoad_OneWarningEach()
    {
        var cards = string.Join(",",
            Card("good1"),
            Card("badbehaviour", ", \"behaviours\": [ { \"type\": \"nope\" } ]"),
            Card("badkind", kind: "scheme"),
            Card("noimage", image: "\"image\": \"missing.jpg\""),
            Card("good2"),
            Card("badsetting", ", \"behaviours\": [ { \"type\": \"thresholdPlaneswalk\", \"count\": \"setting:q\" } ]"),
            Card("good1"),
            "{ \"id\": \"wrongkind\", \"name\": \"N\", \"kind\": 5, \"image\": \"a.jpg\" }",
            Card("wrongoption", ", \"requiresOption\": true"),
            Card("wrongbehaviours", ", \"behaviours\": { \"type\": \"chaosReminder\", \"message\": \"m\" }"),
            Card("wrongbehaviour", ", \"behaviours\": [ 4 ]"),
            Card("wrongstatus", ", \"status\": 7"),
            Card("wrongimage", ", \"scryfallId\": \"0000aaaa-0000-4000-8000-000000000001\"", image: "\"image\": 3"));
        var p = LoadOne(Pack(cards, ", \"options\": [ { \"id\": \"o\", \"label\": \"O\", \"default\": true } ]"), "a.jpg");
        Assert.Equal(["p:good1", "p:good2", "p:wrongimage"], p.Cards.Select(c => c.Id));
        Assert.Equal(11, p.Warnings.Count);
        Assert.Contains("p/badbehaviour: Unknown behaviour \"nope\"", p.Warnings);
        Assert.Contains("p/badkind: kind must be \"plane\" or \"phenomenon\"", p.Warnings);
        Assert.Contains("p/noimage: image \"missing.jpg\" not found", p.Warnings);
        Assert.Contains("p/badsetting: behaviour \"thresholdPlaneswalk\" refers to unknown setting \"q\"", p.Warnings);
        Assert.Contains("p/good1: duplicate card id", p.Warnings);
        Assert.Contains("p/wrongkind: kind must be \"plane\" or \"phenomenon\"", p.Warnings);
        Assert.Contains("p/wrongoption: requires unknown option \"true\"", p.Warnings);
        Assert.Contains("p/wrongbehaviours: behaviours must be a list of objects", p.Warnings);
        Assert.Contains("p/wrongbehaviour: behaviours must be a list of objects", p.Warnings);
        Assert.Contains("p/wrongstatus: unknown status \"7\"", p.Warnings);
        Assert.Contains("p/wrongimage: image: expected text", p.Warnings);

        var game = new Game(p.Cards, new GameSettings(), new SystemRandom(1), Registry, new NoPackSettings());
        Assert.True(game.Start().Ok);
    }

    private sealed class NoPackSettings : IPackSettings
    {
        public string? Get(string packId, string settingId) => null;
    }

    [Theory]
    [InlineData("5")]
    [InlineData("false")]
    [InlineData("[\"o\"]")]
    public void Card_WrongTypedRequiresOption_SkippedNotUngated(string value)
    {
        var p = LoadOne(Pack(Card("x", ", \"requiresOption\": " + value),
            ", \"options\": [ { \"id\": \"o\", \"label\": \"O\", \"default\": true } ]"), "a.jpg");
        Assert.Empty(p.Cards);
        Assert.Equal($"p/x: requires unknown option \"{value}\"", Assert.Single(p.Warnings));
    }

    [Fact]
    public void Card_BooleanRequiresOption_MatchingOptionIdTrue_StillSkipped()
    {
        var p = LoadOne(Pack(Card("x", ", \"requiresOption\": true"),
            ", \"options\": [ { \"id\": \"true\", \"label\": \"T\", \"default\": true } ]"), "a.jpg");
        Assert.Empty(p.Cards);
        Assert.Equal("p/x: requires unknown option \"true\"", Assert.Single(p.Warnings));
        Assert.Equal(["true", "includePlanes", "includePhenomena"], p.Manifest.Options.Select(o => o.Id));
        Assert.Empty(p.RequiredOptionByCardId);
    }

    [Fact]
    public void Card_BooleanRequiresOption_BooleanOptionId_DroppedAndCardSkipped()
    {
        var p = LoadOne(Pack(Card("x", ", \"requiresOption\": true"),
            ", \"options\": [ { \"id\": true, \"label\": \"T\", \"default\": true } ]"), "a.jpg");
        Assert.Empty(p.Cards);
        Assert.Contains("p: options[0].id: expected text", p.Warnings);
        Assert.Contains("p: option #0: missing id", p.Warnings);
        Assert.Contains("p/x: requires unknown option \"true\"", p.Warnings);
        Assert.Equal(["includePlanes", "includePhenomena"], p.Manifest.Options.Select(o => o.Id));
    }

    [Fact]
    public void Card_NullRequiresOptionAndStatus_LoadUngated_NoWarning()
    {
        var p = LoadOne(Pack(Card("x", ", \"requiresOption\": null, \"status\": null, \"counterName\": null, \"behaviours\": null")
                + ", { \"id\": \"y\", \"name\": \"Y\", \"kind\": \"plane\", \"image\": null, \"scryfallId\": \"0000aaaa-0000-4000-8000-000000000001\" }",
            ", \"description\": null, \"options\": [ { \"id\": \"o\", \"label\": \"O\", \"default\": false } ]"), "a.jpg");
        Assert.Equal(["p:x", "p:y"], p.Cards.Select(c => c.Id));
        Assert.Empty(p.RequiredOptionByCardId);
        Assert.Empty(p.Warnings);
        var game = new Game(p.Cards, new GameSettings(), new SystemRandom(1), Registry, new NoPackSettings());
        Assert.True(game.Start().Ok);
    }

    [Theory]
    [InlineData("{ \"type\": \"chaosReminder\", \"message\": \"m\" }")]
    [InlineData("\"chaosReminder\"")]
    [InlineData("[ 4 ]")]
    [InlineData("[ { \"type\": \"chaosReminder\", \"message\": \"m\" }, \"x\" ]")]
    public void Card_MalformedBehaviours_SkippedWithOneWarning(string behaviours)
    {
        var p = LoadOne(Pack(Card("x", ", \"behaviours\": " + behaviours)), "a.jpg");
        Assert.Empty(p.Cards);
        Assert.Equal("p/x: behaviours must be a list of objects", Assert.Single(p.Warnings));
    }

    [Fact]
    public void Card_WrongTypedKind_OneWarning()
    {
        var p = LoadOne(Pack("{ \"id\": \"x\", \"name\": \"N\", \"kind\": 5, \"image\": \"a.jpg\" }"), "a.jpg");
        Assert.Empty(p.Cards);
        Assert.Equal("p/x: kind must be \"plane\" or \"phenomenon\"", Assert.Single(p.Warnings));
    }

    [Fact]
    public void Card_WrongTypedStatus_OneWarning()
    {
        var p = LoadOne(Pack(Card("x", ", \"status\": 5")), "a.jpg");
        Assert.Empty(p.Cards);
        Assert.Equal("p/x: unknown status \"5\"", Assert.Single(p.Warnings));
    }

    [Fact]
    public void Card_WrongTypedIdAndName_OneWarningEach()
    {
        var p = LoadOne(Pack("{ \"id\": 1, \"name\": \"N\", \"kind\": \"plane\", \"image\": \"a.jpg\" }, "
            + "{ \"id\": \"y\", \"name\": 2, \"kind\": \"plane\", \"image\": \"a.jpg\" }"), "a.jpg");
        Assert.Empty(p.Cards);
        Assert.Equal(["p/(card #0): missing id", "p/y: missing name"], p.Warnings);
    }

    [Fact]
    public void Card_ReaderWarnings_RelabelledWithCardId()
    {
        var p = LoadOne(Pack(Card("x", ", \"counterName\": 4, \"behaviours\": [ { \"type\": \"chaosReminder\", \"message\": \"m\", \"extra\": [1] } ]")), "a.jpg");
        Assert.Single(p.Cards);
        Assert.Equal(["p/x: counterName: expected text", "p/x: behaviours[0].extra: expected a single value"], p.Warnings);
    }

    [Fact]
    public void Card_ReaderWarnings_WithoutId_UseJsonPosition()
    {
        var p = LoadOne(Pack("\"oops\", { \"name\": \"N\", \"kind\": \"plane\", \"image\": \"a.jpg\" }"), "a.jpg");
        Assert.Empty(p.Cards);
        Assert.Equal(["p/(card #0): expected an object", "p/(card #1): missing id"], p.Warnings);
    }

    [Fact]
    public void Card_TooManyBehaviours_SkippedWithWarning()
    {
        var behaviours = string.Join(",", Enumerable.Repeat("{ \"type\": \"persistUntilPlaneswalk\" }",
            ManifestReader.MaxBehavioursPerCard + 1));
        var p = LoadOne(Pack(Card("x", ", \"behaviours\": [ " + behaviours + " ]")), "a.jpg");
        Assert.Empty(p.Cards);
        Assert.Equal("p/x: too many behaviours (maximum 64)", Assert.Single(p.Warnings));
    }

    [Fact]
    public void Load_Warnings_AreCapped()
    {
        var cards = string.Join(",", Enumerable.Range(0, ManifestReader.MaxWarnings + 10)
            .Select(i => Card("bad" + i, kind: "scheme")));
        var p = LoadOne(Pack(cards), "a.jpg");
        Assert.Empty(p.Cards);
        Assert.Equal(ManifestReader.MaxWarnings, p.Warnings.Count);
    }

    [Fact]
    public void Load_MissingImages_ListFilesIsCalledOncePerPack()
    {
        var json = Pack(Card("a", image: "\"image\": \"missing-a.jpg\"") + ","
            + Card("b", image: "\"image\": \"missing-b.jpg\"") + ","
            + Card("c", image: "\"image\": \"missing-c.jpg\""));
        var src = new CountingSource(json, "other.jpg");
        var (packs, failures) = PackLoader.LoadAll(src, Registry);
        Assert.Empty(failures);
        var p = Assert.Single(packs);
        Assert.Equal(3, p.Warnings.Count);
        Assert.Equal(1, src.ListFilesCalls);
    }

    private sealed class CountingSource(string json, params string[] files) : IPackSource
    {
        private readonly HashSet<string> _files = files.ToHashSet(StringComparer.Ordinal);
        public int ListFilesCalls { get; private set; }
        public string Name => "user";
        public IEnumerable<string> PackFolders() => ["f"];
        public string? ReadText(string folder, string relativePath) => relativePath == "pack.json" ? json : null;
        public bool FileExists(string folder, string relativePath) => _files.Contains(relativePath);
        public IEnumerable<string> ListFiles(string folder) { ListFilesCalls++; return _files; }
        public string? FullPath(string folder, string relativePath) => null;
    }

    [Fact]
    public void Load_MalformedManifest_IsFailureNotThrow()
    {
        var src = new InMemoryPackSource().Add("bad", "{ not json").Add("good", Pack(Card("x")), "a.jpg");
        var (packs, failures) = PackLoader.LoadAll(src, Registry);
        Assert.Single(packs);
        var f = Assert.Single(failures);
        Assert.Equal("bad", f.Folder);
        Assert.Equal("user", f.SourceName);
        Assert.StartsWith("pack.json is not valid JSON", f.Error);
    }

    [Fact]
    public void Load_NewerFormat_IsFailure()
    {
        var src = new InMemoryPackSource().Add("f", "{ \"formatVersion\": 2, \"id\": \"p\", \"name\": \"P\" }");
        var (packs, failures) = PackLoader.LoadAll(src, Registry);
        Assert.Empty(packs);
        Assert.Equal("Pack \"p\" needs a newer version of Eternities Map (format 2)", Assert.Single(failures).Error);
    }

    [Fact]
    public void FolderPackSource_ReadsRealFolder()
    {
        var root = Path.Combine(Path.GetTempPath(), "emap-" + Guid.NewGuid().ToString("N"));
        try
        {
            var dir = Path.Combine(root, "mypack");
            Directory.CreateDirectory(Path.Combine(dir, "img"));
            File.WriteAllText(Path.Combine(dir, "pack.json"), Pack(Card("x", image: "\"image\": \"img/Ä ★ card.jpg\"")));
            File.WriteAllText(Path.Combine(dir, "img", "Ä ★ card.jpg"), "x");
            Directory.CreateDirectory(Path.Combine(root, "notapack"));

            var src = new FolderPackSource(root, "user");
            Assert.Equal(["mypack"], src.PackFolders());
            Assert.True(src.FileExists("mypack", "img/Ä ★ card.jpg"));
            Assert.False(src.FileExists("mypack", "img/ä ★ card.jpg"));
            Assert.False(src.FileExists("mypack", "img/missing.jpg"));
            Assert.NotNull(src.FullPath("mypack", "img/Ä ★ card.jpg"));

            var (packs, failures) = PackLoader.LoadAll(src, Registry);
            Assert.Empty(failures);
            var c = Assert.Single(Assert.Single(packs).Cards);
            Assert.Equal("img/Ä ★ card.jpg", c.ImagePath);
        }
        finally { Directory.Delete(root, true); }
    }
}
