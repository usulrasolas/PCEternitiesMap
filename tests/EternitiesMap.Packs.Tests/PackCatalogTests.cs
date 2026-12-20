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
    public void AppPaths_Linux_UsesLocalShare()
    {
        if (!OperatingSystem.IsLinux()) return;
        Assert.EndsWith(".local/share/EternitiesMap", AppPaths.UserData().Replace('\\', '/'));
        Assert.EndsWith("EternitiesMap/packs", AppPaths.UserPacks().Replace('\\', '/'));
        Assert.EndsWith("EternitiesMap/settings.json", AppPaths.SettingsFile().Replace('\\', '/'));
        Assert.EndsWith("EternitiesMap/cache/scryfall", AppPaths.ScryfallCache().Replace('\\', '/'));
        Assert.EndsWith("/app/packs", AppPaths.BuiltInPacks("/app").Replace('\\', '/'));
    }
}
