using EternitiesMap.Core.Behaviours;
using EternitiesMap.Packs.Tests.TestSupport;

namespace EternitiesMap.Packs.Tests;

public class PackCatalogTests
{
    private static readonly BehaviourRegistry Registry = BehaviourRegistry.CreateDefault();

    private static string Pack(string id, params string[] cardIds) =>
        "{ \"formatVersion\": 1, \"id\": \"" + id + "\", \"name\": \"" + id + "\", \"cards\": ["
        + string.Join(",", cardIds.Select(c => "{ \"id\": \"" + c + "\", \"name\": \"N\", \"kind\": \"plane\", \"image\": \"a.jpg\" }"))
        + "] }";

    [Fact]
    public void Catalog_UserPackReplacesBuiltInWhole()
    {
        var builtIn = new InMemoryPackSource("built-in").Add("pca", Pack("pca", "a", "b", "c"), "a.jpg");
        var user = new InMemoryPackSource("user").Add("mine", Pack("pca", "z"), "a.jpg");
        var cat = PackCatalog.Load(builtIn, user, Registry);
        var entry = Assert.Single(cat.Packs);
        Assert.True(entry.OverridesBuiltIn);
        Assert.Equal("user", entry.Pack.SourceName);
        Assert.Single(entry.Pack.Cards);
        Assert.Same(entry.Pack, cat.Find("pca"));
        Assert.Empty(cat.Failures);
    }

    [Fact]
    public void Catalog_UserPackThatLoadsNoCards_StillReplaces_ButWarns()
    {
        var builtIn = new InMemoryPackSource("built-in").Add("pca", Pack("pca", "a", "b", "c"), "a.jpg");
        var user = new InMemoryPackSource("user").Add("mine", Pack("pca", "z")); // its image is missing
        var cat = PackCatalog.Load(builtIn, user, Registry);
        var entry = Assert.Single(cat.Packs);
        Assert.True(entry.OverridesBuiltIn);
        Assert.Empty(entry.Pack.Cards);
        Assert.Contains(entry.Pack.Warnings, w => w.StartsWith("This user pack replaces the built-in", StringComparison.Ordinal)
            && w.Contains("(3 cards)") && w.Contains("\"mine\""));
    }

    [Fact]
    public void Catalog_SourceFor_IsWinningPacksSource()
    {
        var builtIn = new InMemoryPackSource("built-in").Add("pca", Pack("pca", "a"), "a.jpg").Add("pcb", Pack("pcb", "a"), "a.jpg");
        var user = new InMemoryPackSource("user").Add("mine", Pack("pca", "z"), "a.jpg");
        var cat = PackCatalog.Load(builtIn, user, Registry);
        Assert.Same(user, cat.SourceFor("pca"));
        Assert.Same(builtIn, cat.SourceFor("pcb"));
        Assert.Null(cat.SourceFor("nope"));
    }

    [Fact]
    public void Catalog_UserOnlyPackAppended()
    {
        var builtIn = new InMemoryPackSource("built-in")
            .Add("f2", Pack("pcb", "a"), "a.jpg").Add("f1", Pack("pca", "a"), "a.jpg");
        var user = new InMemoryPackSource("user").Add("u", Pack("zzz", "a"), "a.jpg");
        var cat = PackCatalog.Load(builtIn, user, Registry);
        Assert.Equal(["pca", "pcb", "zzz"], cat.Packs.Select(p => p.Pack.Manifest.Id));
        Assert.Equal([false, false, false], cat.Packs.Select(p => p.OverridesBuiltIn));
        Assert.Null(cat.Find("nope"));
    }

    [Fact]
    public void Catalog_DuplicateIdSameSource_FirstWins_Failure()
    {
        var user = new InMemoryPackSource("user")
            .Add("b-folder", Pack("dup", "b"), "a.jpg").Add("a-folder", Pack("dup", "a"), "a.jpg");
        var cat = PackCatalog.Load(new InMemoryPackSource("built-in"), user, Registry);
        var entry = Assert.Single(cat.Packs);
        Assert.Equal("a-folder", entry.Pack.Folder);
        var f = Assert.Single(cat.Failures);
        Assert.Equal("b-folder", f.Folder);
        Assert.Equal("user", f.SourceName);
        Assert.Equal("Duplicate pack id \"dup\" (also in a-folder)", f.Error);
    }

    [Fact]
    public void AppPaths_AllDerivedPaths_AreRooted()
    {
        var userData = AppPaths.UserData();
        Assert.True(Path.IsPathFullyQualified(userData), $"UserData must be fully qualified: {userData}");
        Assert.Equal("EternitiesMap", Path.GetFileName(userData));
        Assert.True(Path.IsPathFullyQualified(AppPaths.UserPacks()));
        Assert.True(Path.IsPathFullyQualified(AppPaths.SettingsFile()));
        Assert.True(Path.IsPathFullyQualified(AppPaths.ScryfallCache()));
        Assert.True(Path.IsPathFullyQualified(AppPaths.Logs()));
        Assert.True(Path.IsPathRooted(AppPaths.UserPacks()));
        Assert.True(Path.IsPathRooted(AppPaths.SettingsFile()));
        Assert.True(Path.IsPathRooted(AppPaths.ScryfallCache()));
        Assert.True(Path.IsPathRooted(AppPaths.Logs()));
        Assert.Equal(Path.Combine(userData, "packs"), AppPaths.UserPacks());
        Assert.Equal(Path.Combine(userData, "settings.json"), AppPaths.SettingsFile());
        Assert.Equal(Path.Combine(userData, "cache", "scryfall"), AppPaths.ScryfallCache());
        Assert.Equal(Path.Combine(userData, "logs"), AppPaths.Logs());
        var appBase = Path.Combine(Path.GetTempPath(), "app");
        Assert.Equal(Path.Combine(appBase, "packs"), AppPaths.BuiltInPacks(appBase));
    }

    [Fact]
    public void AppPaths_ResolveUserData_UsesProvidedPlatformFolder()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), "app-paths-base");
        Assert.Equal(Path.Combine(baseDir, "EternitiesMap"),
            AppPaths.ResolveUserData(isLinux: true, specialFolder: baseDir, xdgDataHome: null, userHome: null, tempPath: null));
        Assert.Equal(Path.Combine(baseDir, "EternitiesMap"),
            AppPaths.ResolveUserData(isLinux: false, specialFolder: baseDir, xdgDataHome: null, userHome: null, tempPath: null));
    }

    [Fact]
    public void AppPaths_ResolveUserData_EmptySpecialFolder_LinuxFallsBackToXdgThenHomeThenTemp()
    {
        var temp = Path.Combine(Path.GetTempPath(), "app-paths-temp");
        var xdg = Path.Combine(Path.GetTempPath(), "app-paths-xdg");
        var home = Path.Combine(Path.GetTempPath(), "app-paths-home");
        Assert.Equal(Path.Combine(xdg, "EternitiesMap"),
            AppPaths.ResolveUserData(isLinux: true, specialFolder: "", xdgDataHome: xdg, userHome: home, tempPath: temp));
        Assert.Equal(Path.Combine(home, ".local", "share", "EternitiesMap"),
            AppPaths.ResolveUserData(isLinux: true, specialFolder: "", xdgDataHome: "", userHome: home, tempPath: temp));
        var result = AppPaths.ResolveUserData(isLinux: true, specialFolder: null, xdgDataHome: null, userHome: null, tempPath: temp);
        Assert.True(Path.IsPathFullyQualified(result));
        Assert.Equal(Path.Combine(temp, "EternitiesMap"), result);
    }

    [Fact]
    public void AppPaths_ResolveUserData_EmptyOrRelativeBase_IsNeverRelative()
    {
        var temp = Path.Combine(Path.GetTempPath(), "app-paths-fallback");
        var result = AppPaths.ResolveUserData(isLinux: false, specialFolder: "", xdgDataHome: "relative-xdg", userHome: "relative-home", tempPath: temp);
        Assert.True(Path.IsPathFullyQualified(result));
        Assert.Equal(Path.Combine(temp, "EternitiesMap"), result);
        var noTemp = AppPaths.ResolveUserData(isLinux: true, specialFolder: "", xdgDataHome: "", userHome: "", tempPath: "");
        Assert.True(Path.IsPathFullyQualified(noTemp));
        Assert.NotEqual("EternitiesMap", noTemp);
    }
}
