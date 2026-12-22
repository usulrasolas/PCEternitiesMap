using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using EternitiesMap.Packs.Manifest;

namespace EternitiesMap.App.ViewModels;

/// <summary>
/// A pack option shown as an indented checkbox; toggling saves "packId/optionId". A child option is disabled
/// while its parent chain or the pack itself is off, keeping its saved checked state for when it is re-enabled.
/// </summary>
public sealed partial class PackOptionItemViewModel : ViewModelBase
{
    private readonly string _key;
    private readonly SettingsUpdate _update;
    private readonly List<PackOptionItemViewModel> _children = [];
    private PackOptionItemViewModel? _parent;
    private bool _packEnabled;
    private bool _isOn;

    public PackOptionItemViewModel(string packId, PackOption option, bool isOn, SettingsUpdate update, int depth = 0)
    {
        Id = option.Id;
        Label = option.Label;
        ParentId = option.Parent;
        Depth = depth;
        _key = packId + "/" + option.Id;
        _isOn = isOn;
        _update = update;
    }

    public string Id { get; }
    public string Label { get; }
    public string? ParentId { get; }
    public int Depth { get; private set; }
    public Thickness Indent => new(Depth * 24, 0, 0, 0);
    public bool HasParent => _parent is not null;

    /// <summary>The option's own saved/declared value, preserved even while disabled.</summary>
    public bool IsOn
    {
        get => _isOn;
        set
        {
            if (!SetProperty(ref _isOn, value)) return;
            _update(s => s with { Options = SettingsMaps.With(s.Options, _key, value) });
            RefreshEnabled();
        }
    }

    /// <summary>Why the checkbox is disabled: null when it can be toggled, else what to turn on first.</summary>
    public string? DisabledReason =>
        IsEnabled ? null
        : !_packEnabled ? "Turn on this card set first"
        : _parent is { } parent ? $"Turn on \"{parent.Label}\" first"
        : "Turn on this card set first";

    /// <summary>False when the pack is off or an ancestor option is off; a disabled checkbox cannot be toggled.</summary>
    [ObservableProperty]
    private bool _isEnabled = true;

    partial void OnIsEnabledChanged(bool value) => OnPropertyChanged(nameof(DisabledReason));

    internal IReadOnlyList<PackOptionItemViewModel> Children => _children;

    internal void SetParent(PackOptionItemViewModel parent) => _parent = parent;
    internal void AddChild(PackOptionItemViewModel child) => _children.Add(child);

    internal bool IsDescendantOf(string optionId)
    {
        for (var p = _parent; p is not null; p = p._parent)
            if (p.Id == optionId) return true;
        return false;
    }

    internal void SetPackEnabled(bool enabled)
    {
        if (_packEnabled == enabled) return;
        _packEnabled = enabled;
        OnPropertyChanged(nameof(DisabledReason));
    }

    internal void UpdateDepth(int depth)
    {
        Depth = depth;
        OnPropertyChanged(nameof(Depth));
        OnPropertyChanged(nameof(Indent));
        foreach (var child in _children) child.UpdateDepth(depth + 1);
    }

    internal void RefreshEnabled()
    {
        var wasEnabled = IsEnabled;
        var wasReason = DisabledReason;
        IsEnabled = _packEnabled && (_parent is null || (_parent.IsEnabled && _parent.IsOn));
        if (IsEnabled == wasEnabled && DisabledReason != wasReason) OnPropertyChanged(nameof(DisabledReason));
        foreach (var child in _children) child.RefreshEnabled();
    }
}
