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
        // The standard options' own labels are English data the loader compares against; what is shown is translated.
        Label = option.Id switch
        {
            StandardPackOptions.IncludePlanesId => Strings.CardSets_IncludePlanes,
            StandardPackOptions.IncludePhenomenaId => Strings.CardSets_IncludePhenomena,
            _ => option.Label,
        };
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
        : !_packEnabled ? Strings.CardSets_TurnOnFirst
        : _parent is { } parent ? string.Format(Strings.CardSets_TurnOnParent, parent.Label)
        : Strings.CardSets_TurnOnFirst;

    /// <summary>False when the pack is off or an ancestor option is off; a disabled checkbox cannot be toggled.</summary>
    [ObservableProperty]
    private bool _isEnabled = true;

    partial void OnIsEnabledChanged(bool value) => OnPropertyChanged(nameof(DisabledReason));

    internal IReadOnlyList<PackOptionItemViewModel> Children => _children;

    internal void SetParent(PackOptionItemViewModel parent) => _parent = parent;
    internal void AddChild(PackOptionItemViewModel child) => _children.Add(child);

    internal bool IsDescendantOf(string optionId)
    {
        var visited = new HashSet<PackOptionItemViewModel>();
        for (var p = _parent; p is not null && visited.Add(p); p = p._parent)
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
        var visited = new HashSet<PackOptionItemViewModel>();
        var stack = new Stack<(PackOptionItemViewModel Node, int Depth)>();
        stack.Push((this, depth));
        while (stack.Count > 0)
        {
            var (node, d) = stack.Pop();
            if (!visited.Add(node)) continue;
            node.Depth = d;
            node.OnPropertyChanged(nameof(Depth));
            node.OnPropertyChanged(nameof(Indent));
            for (var i = node._children.Count - 1; i >= 0; i--) stack.Push((node._children[i], d + 1));
        }
    }

    internal void RefreshEnabled()
    {
        var visited = new HashSet<PackOptionItemViewModel>();
        var stack = new Stack<PackOptionItemViewModel>();
        stack.Push(this);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (!visited.Add(node)) continue;
            var wasEnabled = node.IsEnabled;
            var wasReason = node.DisabledReason;
            node.IsEnabled = node._packEnabled && (node._parent is null || (node._parent.IsEnabled && node._parent.IsOn));
            if (node.IsEnabled == wasEnabled && node.DisabledReason != wasReason) node.OnPropertyChanged(nameof(DisabledReason));
            for (var i = node._children.Count - 1; i >= 0; i--) stack.Push(node._children[i]);
        }
    }
}
