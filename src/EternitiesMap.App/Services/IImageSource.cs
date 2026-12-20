using EternitiesMap.Core.Cards;

namespace EternitiesMap.App.Services;

/// <summary>Gives the image for a card; at runtime the returned object is an Avalonia <c>IImage</c>.</summary>
public interface IImageSource
{
    object Get(CardDef card);
}
