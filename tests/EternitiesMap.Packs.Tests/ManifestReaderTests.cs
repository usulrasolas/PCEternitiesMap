using System.Text;
using EternitiesMap.Packs.Manifest;

namespace EternitiesMap.Packs.Tests;

public class ManifestReaderTests
{
    private const string SpecExample = """
    {
      "formatVersion": 1,
      "id": "pca",
      "name": "Planechase Anthology",
      "description": "Official set",
      "defaultEnabled": true,
      "options": [
        { "id": "ixalanGame", "label": "Ixalan, the Binding Isle (Explorers of Ixalan game)", "default": false }
      ],
      "settings": [
        { "id": "aretopolisMax", "label": "Maximum scroll counters on Aretopolis", "type": "int", "default": 10, "min": 1, "max": 99 },
        { "id": "flag", "label": "A flag", "type": "bool", "default": true }
      ],
      "cards": [
        {
          "id": "aretopolis",
          "name": "Aretopolis",
          "kind": "plane",
          "image": "images/aretopolis.jpg",
          "scryfallId": "b6e4…",
          "counterName": "scroll",
          "behaviours": [
            { "type": "counterOnUpkeep", "amount": 1 },
            { "type": "counterOnChaos", "amount": 1 },
            { "type": "thresholdPlaneswalk", "setting": "aretopolisMax", "resetAfter": "setting:aretopolisReset" }
          ]
        },
        { "id": "chaotic-aether", "name": "Chaotic Aether", "kind": "phenomenon",
          "image": "images/chaotic-aether.jpg", "behaviours": [ { "type": "persistUntilPlaneswalk" } ] },
        { "id": "ixalan-binding-isle", "name": "Ixalan, the Binding Isle", "kind": "plane",
          "image": "images/ixalan-binding-isle.png", "requiresOption": "ixalanGame", "status": "unsupported" }
      ]
    }
    """;

    [Fact]
    public void Read_SpecExample_Parses()
    {
        var r = ManifestReader.Read(SpecExample);
        Assert.Null(r.Error);
        var m = r.Manifest!;
        Assert.Equal(1, m.FormatVersion);
        Assert.Equal("pca", m.Id);
        Assert.Equal("Planechase Anthology", m.Name);
        Assert.Equal("Official set", m.Description);
        Assert.True(m.DefaultEnabled);
        var o = Assert.Single(m.Options);
        Assert.Equal(new PackOption("ixalanGame", "Ixalan, the Binding Isle (Explorers of Ixalan game)", false), o);
        Assert.Equal(2, m.Settings.Count);
        Assert.Equal(new PackSettingDecl("aretopolisMax", "Maximum scroll counters on Aretopolis", PackSettingType.Int, "10", 1, 99), m.Settings[0]);
        Assert.Equal(new PackSettingDecl("flag", "A flag", PackSettingType.Bool, "true", null, null), m.Settings[1]);
        Assert.Equal(3, m.Cards.Count);
        var a = m.Cards[0];
        Assert.Equal("aretopolis", a.Id);
        Assert.Equal("Aretopolis", a.Name);
        Assert.Equal("plane", a.Kind);
        Assert.Equal("images/aretopolis.jpg", a.Image);
        Assert.Equal("b6e4…", a.ScryfallId);
        Assert.Equal("scroll", a.CounterName);
        Assert.Null(a.RequiresOption);
        Assert.Null(a.Status);
        Assert.Equal(3, a.Behaviours.Count);
        Assert.Equal("counterOnUpkeep", a.Behaviours[0].Type);
        Assert.Equal("1", a.Behaviours[0].Params["amount"]);
        Assert.DoesNotContain("type", a.Behaviours[0].Params.Keys);
        Assert.Equal("aretopolisMax", a.Behaviours[2].Params["setting"]);
        Assert.Equal("setting:aretopolisReset", a.Behaviours[2].Params["resetAfter"]);
        Assert.Equal("phenomenon", m.Cards[1].Kind);
        Assert.Equal("persistUntilPlaneswalk", Assert.Single(m.Cards[1].Behaviours).Type);
        Assert.Equal("ixalanGame", m.Cards[2].RequiresOption);
        Assert.False(m.Cards[2].RequiresOptionMalformed);
        Assert.Equal("unsupported", m.Cards[2].Status);
        Assert.Null(m.Cards[2].ScryfallId);
        Assert.Empty(m.Cards[2].Behaviours);
    }

    [Fact]
    public void Read_InvalidJson_Error()
    {
        var r = ManifestReader.Read("{ nope");
        Assert.Null(r.Manifest);
        Assert.StartsWith("pack.json is not valid JSON: ", r.Error);
    }

    [Fact]
    public void Read_MissingId_Error()
    {
        var r = ManifestReader.Read("{ \"formatVersion\": 1, \"name\": \"A\" }");
        Assert.Null(r.Manifest);
        Assert.Equal("pack.json is missing \"id\"", r.Error);
    }

    [Fact]
    public void Read_NewerFormat_Error()
    {
        var r = ManifestReader.Read("{ \"formatVersion\": 2, \"id\": \"x\", \"name\": \"A\" }");
        Assert.Null(r.Manifest);
        Assert.Equal("Pack \"x\" needs a newer version of Eternities Map (format 2)", r.Error);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("0.0")]
    [InlineData("1.5")]
    [InlineData("0.5")]
    public void Read_FormatVersionNotWholeOrBelowOne_Error(string value)
    {
        var r = ManifestReader.Read("{ \"formatVersion\": " + value + ", \"id\": \"x\", \"name\": \"A\" }");
        Assert.Null(r.Manifest);
        Assert.Equal("pack.json \"formatVersion\" must be a whole number of 1 or more", r.Error);
    }

    [Fact]
    public void Read_FormatVersionBeyondInt_IsNewerFormat()
    {
        var r = ManifestReader.Read("{ \"formatVersion\": 1e20, \"id\": \"x\", \"name\": \"A\" }");
        Assert.Equal("Pack \"x\" needs a newer version of Eternities Map (format 1e20)", r.Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"formatVersion\": \"1\", ")]
    public void Read_FormatVersionMissingOrNotANumber_Error(string fv)
    {
        var r = ManifestReader.Read("{ " + fv + "\"id\": \"x\", \"name\": \"A\" }");
        Assert.Equal("pack.json is missing \"formatVersion\"", r.Error);
    }

    [Fact]
    public void Read_BadId_Error()
    {
        var r = ManifestReader.Read("{ \"formatVersion\": 1, \"id\": \"Bad Id\", \"name\": \"A\" }");
        Assert.Null(r.Manifest);
        Assert.Equal("Pack id \"Bad Id\" may only use lowercase letters, digits and dashes", r.Error);
    }

    [Fact]
    public void Read_CommentsAndTrailingCommas_Allowed()
    {
        var r = ManifestReader.Read("""
            {
              // a mod
              "formatVersion": 1, "id": "m", "name": "M",
              "cards": [ { "id": "c", "name": "C", "kind": "plane", "image": "i.jpg", }, ],
            }
            """);
        Assert.Null(r.Error);
        Assert.Single(r.Manifest!.Cards);
        Assert.Empty(r.Manifest.Options);
        Assert.Empty(r.Manifest.Settings);
        Assert.False(r.Manifest.DefaultEnabled);
    }

    [Fact]
    public void Read_NumbersAndBools_BecomeInvariantStrings()
    {
        var r = ManifestReader.Read("""
            { "formatVersion": 1, "id": "a", "name": "A", "cards": [ { "id": "c", "name": "C", "kind": "plane", "image": "i.jpg",
              "behaviours": [ { "type": "t", "n": 3, "f": 1.5, "b": true, "z": false, "s": "x" } ] } ] }
            """);
        Assert.Null(r.Error);
        var p = r.Manifest!.Cards[0].Behaviours[0].Params;
        Assert.Equal("3", p["n"]);
        Assert.Equal("1.5", p["f"]);
        Assert.Equal("true", p["b"]);
        Assert.Equal("false", p["z"]);
        Assert.Equal("x", p["s"]);
    }

    private static string OneCard(string cardBody) =>
        "{ \"formatVersion\": 1, \"id\": \"a\", \"name\": \"A\", \"cards\": [ { \"id\": \"c\", \"name\": \"C\", " + cardBody + " } ] }";

    [Fact]
    public void Read_CleanPack_HasNoWarnings() =>
        Assert.Empty(ManifestReader.Read(SpecExample).Warnings);

    [Fact]
    public void Read_MissingOrBadKind_StaysEmpty()
    {
        Assert.Equal("", ManifestReader.Read(OneCard("\"image\": \"i.jpg\"")).Manifest!.Cards[0].Kind);
        var r = ManifestReader.Read(OneCard("\"kind\": 5, \"image\": \"i.jpg\""));
        Assert.Equal("", r.Manifest!.Cards[0].Kind);
        Assert.Contains("cards[0].kind: expected text", r.Warnings);
    }

    [Fact]
    public void Read_BadSettingType_IsUnknown()
    {
        var r = ManifestReader.Read("""
            { "formatVersion": 1, "id": "a", "name": "A", "settings": [
              { "id": "s1", "label": "L", "default": 1 },
              { "id": "s2", "label": "L", "type": "intt", "default": 1 },
              { "id": "s3", "label": "L", "type": 7, "default": 1 } ] }
            """);
        Assert.All(r.Manifest!.Settings, s => Assert.Equal(PackSettingType.Unknown, s.Type));
        Assert.Contains("settings[2].type: expected text", r.Warnings);
    }

    [Fact]
    public void Read_WrongTypedStatus_KeepsVisibleMarker()
    {
        var r = ManifestReader.Read(OneCard("\"kind\": \"plane\", \"image\": \"i.jpg\", \"status\": 5"));
        Assert.Equal("5", r.Manifest!.Cards[0].Status);
        Assert.Contains("cards[0].status: expected text", r.Warnings);
    }

    [Theory]
    [InlineData("5", "5")]
    [InlineData("true", "true")]
    [InlineData("[\"o\"]", "[\"o\"]")]
    [InlineData("{}", "{}")]
    public void Read_WrongTypedRequiresOption_KeepsRawMarker(string json, string marker)
    {
        var r = ManifestReader.Read(OneCard("\"kind\": \"plane\", \"image\": \"i.jpg\", \"requiresOption\": " + json));
        Assert.Equal(marker, r.Manifest!.Cards[0].RequiresOption);
        Assert.True(r.Manifest.Cards[0].RequiresOptionMalformed);
        Assert.Contains("cards[0].requiresOption: expected text", r.Warnings);
    }

    [Fact]
    public void Read_NullOptionalFields_AreAbsent_NoWarnings()
    {
        var r = ManifestReader.Read(OneCard("\"kind\": \"plane\", \"image\": \"i.jpg\", \"requiresOption\": null, \"status\": null, "
            + "\"scryfallId\": null, \"counterName\": null, \"behaviours\": null"));
        var c = r.Manifest!.Cards[0];
        Assert.Null(c.RequiresOption);
        Assert.False(c.RequiresOptionMalformed);
        Assert.Null(c.Status);
        Assert.Null(c.ScryfallId);
        Assert.Null(c.CounterName);
        Assert.Empty(c.Behaviours);
        Assert.False(c.BehavioursMalformed);
        Assert.Empty(r.Warnings);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData(", \"behaviours\": []", false)]
    [InlineData(", \"behaviours\": [ { \"type\": \"t\" } ]", false)]
    [InlineData(", \"behaviours\": { \"type\": \"t\" }", true)]
    [InlineData(", \"behaviours\": \"t\"", true)]
    [InlineData(", \"behaviours\": null", false)]
    [InlineData(", \"behaviours\": [ { \"type\": \"t\" }, 4 ]", true)]
    public void Read_Behaviours_MalformedFlag(string extra, bool malformed)
    {
        var r = ManifestReader.Read(OneCard("\"kind\": \"plane\", \"image\": \"i.jpg\"" + extra));
        Assert.Equal(malformed, r.Manifest!.Cards[0].BehavioursMalformed);
    }

    [Fact]
    public void Read_StructuralProblems_ProduceWarnings()
    {
        var r = ManifestReader.Read("""
            { "formatVersion": 1, "id": "a", "name": "A", "defaultEnabled": "yes",
              "options": [ 1 ],
              "settings": [ { "id": "s", "label": "L", "type": "int", "default": 1, "min": "x" } ],
              "cards": [
                { "id": "c0", "name": "C", "kind": "plane", "image": 3 },
                "oops",
                { "id": "c2", "name": "C", "kind": "plane", "image": "i.jpg",
                  "behaviours": [ 4, { "type": "t", "amount": null, "list": [1], "obj": {} } ] } ] }
            """);
        Assert.Null(r.Error);
        var w = r.Warnings;
        Assert.Contains("defaultEnabled: expected true or false", w);
        Assert.Contains("options[0]: expected an object", w);
        Assert.Contains("settings[0].min: expected a whole number", w);
        Assert.Contains("cards[0].image: expected text", w);
        Assert.Contains("cards[1]: expected an object", w);
        Assert.Contains("cards[2].behaviours[0]: expected an object", w);
        Assert.Contains("cards[2].behaviours[1].amount: expected a single value", w);
        Assert.Contains("cards[2].behaviours[1].list: expected a single value", w);
        Assert.Contains("cards[2].behaviours[1].obj: expected a single value", w);
        // index paths use the original array position, and each entry remembers it
        Assert.Equal("c2", r.Manifest!.Cards.Last().Id);
        Assert.Equal([0, 2], r.Manifest.Cards.Select(c => c.Index));
    }

    [Fact]
    public void Read_NullOptionalBoolAndIntFields_AreAbsent_NoWarnings()
    {
        var r = ManifestReader.Read("""
            { "formatVersion": 1, "id": "x", "name": "A", "defaultEnabled": null,
              "options": [ { "id": "o", "label": "O", "default": null } ],
              "settings": [ { "id": "s", "label": "S", "type": "bool", "default": null, "min": null, "max": null } ],
              "cards": [] }
            """);
        Assert.Null(r.Error);
        Assert.Empty(r.Warnings);
        Assert.False(r.Manifest!.DefaultEnabled);
        Assert.False(Assert.Single(r.Manifest.Options).Default);
        var setting = Assert.Single(r.Manifest.Settings);
        Assert.Null(setting.Min);
        Assert.Null(setting.Max);
    }

    [Fact]
    public void Read_TrailingNewlineInId_Rejected()
    {
        var r = ManifestReader.Read("{ \"formatVersion\": 1, \"id\": \"abc\\n\", \"name\": \"A\" }");
        Assert.Null(r.Manifest);
        Assert.Equal("Pack id \"abc\n\" may only use lowercase letters, digits and dashes", r.Error);
    }

    [Fact]
    public void Read_Null_ReturnsError()
    {
        var r = ManifestReader.Read(null!);
        Assert.Null(r.Manifest);
        Assert.StartsWith("pack.json is not valid JSON: ", r.Error);
    }

    [Fact]
    public void Read_IntegralFormatVersion_Accepted()
    {
        var r = ManifestReader.Read("{ \"formatVersion\": 1.0, \"id\": \"a\", \"name\": \"A\" }");
        Assert.Null(r.Error);
        Assert.Equal(1, r.Manifest!.FormatVersion);
    }

    [Fact]
    public void Read_OptionParent_ParsesAndDefaultsToNull()
    {
        var r = ManifestReader.Read("""
            { "formatVersion": 1, "id": "a", "name": "A", "options": [
              { "id": "parent", "label": "P", "default": true },
              { "id": "child", "label": "C", "default": false, "parent": "parent" },
              { "id": "other", "label": "O", "default": false, "parent": null } ] }
            """);
        Assert.Null(r.Error);
        Assert.Empty(r.Warnings);
        Assert.Null(r.Manifest!.Options[0].Parent);
        Assert.Equal("parent", r.Manifest.Options[1].Parent);
        Assert.Null(r.Manifest.Options[2].Parent);
    }

    [Fact]
    public void Read_WrongTypedOptionParent_WarnsAndIsAbsent()
    {
        var r = ManifestReader.Read("""
            { "formatVersion": 1, "id": "a", "name": "A", "options": [
              { "id": "child", "label": "C", "default": false, "parent": 5 } ] }
            """);
        Assert.Null(r.Error);
        Assert.Null(r.Manifest!.Options[0].Parent);
        Assert.Contains("options[0].parent: expected text", r.Warnings);
    }

    [Theory]
    [InlineData("\"\"")]
    [InlineData("\"   \"")]
    [InlineData("\"\\t\\n\"")]
    public void Read_EmptyOrWhitespaceName_Error(string nameJson)
    {
        var r = ManifestReader.Read("{ \"formatVersion\": 1, \"id\": \"x\", \"name\": " + nameJson + " }");
        Assert.Null(r.Manifest);
        Assert.Equal("pack.json \"name\" must not be empty", r.Error);
    }

    [Fact]
    public void Read_MissingName_Error()
    {
        var r = ManifestReader.Read("{ \"formatVersion\": 1, \"id\": \"x\" }");
        Assert.Null(r.Manifest);
        Assert.Equal("pack.json is missing \"name\"", r.Error);
    }

    [Fact]
    public void Read_IntegralNumbers_NormalizedToInvariantWholeNumbers()
    {
        var r = ManifestReader.Read("""
            { "formatVersion": 1e0, "id": "a", "name": "A",
              "settings": [ { "id": "n", "label": "N", "type": "int", "default": 10.0, "min": 1e0, "max": 99.0 } ],
              "cards": [ { "id": "c", "name": "C", "kind": "plane", "image": "i.jpg",
                "behaviours": [ { "type": "counterOnUpkeep", "amount": 1.0 },
                                { "type": "counterOnChaos", "amount": 1.5 } ] } ] }
            """);
        Assert.Null(r.Error);
        Assert.Equal(1, r.Manifest!.FormatVersion);
        var setting = Assert.Single(r.Manifest.Settings);
        Assert.Equal("10", setting.Default);
        Assert.Equal(1, setting.Min);
        Assert.Equal(99, setting.Max);
        Assert.Equal("1", r.Manifest.Cards[0].Behaviours[0].Params["amount"]);
        Assert.Equal("1.5", r.Manifest.Cards[0].Behaviours[1].Params["amount"]);
    }

    [Fact]
    public void Read_OversizedManifest_Error()
    {
        var r = ManifestReader.Read(new string(' ', ManifestReader.MaxManifestBytes + 1));
        Assert.Null(r.Manifest);
        Assert.Equal("pack.json is too large (maximum 4 MB)", r.Error);
    }

    private static string OneArrayManifest(string name, int count, string item)
    {
        var sb = new StringBuilder();
        sb.Append("{ \"formatVersion\": 1, \"id\": \"a\", \"name\": \"A\", \"").Append(name).Append("\": [");
        for (var i = 0; i < count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(item);
        }
        sb.Append("] }");
        return sb.ToString();
    }

    [Fact]
    public void Read_TooManyOptionsSettingsOrCards_IsError()
    {
        var cases = new (string Name, int Count, string Item)[]
        {
            ("options", ManifestReader.MaxOptions + 1, """{ "id": "o", "label": "O", "default": false }"""),
            ("settings", ManifestReader.MaxSettings + 1, """{ "id": "s", "label": "S", "type": "bool", "default": true }"""),
            ("cards", ManifestReader.MaxCards + 1, """{ "id": "c", "name": "C", "kind": "plane", "image": "i.jpg" }"""),
        };
        foreach (var (name, count, item) in cases)
        {
            var r = ManifestReader.Read(OneArrayManifest(name, count, item));
            Assert.Null(r.Manifest);
            Assert.Contains($"too many {name}", r.Error);
            Assert.Contains((count - 1).ToString(), r.Error);
        }
    }

    [Fact]
    public void Read_BehavioursOverLimit_MarkedAndWarned()
    {
        static string CardWith(int count)
        {
            var sb = new StringBuilder();
            sb.Append("{ \"formatVersion\": 1, \"id\": \"a\", \"name\": \"A\", \"cards\": [ { \"id\": \"c\", \"name\": \"C\", \"kind\": \"plane\", \"image\": \"i.jpg\", \"behaviours\": [");
            for (var i = 0; i < count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append("""{ "type": "persistUntilPlaneswalk" }""");
            }
            sb.Append("] } ] }");
            return sb.ToString();
        }

        var atLimit = ManifestReader.Read(CardWith(ManifestReader.MaxBehavioursPerCard));
        Assert.Null(atLimit.Error);
        Assert.False(atLimit.Manifest!.Cards[0].BehavioursTooMany);
        Assert.Equal(ManifestReader.MaxBehavioursPerCard, atLimit.Manifest.Cards[0].Behaviours.Count);

        var over = ManifestReader.Read(CardWith(ManifestReader.MaxBehavioursPerCard + 1));
        Assert.Null(over.Error);
        Assert.True(over.Manifest!.Cards[0].BehavioursTooMany);
        Assert.Empty(over.Manifest.Cards[0].Behaviours);
        Assert.Contains(over.Warnings, w => w.Contains("too many behaviours", StringComparison.Ordinal));
        Assert.Contains(ManifestReader.MaxBehavioursPerCard.ToString(), over.Warnings[0]);
    }

    [Fact]
    public void Read_Warnings_AreCapped()
    {
        var sb = new StringBuilder("{ \"formatVersion\": 1, \"id\": \"a\", \"name\": \"A\", \"cards\": [");
        for (var i = 0; i < ManifestReader.MaxWarnings + 25; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append("\"oops\"");
        }
        sb.Append("] }");
        var r = ManifestReader.Read(sb.ToString());
        Assert.Null(r.Error);
        Assert.Equal(ManifestReader.MaxWarnings, r.Warnings.Count);
        Assert.Empty(r.Manifest!.Cards);
    }

    // JsonDocument.Parse accepts an unpaired surrogate escape, but reading it as a string throws
    // InvalidOperationException; that must be a pack failure, not a crash.
    [Theory]
    [InlineData("{ \"formatVersion\": 1, \"id\": \"x\", \"name\": \"\\ud800\", \"cards\": [] }")]
    [InlineData("{ \"formatVersion\": 1, \"id\": \"x\", \"name\": \"X\", \"\\ud800\": 1, \"cards\": [] }")]
    [InlineData("{ \"formatVersion\": 1, \"id\": \"x\", \"name\": \"X\", \"cards\": [{ \"id\": \"a\", \"name\": \"\\udc00\", \"kind\": \"plane\", \"image\": \"a.jpg\" }] }")]
    [InlineData("{ \"formatVersion\": 1, \"id\": \"x\", \"name\": \"X\", \"cards\": [{ \"id\": \"a\", \"name\": \"A\", \"kind\": \"plane\", \"image\": \"a.jpg\", \"behaviours\": [{ \"type\": \"chaosReminder\", \"\\ud800\": \"m\" }] }] }")]
    public void Read_UnpairedSurrogateEscape_FailsInsteadOfThrowing(string json)
    {
        var r = ManifestReader.Read(json);
        Assert.Null(r.Manifest);
        Assert.StartsWith("pack.json is not valid JSON", r.Error);
    }
}
