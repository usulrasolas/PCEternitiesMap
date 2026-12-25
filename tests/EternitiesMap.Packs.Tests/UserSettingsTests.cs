using EternitiesMap.Core;
using EternitiesMap.Core.Behaviours;
using EternitiesMap.Packs.Manifest;
using EternitiesMap.Packs.Settings;
using EternitiesMap.Packs.Tests.TestSupport;

namespace EternitiesMap.Packs.Tests;

public sealed class UserSettingsTests : IDisposable
{
    private const string Reset = "Your settings file couldn't be read and was reset to defaults";
    private const string FieldReset = "Some settings were reset to defaults";
    private const string SavedAsBad = " (your old file was saved as settings.json.bad)";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "emap-settings-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public void Stars_AbsentFields_DefaultToMovingAndNotTwinkling()
    {
        var (s, warning) = new JsonUserSettingsStore(Write("{ \"useScryfallImages\": true }")).Load();
        Assert.Null(warning);
        Assert.True(s.MovingStars);
        Assert.False(s.TwinklingStars);
    }

    [Fact]
    public void Stars_RoundTripWhenFlipped()
    {
        var store = new JsonUserSettingsStore(FilePath);
        store.Save(new UserSettings { MovingStars = false, TwinklingStars = true });
        var (s, warning) = store.Load();
        Assert.Null(warning);
        Assert.False(s.MovingStars);
        Assert.True(s.TwinklingStars);
    }

    [Fact]
    public void Stars_MovingThatIsNotABool_IsResetWithAWarning()
    {
        var (s, warning) = new JsonUserSettingsStore(Write("{ \"movingStars\": \"yes\" }")).Load();
        Assert.True(s.MovingStars);
        Assert.Equal(FieldReset, warning);
    }

    private string FilePath => Path.Combine(_dir, "sub", "settings.json");

    private string Write(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, text);
        return FilePath;
    }

    private static PackCatalog Catalog(string settingsJson = "", string options = "")
    {
        var json = "{ \"formatVersion\": 1, \"id\": \"p1\", \"name\": \"P1\", \"defaultEnabled\": true,"
            + (options == "" ? "" : "\"options\": [" + options + "],")
            + (settingsJson == "" ? "" : "\"settings\": [" + settingsJson + "],")
            + "\"cards\": [{ \"id\": \"a\", \"name\": \"N\", \"kind\": \"plane\", \"image\": \"a.jpg\" }] }";
        var off = "{ \"formatVersion\": 1, \"id\": \"p2\", \"name\": \"P2\", \"cards\": [] }";
        var src = new InMemoryPackSource("built-in").Add("p1", json, "a.jpg").Add("p2", off);
        return PackCatalog.Load(src, new InMemoryPackSource("user"), BehaviourRegistry.CreateDefault());
    }

    [Fact]
    public void Language_RoundTrips()
    {
        var store = new JsonUserSettingsStore(FilePath);
        Assert.Equal("", store.Load().Settings.Language);
        store.Save(new UserSettings { Language = "es" });
        Assert.Equal("es", store.Load().Settings.Language);
    }

    [Fact]
    public void Language_ThatIsNotText_IsResetWithAWarning()
    {
        var (s, warning) = new JsonUserSettingsStore(Write("""{ "language": 5, "useScryfallImages": true }""")).Load();
        Assert.Equal("", s.Language);
        Assert.True(s.UseScryfallImages);
        Assert.Equal("Some settings were reset to defaults", warning);
    }

    [Fact]
    public void Store_Missing_Defaults_NoWarning()
    {
        var (s, warning) = new JsonUserSettingsStore(FilePath).Load();
        Assert.Null(warning);
        Assert.Equal(new GameSettings(), s.Game);
        Assert.False(s.UseScryfallImages);
        Assert.Empty(s.PackEnabled);
    }

    [Fact]
    public void Store_RoundTrip()
    {
        var store = new JsonUserSettingsStore(FilePath);
        var saved = new UserSettings
        {
            Game = new GameSettings { CullDistantPlanes = false, DistanceReset = true, PhenomenonMode = PhenomenonMode.OnMap, PhenomenonWalkChance = 40, PhenomenonHellrideChance = 5 },
            UseScryfallImages = true,
            PackEnabled = new Dictionary<string, bool> { ["pca"] = false },
            Options = new Dictionary<string, bool> { ["pca/x"] = true },
            PackSettings = new Dictionary<string, string> { ["pca/n"] = "7" },
        };
        store.Save(saved);
        var text = File.ReadAllText(FilePath);
        Assert.Contains("\"phenomenonMode\": \"OnMap\"", text);
        var (loaded, warning) = store.Load();
        Assert.Null(warning);
        Assert.Equal(saved.Game, loaded.Game);
        Assert.True(loaded.UseScryfallImages);
        Assert.Equal(saved.PackEnabled, loaded.PackEnabled);
        Assert.Equal(saved.Options, loaded.Options);
        Assert.Equal(saved.PackSettings, loaded.PackSettings);
    }

    [Theory]
    [InlineData("{ \"game\": { \"distanceReset\": tr")]
    [InlineData("garbage")]
    [InlineData("[1,2]")]
    [InlineData("")]
    public void Store_Corrupt_DefaultsWithWarning_AndKeepsCopy(string text)
    {
        var (s, warning) = new JsonUserSettingsStore(Write(text)).Load();
        Assert.Equal(Reset + SavedAsBad, warning);
        Assert.Equal(new GameSettings(), s.Game);
        Assert.Equal(text, File.ReadAllText(FilePath + ".bad"));
    }

    [Fact]
    public void Store_Corrupt_OverwritesOlderBadCopy()
    {
        Write("garbage");
        File.WriteAllText(FilePath + ".bad", "older");
        var (_, warning) = new JsonUserSettingsStore(FilePath).Load();
        Assert.Equal(Reset + SavedAsBad, warning);
        Assert.Equal("garbage", File.ReadAllText(FilePath + ".bad"));
    }

    [Fact]
    public void Store_ReadFailsAndCopyFails_DefaultsWithResetWarning_AndSaveProtectsOriginal()
    {
        const string original = "{ \"useScryfallImages\": true }";
        Write(original);
        var failCopy = true;
        var store = new JsonUserSettingsStore(FilePath,
            _ => throw new IOException("read failed"),
            (source, dest, overwrite) =>
            {
                if (failCopy) throw new IOException("copy failed");
                File.Copy(source, dest, overwrite);
            });

        var (s, warning) = store.Load();
        Assert.Equal(Reset, warning);
        Assert.Equal(new GameSettings(), s.Game);
        Assert.False(File.Exists(FilePath + ".bad"));

        Assert.Throws<IOException>(() => store.Save(new UserSettings { UseScryfallImages = true }));
        Assert.Equal(original, File.ReadAllText(FilePath));
        Assert.False(File.Exists(FilePath + ".bad"));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(FilePath)!, "*.tmp"));
    }

    [Fact]
    public void Store_ReadFailsThenCopyWorks_SaveBacksUpOriginalAndWritesNewSettings()
    {
        const string original = "{ \"useScryfallImages\": true }";
        Write(original);
        var failRead = true;
        var failCopy = true;
        var store = new JsonUserSettingsStore(FilePath,
            path => failRead ? throw new IOException("read failed") : File.ReadAllText(path),
            (source, dest, overwrite) =>
            {
                if (failCopy) throw new IOException("copy failed");
                File.Copy(source, dest, overwrite);
            });

        var (s, warning) = store.Load();
        Assert.Equal(Reset, warning);
        Assert.False(s.UseScryfallImages);
        Assert.False(File.Exists(FilePath + ".bad"));

        failRead = false;
        failCopy = false;
        store.Save(new UserSettings { UseScryfallImages = true });
        Assert.Equal(original, File.ReadAllText(FilePath + ".bad"));
        var (saved, saveWarning) = new JsonUserSettingsStore(FilePath).Load();
        Assert.Null(saveWarning);
        Assert.True(saved.UseScryfallImages);

        // The backup flag was cleared, so a later save doesn't depend on copying again.
        failCopy = true;
        store.Save(new UserSettings { UseScryfallImages = false });
        Assert.Equal(original, File.ReadAllText(FilePath + ".bad"));
        Assert.False(new JsonUserSettingsStore(FilePath).Load().Settings.UseScryfallImages);
    }

    [Fact]
    public void Store_CorruptCopyFails_DefaultsWithoutSavedCopy_ThenSaveRetriesBackup()
    {
        const string corrupt = "garbage";
        Write(corrupt);
        var failCopy = true;
        var store = new JsonUserSettingsStore(FilePath, File.ReadAllText,
            (source, dest, overwrite) =>
            {
                if (failCopy) throw new IOException("copy failed");
                File.Copy(source, dest, overwrite);
            });

        var (s, warning) = store.Load();
        Assert.Equal(Reset, warning);
        Assert.Equal(new GameSettings(), s.Game);
        Assert.False(File.Exists(FilePath + ".bad"));

        Assert.Throws<IOException>(() => store.Save(new UserSettings { UseScryfallImages = true }));
        Assert.Equal(corrupt, File.ReadAllText(FilePath));

        failCopy = false;
        store.Save(new UserSettings { UseScryfallImages = true });
        Assert.Equal(corrupt, File.ReadAllText(FilePath + ".bad"));
        Assert.True(new JsonUserSettingsStore(FilePath).Load().Settings.UseScryfallImages);
    }

    [Fact]
    public void Store_CorruptBackupSucceeds_SaveDoesNotCopyAgain()
    {
        const string corrupt = "garbage";
        Write(corrupt);
        var copies = 0;
        var store = new JsonUserSettingsStore(FilePath, File.ReadAllText, (source, dest, overwrite) =>
        {
            if (copies++ > 0) throw new IOException("unexpected second copy");
            File.Copy(source, dest, overwrite);
        });

        var (_, warning) = store.Load();
        Assert.Equal(Reset + SavedAsBad, warning);
        Assert.Equal(corrupt, File.ReadAllText(FilePath + ".bad"));

        store.Save(new UserSettings { UseScryfallImages = true });
        Assert.Equal(1, copies);
        Assert.Equal(corrupt, File.ReadAllText(FilePath + ".bad"));
        Assert.True(new JsonUserSettingsStore(FilePath).Load().Settings.UseScryfallImages);
    }

    [Fact]
    public void Store_CommentsAndTrailingCommas_Accepted()
    {
        var path = Write("""
            {
              // hand-edited
              "useScryfallImages": true, /* yes */
              "packEnabled": { "pca": false, },
            }
            """);
        var (s, warning) = new JsonUserSettingsStore(path).Load();
        Assert.Null(warning);
        Assert.True(s.UseScryfallImages);
        Assert.Equal(new Dictionary<string, bool> { ["pca"] = false }, s.PackEnabled);
        Assert.False(File.Exists(path + ".bad"));
    }

    [Fact]
    public void Store_FieldLevelProblem_NoBadCopy()
    {
        var path = Write("{ \"useScryfallImages\": 3 }");
        Assert.Equal(FieldReset, new JsonUserSettingsStore(path).Load().Warning);
        Assert.False(File.Exists(path + ".bad"));
    }

    [Fact]
    public void Store_Corrupt_FieldLevel_KeepsRest()
    {
        var path = Write("""
            { "game": { "distanceReset": "yes", "resetOnReturn": false, "phenomenonMode": "Bogus", "phenomenonWalkChance": 30 },
              "useScryfallImages": true,
              "packEnabled": { "pca": true, "pcb": "x" } }
            """);
        var (s, warning) = new JsonUserSettingsStore(path).Load();
        Assert.Equal(FieldReset, warning);
        Assert.False(s.Game.DistanceReset);                       // default
        Assert.False(s.Game.ResetOnReturn);                       // kept
        Assert.Equal(PhenomenonMode.Classic, s.Game.PhenomenonMode); // default
        Assert.Equal(30, s.Game.PhenomenonWalkChance);
        Assert.True(s.UseScryfallImages);
        Assert.Equal(new Dictionary<string, bool> { ["pca"] = true }, s.PackEnabled);
    }

    [Fact]
    public void Store_Oversized_DefaultsWithResetWarning_AndKeepsCopy()
    {
        var text = "{ \"useScryfallImages\": true }" + new string(' ', JsonUserSettingsStore.MaxSettingsBytes);
        var path = Write(text);
        var (s, warning) = new JsonUserSettingsStore(path).Load();
        Assert.Equal(Reset + SavedAsBad, warning);
        Assert.False(s.UseScryfallImages);
        Assert.Equal(text, File.ReadAllText(path + ".bad"));
    }

    [Fact]
    public void Store_ReadReturnsOversizedText_DefaultsWithoutParsing()
    {
        var path = Write("{ \"useScryfallImages\": true }");
        var store = new JsonUserSettingsStore(path,
            _ => "{ \"useScryfallImages\": true }" + new string(' ', JsonUserSettingsStore.MaxSettingsBytes),
            File.Copy);
        var (s, warning) = store.Load();
        Assert.Equal(Reset + SavedAsBad, warning);
        Assert.False(s.UseScryfallImages);
    }

    [Fact]
    public void Store_SaveIsAtomic()
    {
        var store = new JsonUserSettingsStore(FilePath);
        store.Save(new UserSettings { UseScryfallImages = true });
        store.Save(new UserSettings { UseScryfallImages = false });
        Assert.Equal([FilePath], Directory.GetFiles(Path.GetDirectoryName(FilePath)!));
        Assert.False(store.Load().Settings.UseScryfallImages);
    }

    [Fact]
    public void Store_FailedMove_CleansUpTempFile()
    {
        Directory.CreateDirectory(FilePath); // the target is a directory, so File.Move fails
        var store = new JsonUserSettingsStore(FilePath);
        try { store.Save(new UserSettings { UseScryfallImages = true }); Assert.Fail("save should have failed"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(FilePath)!, "*.tmp"));
    }

    [Fact]
    public void Store_UnknownProperties_Ignored()
    {
        var (s, warning) = new JsonUserSettingsStore(Write("{ \"future\": 1, \"useScryfallImages\": true }")).Load();
        Assert.Null(warning);
        Assert.True(s.UseScryfallImages);
    }

    [Fact]
    public void Settings_UnknownPack_Ignored()
    {
        var user = new UserSettings
        {
            PackEnabled = new Dictionary<string, bool> { ["ghost"] = true },
            Options = new Dictionary<string, bool> { ["ghost/o"] = true },
            PackSettings = new Dictionary<string, string> { ["ghost/s"] = "1" },
        };
        var r = new ResolvedPackSettings(Catalog(), user);
        Assert.Null(r.Get("ghost", "s"));
        Assert.False(r.IsPackEnabled("ghost"));
        Assert.False(r.IsOptionOn("ghost", "o"));
        Assert.Null(r.Get("p1", "undeclared"));
    }

    [Fact]
    public void Settings_OutOfRange_Clamped()
    {
        var cat = Catalog("{ \"id\": \"n\", \"label\": \"N\", \"type\": \"int\", \"default\": 5, \"min\": 1, \"max\": 99 }");
        string? Get(string v) => new ResolvedPackSettings(cat, new UserSettings { PackSettings = new Dictionary<string, string> { ["p1/n"] = v } }).Get("p1", "n");
        Assert.Equal("99", Get("500"));
        Assert.Equal("1", Get("-4"));
        Assert.Equal("42", Get("42"));
        Assert.Equal("5", Get("abc"));
    }

    [Fact]
    public void Settings_Default_FromDeclaration()
    {
        var cat = Catalog("{ \"id\": \"n\", \"label\": \"N\", \"type\": \"int\", \"default\": 5, \"min\": 1, \"max\": 99 },"
            + "{ \"id\": \"b\", \"label\": \"B\", \"type\": \"bool\", \"default\": true },"
            + "{ \"id\": \"weird\", \"label\": \"W\", \"type\": \"text\", \"default\": \"x\" }",
            "{ \"id\": \"o1\", \"label\": \"O\", \"default\": true }, { \"id\": \"o2\", \"label\": \"O\", \"default\": false }");
        var r = new ResolvedPackSettings(cat, new UserSettings());
        Assert.Equal("5", r.Get("p1", "n"));
        Assert.Equal("true", r.Get("p1", "b"));
        Assert.Null(r.Get("p1", "weird"));
        Assert.True(r.IsPackEnabled("p1"));
        Assert.False(r.IsPackEnabled("p2"));
        Assert.True(r.IsOptionOn("p1", "o1"));
        Assert.False(r.IsOptionOn("p1", "o2"));

        var user = new UserSettings
        {
            PackEnabled = new Dictionary<string, bool> { ["p1"] = false, ["p2"] = true },
            Options = new Dictionary<string, bool> { ["p1/o1"] = false },
            PackSettings = new Dictionary<string, string> { ["p1/b"] = "False" },
        };
        var r2 = new ResolvedPackSettings(cat, user);
        Assert.False(r2.IsPackEnabled("p1"));
        Assert.True(r2.IsPackEnabled("p2"));
        Assert.False(r2.IsOptionOn("p1", "o1"));
        Assert.Equal("false", r2.Get("p1", "b"));
    }

    [Fact]
    public void Settings_NestedOptionsAndRepeatedCalls_AreConsistent()
    {
        var cat = Catalog("{ \"id\": \"n\", \"label\": \"N\", \"type\": \"int\", \"default\": 5, \"min\": 1, \"max\": 99 }",
            "{ \"id\": \"parent\", \"label\": \"P\", \"default\": false }, "
            + "{ \"id\": \"child\", \"label\": \"C\", \"default\": true, \"parent\": \"parent\" }");
        var r = new ResolvedPackSettings(cat, new UserSettings { PackSettings = new Dictionary<string, string> { ["p1/n"] = "7" } });
        for (var i = 0; i < 3; i++)
        {
            Assert.False(r.IsOptionOn("p1", "child"));
            Assert.False(r.IsOptionOn("p1", "parent"));
            Assert.Equal("7", r.Get("p1", "n"));
            Assert.Null(r.Get("p1", "undeclared"));
        }
        var enabled = new ResolvedPackSettings(cat, new UserSettings
        {
            Options = new Dictionary<string, bool> { ["p1/parent"] = true, ["p1/child"] = true },
        });
        Assert.True(enabled.IsOptionOn("p1", "child"));
        Assert.True(enabled.IsOptionOn("p1", "parent"));
        Assert.False(enabled.IsOptionOn("p1", "missing"));
    }

    [Fact]
    public void Settings_KindOptions_DefaultOn_AndPersistInSettingsJson()
    {
        var catalog = Catalog();
        var defaults = new ResolvedPackSettings(catalog, new UserSettings());
        Assert.True(defaults.IsOptionOn("p1", StandardPackOptions.IncludePlanesId));
        Assert.True(defaults.IsOptionOn("p1", StandardPackOptions.IncludePhenomenaId));

        var store = new JsonUserSettingsStore(FilePath);
        store.Save(new UserSettings
        {
            Options = new Dictionary<string, bool>
            {
                ["p1/includePlanes"] = false,
                ["p1/includePhenomena"] = true,
            },
        });
        var text = File.ReadAllText(FilePath);
        Assert.Contains("\"p1/includePlanes\": false", text);
        var (loaded, warning) = store.Load();
        Assert.Null(warning);
        Assert.Equal(new Dictionary<string, bool> { ["p1/includePlanes"] = false, ["p1/includePhenomena"] = true }, loaded.Options);
        var resolved = new ResolvedPackSettings(catalog, loaded);
        Assert.False(resolved.IsOptionOn("p1", StandardPackOptions.IncludePlanesId));
        Assert.True(resolved.IsOptionOn("p1", StandardPackOptions.IncludePhenomenaId));
    }

    [Fact]
    public void Settings_ChancesClamped()
    {
        var path = Write("{ \"game\": { \"phenomenonWalkChance\": 250, \"phenomenonHellrideChance\": -5 } }");
        var (s, warning) = new JsonUserSettingsStore(path).Load();
        Assert.Null(warning);
        Assert.Equal(100, s.Game.PhenomenonWalkChance);
        Assert.Equal(0, s.Game.PhenomenonHellrideChance);
        var store = new JsonUserSettingsStore(FilePath);
        store.Save(new UserSettings { Game = new GameSettings { PhenomenonWalkChance = 900 } });
        Assert.Equal(100, store.Load().Settings.Game.PhenomenonWalkChance);
    }

    [Fact]
    public void Store_ProtectedOriginalGone_SaveSucceeds()
    {
        const string original = "{ \"useScryfallImages\": true }";
        Write(original);
        var failCopy = true;
        var failRead = true;
        var store = new JsonUserSettingsStore(FilePath,
            path => failRead ? throw new IOException("read failed") : File.ReadAllText(path),
            (source, dest, overwrite) =>
            {
                if (failCopy) throw new IOException("copy failed");
                File.Copy(source, dest, overwrite);
            });

        var (loaded, warning) = store.Load();
        Assert.Equal(Reset, warning);
        Assert.False(loaded.UseScryfallImages);
        Assert.Throws<IOException>(() => store.Save(new UserSettings { UseScryfallImages = true }));

        // The protected original disappeared meanwhile: there is nothing left to back up, so saving resumes.
        File.Delete(FilePath);
        failRead = false;
        store.Save(new UserSettings { UseScryfallImages = true });
        Assert.False(File.Exists(FilePath + ".bad"));
        Assert.True(new JsonUserSettingsStore(FilePath).Load().Settings.UseScryfallImages);
    }

    // An unpaired surrogate escape parses but throws InvalidOperationException when read as a string.
    [Theory]
    [InlineData("{ \"packSettings\": { \"a/b\": \"\\ud800\" } }")]
    [InlineData("{ \"options\": { \"\\ud800\": true } }")]
    [InlineData("{ \"game\": { \"phenomenonMode\": \"\\ud800\" } }")]
    public void Load_UnpairedSurrogateEscape_ResetsInsteadOfThrowing(string json)
    {
        var (settings, warning) = new JsonUserSettingsStore(Write(json)).Load();
        Assert.Equal(Reset + SavedAsBad, warning);
        Assert.Equal(new UserSettings().Game, settings.Game);
    }

    [Fact]
    public void Load_PathIsADirectory_WarnsThatSettingsCannotBeSaved()
    {
        Directory.CreateDirectory(FilePath);
        var (settings, warning) = new JsonUserSettingsStore(FilePath).Load();
        Assert.Equal(new UserSettings().Game, settings.Game);
        Assert.NotNull(warning);
        Assert.Contains("is a folder", warning);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("3")]
    public void Load_NumericPhenomenonMode_IsAFieldReset(string mode)
    {
        var (settings, warning) = new JsonUserSettingsStore(Write("{ \"game\": { \"phenomenonMode\": \"" + mode + "\" } }")).Load();
        Assert.Equal(FieldReset, warning);
        Assert.Equal(new UserSettings().Game.PhenomenonMode, settings.Game.PhenomenonMode);
    }
}
