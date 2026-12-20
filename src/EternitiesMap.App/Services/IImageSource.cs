using EternitiesMap.Core.Cards;

namespace EternitiesMap.App.Services;

/// <summary>Gives the image for a card; at runtime the returned object is an Avalonia <c>IImage</c>.</summary>
public interface IImageSource
{
    object Get(CardDef card);

    /// <summary>True when <paramref name="image"/> is the stand-in for a card without a usable image (the view then draws the name).</summary>
    bool IsPlaceholder(object image) => false;
}
