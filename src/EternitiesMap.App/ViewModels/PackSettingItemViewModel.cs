using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using EternitiesMap.Packs.Manifest;

namespace EternitiesMap.App.ViewModels;

/// <summary>A declared pack setting: bool → checkbox, int → numeric up-down within the declared range. Saves "packId/settingId".</summary>
public sealed partial class PackSettingItemViewModel : ViewModelBase
{
    private readonly string _key;
    private readonly SettingsUpdate _update;
    private bool _normalising;

    /// <param name="value">The resolved value text ("true"/"false" or an invariant integer).</param>
    public PackSettingItemViewModel(string packId, PackSettingDecl decl, string? value, SettingsUpdate update,
        bool isEnabled = true)
    {
        Id = decl.Id;
        Label = decl.Label;
        IsBool = decl.Type == PackSettingType.Bool;
        IsInt = decl.Type == PackSettingType.Int;
        Minimum = decl.Min ?? int.MinValue;
        Maximum = decl.Max ?? int.MaxValue;
        _key = packId + "/" + decl.Id;
        _update = update;
        _isEnabled = isEnabled;
        if (IsBool) _boolValue = value == "true";
        if (IsInt && decimal.TryParse(value?.Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var n))
            _intValue = Normalise(n);
    }

    private int Normalise(decimal value) => (int)Math.Clamp(Math.Round(value), Minimum, Maximum);

    /// <summary>False while the owning card set is off; the saved value is kept for when it is enabled again.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisabledReason))]
    private bool _isEnabled;

    /// <summary>Why the setting is disabled: null while the card set is on, else what to turn on first.</summary>
    public string? DisabledReason => IsEnabled ? null : "Turn on this card set first";

    public string Id { get; }
    public string Label { get; }
    public bool IsBool { get; }
    public bool IsInt { get; }
    public decimal Minimum { get; }
    public decimal Maximum { get; }

    [ObservableProperty]
    private bool _boolValue;

    /// <summary>Nullable because NumericUpDown clears to null; a null is not saved.</summary>
    [ObservableProperty]
    private decimal? _intValue;

    partial void OnBoolValueChanged(bool value) => Save(value ? "true" : "false");

    partial void OnIntValueChanged(decimal? value)
    {
        if (_normalising || value is not { } v) return;
        var n = Normalise(v);
        if (IntValue != n)
        {
            _normalising = true;
            try { IntValue = n; }
            finally { _normalising = false; }
        }
        Save(n.ToString(CultureInfo.InvariantCulture));
    }

    private void Save(string text) => _update(s => s with { PackSettings = SettingsMaps.With(s.PackSettings, _key, text) });
}
