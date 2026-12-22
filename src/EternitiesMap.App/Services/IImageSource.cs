using EternitiesMap.Core.Cards;

namespace EternitiesMap.App.Services;

/// <summary>Gives the image for a card; at runtime the returned object is an Avalonia <c>IImage</c>.</summary>
public interface IImageSource
{
    object Get(CardDef card);

    /// <summary>True when <paramref name="image"/> is the stand-in for a card without a usable image (the view then draws the name).</summary>
    bool IsPlaceholder(object image) => false;

    /// <summary>Raised on the UI thread with a card id whose image changed; <see cref="Get"/> now returns the new one.</summary>
    event Action<string>? ImageChanged;

    /// <summary>A new Scryfall image for <paramref name="scryfallId"/> was saved; cards showing it are reloaded (call on the UI thread).</summary>
    void Invalidate(string scryfallId) { }

    /// <summary>Drops cached images for card ids not in <paramref name="keepIds"/>; implementations may ignore.</summary>
    void ReleaseUnused(IReadOnlySet<string> keepIds) { }
}
