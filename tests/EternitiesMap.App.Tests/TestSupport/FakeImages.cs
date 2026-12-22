using EternitiesMap.App.Services;
using EternitiesMap.Core.Cards;

namespace EternitiesMap.App.Tests.TestSupport;

/// <summary>Returns "img:" + card id, so tests can see which card an image belongs to.</summary>
/// <param name="placeholderFor">Card ids whose image counts as the placeholder.</param>
internal sealed class FakeImages(params string[] placeholderFor) : IImageSource
{
    public object Get(CardDef card) => "img:" + card.Id;

    public bool IsPlaceholder(object image) => placeholderFor.Any(id => Equals(image, "img:" + id));

    public event Action<string>? ImageChanged;

    public void RaiseImageChanged(string cardId) => ImageChanged?.Invoke(cardId);
}
