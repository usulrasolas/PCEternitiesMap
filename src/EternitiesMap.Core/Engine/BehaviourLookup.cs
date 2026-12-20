using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;

namespace EternitiesMap.Core.Engine;

internal static class BehaviourLookup
{
    /// <summary>The card's behaviours; none when the card is unknown.</summary>
    public static IReadOnlyList<IBehaviour> For(this IReadOnlyDictionary<string, IReadOnlyList<IBehaviour>> behaviours, CardDef card) =>
        behaviours.TryGetValue(card.Id, out var list) ? list : [];
}
