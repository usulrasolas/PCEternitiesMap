using EternitiesMap.App.ViewModels;
using EternitiesMap.Core.Behaviours;
using EternitiesMap.Packs;
using EternitiesMap.Packs.Loading;
using EternitiesMap.Packs.Manifest;
using EternitiesMap.Packs.Settings;

namespace EternitiesMap.App.Tests.ViewModels;

public sealed class PackItemViewModelTests
{
    private static PackSettingDecl IntSetting(int? min, int? max, string @default = "3") =>
        new("count", "How many", PackSettingType.Int, @default, min, max);

    [Fact]
    public void Setting_IntValue_RoundsToInteger_AndRefreshesDisplayedValue()
    {
        var settings = new UserSettings();
        var updates = 0;
        SettingsUpdate update = change =>
        {
            updates++;
            settings = change(settings);
        };
        var vm = new PackSettingItemViewModel("pack", IntSetting(1, 5), "3", update);

        vm.IntValue = 2.6m;

        Assert.Equal(3m, vm.IntValue);
        Assert.Equal("3", settings.PackSettings["pack/count"]);
        Assert.Equal(1, updates); // no re-entrant save from normalising the value

        vm.IntValue = 9m;

        Assert.Equal(5m, vm.IntValue);
        Assert.Equal("5", settings.PackSettings["pack/count"]);
        Assert.Equal(2, updates);
    }

    [Fact]
    public void Setting_InitialValue_IsClampedAndRounded_WithoutSavingOnLoad()
    {
        var updates = 0;
        SettingsUpdate update = _ => updates++;
        var vm = new PackSettingItemViewModel("pack", IntSetting(1, 5), "9", update);
        Assert.Equal(5m, vm.IntValue);

        var fractional = new PackSettingItemViewModel("pack", IntSetting(1, 5), "2.6", update);
        Assert.Equal(3m, fractional.IntValue);
        Assert.Equal(0, updates);
    }

    [Fact]
    public void PackItem_DeepOptionChain_IsBuiltAndToggledWithoutStackOverflow()
    {
        const int count = 5000;
        var options = Enumerable.Range(0, count)
            .Select(i => new PackOption($"o{i}", $"Option {i}", true, i == 0 ? null : $"o{i - 1}"))
            .ToList();
        var manifest = new PackManifest(1, "deep", "Deep pack", null, true, options, [], []);
        var pack = new LoadedPack(manifest, "built-in", "deep", [], [], new Dictionary<string, string>());
        var entry = new CatalogEntry(pack, false);
        var saved = new UserSettings();
        var catalog = PackCatalog.Load(new EmptySource("built-in"), new EmptySource("user"), BehaviourRegistry.CreateDefault());
        var resolved = new ResolvedPackSettings(catalog, saved);

        var vm = new PackItemViewModel(entry, saved, resolved, _ => { });

        Assert.Equal(count, vm.Options.Count);
        Assert.Equal(("o0", 0), (vm.Options[0].Id, vm.Options[0].Depth));
        Assert.Equal(("o4999", count - 1), (vm.Options[^1].Id, vm.Options[^1].Depth));
        Assert.True(vm.Options.All(o => !o.IsEnabled)); // no catalog entry for the synthetic pack: off initially

        vm.Enabled = true;
        Assert.True(vm.Options.All(o => o.IsEnabled));
        vm.Enabled = false;
        Assert.True(vm.Options.All(o => !o.IsEnabled));
        vm.Enabled = true;
        Assert.True(vm.Options.All(o => o.IsEnabled));

        var middle = vm.Options[2500];
        middle.IsOn = false;
        Assert.True(middle.IsEnabled);
        Assert.False(vm.Options[2501].IsEnabled);
        Assert.False(vm.Options[^1].IsEnabled);
        middle.IsOn = true;
        Assert.True(vm.Options[^1].IsEnabled);
    }

    [Fact]
    public void PackOption_CyclicParentLinks_TraversalsStayFinite()
    {
        var a = new PackOptionItemViewModel("p", new PackOption("a", "A", true), true, _ => { });
        var b = new PackOptionItemViewModel("p", new PackOption("b", "B", true), true, _ => { });
        a.SetParent(b);
        b.SetParent(a);
        a.AddChild(b);
        b.AddChild(a);
        a.SetPackEnabled(true);
        b.SetPackEnabled(true);

        a.UpdateDepth(0);
        a.RefreshEnabled();

        Assert.True(a.IsDescendantOf("a") || a.IsDescendantOf("b")); // terminates despite the cycle
        Assert.True(a.Depth >= 0);
    }

    private sealed class EmptySource(string name) : IPackSource
    {
        public string Name { get; } = name;
        public IEnumerable<string> PackFolders() => [];
        public string? ReadText(string folder, string relativePath) => null;
        public bool FileExists(string folder, string relativePath) => false;
        public IEnumerable<string> ListFiles(string folder) => [];
        public string? FullPath(string folder, string relativePath) => null;
    }
}
