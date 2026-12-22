using CommunityToolkit.Mvvm.ComponentModel;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Geometry;

namespace EternitiesMap.App.ViewModels;

public sealed partial class CellViewModel(Coord coord) : ObservableObject
{
    public Coord Coord { get; } = coord;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private IReadOnlyList<CardDef> _cards = [];

    /// <summary>Screen-reader name: the card name(s) on the cell, or "Empty slot".</summary>
    public string AccessibleName => Cards.Count == 0 ? "Empty slot" : string.Join(", ", Cards.Select(c => c.Name));
    [ObservableProperty] private IReadOnlyList<object> _images = [];
    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private bool _isTarget;
    [ObservableProperty] private bool _isHellrideTarget;
    [ObservableProperty] private bool _isPhenomenon;
    [ObservableProperty] private string? _badge;

    /// <summary>The cards with their images, for the view (two side by side when merged).</summary>
    [ObservableProperty] private IReadOnlyList<CardTile> _tiles = [];

    /// <summary>True for every non-target cell while a planeswalk target is being chosen.</summary>
    [ObservableProperty] private bool _isDimmed;

    /// <summary>True for the target selected with the arrow keys (Enter walks there).</summary>
    [ObservableProperty] private bool _isKeyboardTarget;
}
