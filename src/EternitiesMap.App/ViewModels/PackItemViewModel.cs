using CommunityToolkit.Mvvm.ComponentModel;
using EternitiesMap.App.Presentation;
using EternitiesMap.Packs;
using EternitiesMap.Packs.Manifest;
using EternitiesMap.Packs.Settings;

namespace EternitiesMap.App.ViewModels;

/// <summary>One card set in the "Card sets" tab: enable switch, description, override badge, warnings, options and settings.</summary>
public sealed partial class PackItemViewModel : ViewModelBase
{
    private readonly SettingsUpdate _update;
    private readonly bool _defaultEnabled;
    private bool _toggled;

    public PackItemViewModel(CatalogEntry entry, UserSettings saved, ResolvedPackSettings resolved, SettingsUpdate update)
    {
        var m = entry.Pack.Manifest;
        Id = m.Id;
        Name = m.Name;
        Description = string.IsNullOrWhiteSpace(m.Description) ? null : m.Description;
        Overridden = entry.OverridesBuiltIn;
        Warnings = entry.Pack.Warnings;
        _update = update;
        _enabled = resolved.IsPackEnabled(Id);
        _toggled = saved.PackEnabled.ContainsKey(Id);
        _defaultEnabled = m.DefaultEnabled;

        var options = m.Options.Select(o => new PackOptionItemViewModel(Id, o,
            saved.Options.TryGetValue(Id + "/" + o.Id, out var on) ? on : o.Default, update)).ToList();
        var byId = options.ToDictionary(o => o.Id, StringComparer.Ordinal);
        foreach (var option in options)
        {
            if (option.ParentId is not { } parentId || !byId.TryGetValue(parentId, out var parent)) continue;
            if (ReferenceEquals(parent, option) || parent.IsDescendantOf(option.Id)) continue; // defensive cycle guard
            option.SetParent(parent);
            parent.AddChild(option);
        }
        foreach (var option in options) option.SetPackEnabled(_enabled);
        foreach (var option in options.Where(o => !o.HasParent)) option.UpdateDepth(0);
        foreach (var option in options.Where(o => !o.HasParent)) option.RefreshEnabled();

        // Depth-first: each option is immediately followed by its subtree; roots keep manifest order.
        // Iterative so a very deep option chain cannot overflow the stack; visited keeps cycles finite.
        var ordered = new List<PackOptionItemViewModel>(options.Count);
        var visited = new HashSet<PackOptionItemViewModel>();
        var stack = new Stack<PackOptionItemViewModel>();
        void AddSubtree(PackOptionItemViewModel root)
        {
            stack.Push(root);
            while (stack.Count > 0)
            {
                var option = stack.Pop();
                if (!visited.Add(option)) continue;
                ordered.Add(option);
                for (var i = option.Children.Count - 1; i >= 0; i--) stack.Push(option.Children[i]);
            }
        }
        foreach (var option in options.Where(o => !o.HasParent)) AddSubtree(option);
        foreach (var option in options) AddSubtree(option); // defensive: never drop an option in an unexpected cycle
        Options = ordered;

        Settings = m.Settings.Where(s => s.Type != PackSettingType.Unknown)
            .Select(s => new PackSettingItemViewModel(Id, s, resolved.Get(Id, s.Id), update, _enabled)).ToList();
    }

    public string Id { get; }
    public string Name { get; }
    public string? Description { get; }

    /// <summary>A pack in the user's mods folder replaces the built-in pack with this id.</summary>
    public bool Overridden { get; }

    /// <summary>"Turn on to use your version": an override that is off by default and was never switched.</summary>
    public bool ShowOverrideHint => Overridden && !_defaultEnabled && !_toggled;

    public IReadOnlyList<string> Warnings { get; }
    public bool HasWarnings => Warnings.Count > 0;
    public string WarningsHeader => Plural.Format(Warnings.Count, Strings.CardSets_Warnings_One, Strings.CardSets_Warnings_Other);
    public IReadOnlyList<PackOptionItemViewModel> Options { get; }
    public IReadOnlyList<PackSettingItemViewModel> Settings { get; }

    [ObservableProperty]
    private bool _enabled;

    partial void OnEnabledChanged(bool value)
    {
        _toggled = true;
        OnPropertyChanged(nameof(ShowOverrideHint));
        foreach (var option in Options) option.SetPackEnabled(value);
        foreach (var option in Options.Where(o => !o.HasParent)) option.RefreshEnabled();
        foreach (var setting in Settings) setting.IsEnabled = value;
        _update(s => s with { PackEnabled = SettingsMaps.With(s.PackEnabled, Id, value) });
    }
}
