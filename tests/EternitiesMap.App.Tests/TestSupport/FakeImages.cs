using EternitiesMap.App.Services;
using EternitiesMap.Core.Cards;

namespace EternitiesMap.App.Tests.TestSupport;

/// <summary>Returns "img:" + card id, so tests can see which card an image belongs to.</summary>
/// <param name="placeholderFor">Card ids whose image counts as the placeholder.</param>
internal sealed class FakeImages(params string[] placeholderFor) : IImageSource
{
    /// <summary>A copy of every keep set passed to <see cref="ReleaseUnused"/>, oldest first.</summary>
    public List<IReadOnlySet<string>> KeepSets { get; } = [];

    public IReadOnlySet<string>? LastKeepSet => KeepSets.Count == 0 ? null : KeepSets[^1];

    public object Get(CardDef card) => "img:" + card.Id;

    public bool IsPlaceholder(object image) => placeholderFor.Any(id => Equals(image, "img:" + id));

    public event Action<string>? ImageChanged;

    public void RaiseImageChanged(string cardId) => ImageChanged?.Invoke(cardId);

    public void ReleaseUnused(IReadOnlySet<string> keepIds) => KeepSets.Add(new HashSet<string>(keepIds, StringComparer.Ordinal));
}
