using EternitiesMap.App.Services;
using EternitiesMap.Core.Cards;

namespace EternitiesMap.App.Tests.TestSupport;

/// <summary>Returns "img:" + card id, so tests can see which card an image belongs to.</summary>
internal sealed class FakeImages : IImageSource
{
    public object Get(CardDef card) => "img:" + card.Id;
}
