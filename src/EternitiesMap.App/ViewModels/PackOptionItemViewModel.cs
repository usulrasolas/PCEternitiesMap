using CommunityToolkit.Mvvm.ComponentModel;
using EternitiesMap.Packs.Manifest;

namespace EternitiesMap.App.ViewModels;

/// <summary>A pack option shown as an indented checkbox; toggling saves "packId/optionId".</summary>
public sealed partial class PackOptionItemViewModel : ViewModelBase
{
    private readonly string _key;
    private readonly SettingsUpdate _update;

    public PackOptionItemViewModel(string packId, PackOption option, bool isOn, SettingsUpdate update)
    {
        Id = option.Id;
        Label = option.Label;
        _key = packId + "/" + option.Id;
        _isOn = isOn;
        _update = update;
    }

    public string Id { get; }
    public string Label { get; }

    [ObservableProperty]
    private bool _isOn;

    partial void OnIsOnChanged(bool value) => _update(s => s with { Options = SettingsMaps.With(s.Options, _key, value) });
}
