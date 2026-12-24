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

    /// <summary>
    /// Screen-reader name: the card name(s) on the cell (or "Empty slot"), then what the glow and badge show
    /// sighted players: the current plane, a walk or hellride target, and the counters.
    /// </summary>
    public string AccessibleName
    {
        get
        {
            var parts = new List<string> { Cards.Count == 0 ? "Empty slot" : string.Join(" and ", Cards.Select(SpokenName)) };
            if (IsPhenomenon) parts.Add("phenomenon");
            if (IsActive) parts.Add("current plane");
            if (IsTarget) parts.Add("walk target");
            if (IsHellrideTarget) parts.Add("hellride target");
            if (Badge is { } badge) parts.Add(badge);
            return string.Join(", ", parts);
        }
    }

    /// <summary>A card the engine switched off is announced as its stand-in, with the card it replaces.</summary>
    private string SpokenName(CardDef card) =>
        Tiles.FirstOrDefault(t => t.Card.Id == card.Id)?.StandIn is { } standIn
            ? $"{standIn.Name}, error card replacing {card.Name}"
            : card.Name;

    [ObservableProperty] private IReadOnlyList<object> _images = [];
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AccessibleName))] private bool _isActive;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AccessibleName))] private bool _isTarget;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AccessibleName))] private bool _isHellrideTarget;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AccessibleName))] private bool _isPhenomenon;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AccessibleName))] private string? _badge;

    /// <summary>The cards with their images, for the view (two side by side when merged).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AccessibleName))] private IReadOnlyList<CardTile> _tiles = [];

    /// <summary>True for every non-target cell while a planeswalk target is being chosen.</summary>
    [ObservableProperty] private bool _isDimmed;

    /// <summary>True for the target selected with the arrow keys (Enter walks there).</summary>
    [ObservableProperty] private bool _isKeyboardTarget;
}
