using CommunityToolkit.Mvvm.ComponentModel;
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
        Options = m.Options.Select(o => new PackOptionItemViewModel(Id, o, resolved.IsOptionOn(Id, o.Id), update)).ToList();
        Settings = m.Settings.Where(s => s.Type != PackSettingType.Unknown)
            .Select(s => new PackSettingItemViewModel(Id, s, resolved.Get(Id, s.Id), update)).ToList();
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
    public string WarningsHeader => Warnings.Count == 1 ? "1 warning" : $"{Warnings.Count} warnings";
    public IReadOnlyList<PackOptionItemViewModel> Options { get; }
    public IReadOnlyList<PackSettingItemViewModel> Settings { get; }

    [ObservableProperty]
    private bool _enabled;

    partial void OnEnabledChanged(bool value)
    {
        _toggled = true;
        OnPropertyChanged(nameof(ShowOverrideHint));
        _update(s => s with { PackEnabled = SettingsMaps.With(s.PackEnabled, Id, value) });
    }
}
