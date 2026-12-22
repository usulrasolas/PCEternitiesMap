using Avalonia.Platform.Storage;
using EternitiesMap.App.Services;
using EternitiesMap.Packs.Settings;

namespace EternitiesMap.App.Tests.Services;

public sealed class AppServicesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "emap-svc-" + Guid.NewGuid().ToString("N"));
    private string BuiltIn => Path.Combine(_root, "packs");
    private string User => Path.Combine(_root, "user");

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private static void WritePack(string root, string folder, string json)
    {
        Directory.CreateDirectory(Path.Combine(root, folder));
        File.WriteAllText(Path.Combine(root, folder, "pack.json"), json);
    }

    private static string Pack(string id, string cards = """{ "id": "a", "name": "A", "kind": "plane", "scryfallId": "0000aaaa-0000-4000-8000-000000000001" }""") =>
        $$"""{ "formatVersion": 1, "id": "{{id}}", "name": "{{id}}", "defaultEnabled": true, "cards": [ {{cards}} ] }""";

    private sealed class FakeStore(UserSettings? settings = null, string? warning = null, Exception? saveError = null)
        : IUserSettingsStore
    {
        public UserSettings? Saved { get; private set; }
        public (UserSettings Settings, string? Warning) Load() => (settings ?? new UserSettings(), warning);

        public void Save(UserSettings s)
        {
            if (saveError is not null) throw saveError;
            Saved = s;
        }
    }

    [Fact]
    public void Load_ReadsBuiltInAndUserPacks()
    {
        WritePack(BuiltIn, "one", Pack("one"));
        WritePack(User, "two", Pack("two"));
        var svc = AppServices.Load(BuiltIn, User, new FakeStore());
        Assert.Equal(["one", "two"], svc.Catalog.Packs.Select(p => p.Pack.Manifest.Id));
        Assert.Empty(svc.StartupWarnings);
        Assert.NotNull(svc.Resolve());
    }

    [Fact]
    public void Load_ReportsFailuresAndWarnings_AsStartupWarnings()
    {
        WritePack(BuiltIn, "good", Pack("good", """{ "id": "a", "name": "A", "kind": "bogus", "scryfallId": "0000aaaa-0000-4000-8000-000000000001" }"""));
        WritePack(User, "broken", "{ not json");
        var svc = AppServices.Load(BuiltIn, User, new FakeStore(warning: "settings were reset"));

        Assert.Equal("settings were reset", svc.StartupWarnings[0]);
        Assert.Contains(svc.StartupWarnings, w => w.StartsWith("broken: ", StringComparison.Ordinal));
        var packWarning = Assert.Single(svc.StartupWarnings, w => w.StartsWith("good", StringComparison.Ordinal));
        Assert.StartsWith("good/a: ", packWarning); // loader warnings already carry the pack id: not prefixed twice
        Assert.DoesNotContain("good: good", packWarning);
    }

    [Fact]
    public void Save_Success_ReturnsNull_AndKeepsSettings()
    {
        var store = new FakeStore();
        var svc = AppServices.Load(BuiltIn, User, store);
        var s = new UserSettings { UseScryfallImages = true };
        Assert.Null(svc.Save(s));
        Assert.Same(s, store.Saved);
        Assert.Same(s, svc.Settings);
    }

    [Fact]
    public void Save_IOError_ReturnsMessage()
    {
        var svc = AppServices.Load(BuiltIn, User, new FakeStore(saveError: new IOException("disk full")));
        var s = new UserSettings { UseScryfallImages = true };
        Assert.Equal("Settings couldn't be saved: disk full", svc.Save(s));
        Assert.Same(s, svc.Settings);
    }

    [Fact]
    public void Save_Unauthorized_ReturnsMessage()
    {
        var svc = AppServices.Load(BuiltIn, User, new FakeStore(saveError: new UnauthorizedAccessException("read-only")));
        Assert.Equal("Settings couldn't be saved: read-only", svc.Save(new UserSettings()));
    }

    [Fact]
    public void Reload_AfterSuccessfulSave_DropsTheSettingsResetWarning()
    {
        WritePack(BuiltIn, "one", Pack("one"));
        var store = new FakeStore(warning: "settings were reset");
        var svc = AppServices.Load(BuiltIn, User, store);
        Assert.Equal("settings were reset", Assert.Single(svc.StartupWarnings));

        Assert.Null(svc.Save(new UserSettings()));
        svc.Reload();

        Assert.Empty(svc.StartupWarnings);
    }

    [Fact]
    public void Reload_PicksUpNewPacks()
    {
        WritePack(BuiltIn, "one", Pack("one"));
        var svc = AppServices.Load(BuiltIn, User, new FakeStore());
        Assert.Single(svc.Catalog.Packs);
        WritePack(User, "two", Pack("two"));
        svc.Reload();
        Assert.Equal(2, svc.Catalog.Packs.Count);
    }

    [Theory]
    [InlineData("good", "good/a: bad kind", "good/a: bad kind")]
    [InlineData("good", "good: option #0: missing id", "good: option #0: missing id")]
    [InlineData("good", "goodies/a: other", "good: goodies/a: other")]
    [InlineData("good", "good", "good: good")]
    public void QualifyWarning_PrefixesUnlessAlreadyQualified(string id, string warning, string expected) =>
        Assert.Equal(expected, AppServices.QualifyWarning(id, warning));

    private sealed class ThrowingLauncher : ILauncher
    {
        public Task<bool> LaunchUriAsync(Uri uri) => throw new InvalidOperationException("launcher failed");

        public Task<bool> LaunchFileAsync(IStorageItem storageItem) => throw new InvalidOperationException("launcher failed");
    }

    [Fact]
    public async Task LauncherLinkOpener_NullTopLevel_ReturnsFalse()
    {
        var opener = new LauncherLinkOpener(() => null);

        Assert.False(await opener.OpenAsync(new Uri("https://example.com")));
        Assert.False(await opener.OpenFolderAsync(Path.GetTempPath()));
    }

    [Fact]
    public async Task LauncherLinkOpener_ThrowingTopLevelProvider_ReturnsFalse()
    {
        var opener = new LauncherLinkOpener(() => throw new InvalidOperationException("no window yet"));

        Assert.False(await opener.OpenAsync(new Uri("https://example.com")));
        Assert.False(await opener.OpenFolderAsync(Path.GetTempPath()));
    }

    [Fact]
    public async Task LauncherLinkOpener_ThrowingLauncher_ReturnsFalse()
    {
        var opener = new LauncherLinkOpener(() => new ThrowingLauncher(), useLauncherProvider: true);

        Assert.False(await opener.OpenAsync(new Uri("https://example.com")));
        Assert.False(await opener.OpenFolderAsync(Path.GetTempPath()));
    }
}
