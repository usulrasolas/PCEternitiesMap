using EternitiesMap.App.Presentation;
using EternitiesMap.Core.Cards;

namespace EternitiesMap.App.ViewModels;

/// <summary>One card image in a cell; the view draws <see cref="Name"/> over a placeholder image.</summary>
public sealed record CardTile(CardDef Card, object Image, bool IsPlaceholder)
{
    public string Name => Card.Name;

    /// <summary>The error card drawn in place of the image when the engine switched this card off; null otherwise.</summary>
    public ErrorCard? StandIn { get; init; }

    public bool IsStandIn => StandIn is not null;
    public bool ShowsImage => StandIn is null;
    public bool ShowsName => IsPlaceholder && StandIn is null;
}
