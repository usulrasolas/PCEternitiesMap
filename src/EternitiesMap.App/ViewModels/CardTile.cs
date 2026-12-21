using EternitiesMap.Core.Cards;

namespace EternitiesMap.App.ViewModels;

/// <summary>One card image in a cell; the view draws <see cref="Name"/> over a placeholder image.</summary>
public sealed record CardTile(CardDef Card, object Image, bool IsPlaceholder)
{
    public string Name => Card.Name;
}
