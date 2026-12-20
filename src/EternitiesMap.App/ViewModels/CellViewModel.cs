using CommunityToolkit.Mvvm.ComponentModel;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Geometry;

namespace EternitiesMap.App.ViewModels;

public sealed partial class CellViewModel(Coord coord) : ObservableObject
{
    public Coord Coord { get; } = coord;

    [ObservableProperty] private IReadOnlyList<CardDef> _cards = [];
    [ObservableProperty] private IReadOnlyList<object> _images = [];
    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private bool _isTarget;
    [ObservableProperty] private bool _isHellrideTarget;
    [ObservableProperty] private bool _isPhenomenon;
    [ObservableProperty] private string? _badge;
}
