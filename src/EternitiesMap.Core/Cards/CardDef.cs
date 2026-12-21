namespace EternitiesMap.Core.Cards;

public sealed record CardDef(
    string Id,
    string Name,
    CardKind Kind,
    string? CounterName,
    IReadOnlyList<BehaviourDef> Behaviours,
    string? ImagePath = null,
    string? ScryfallId = null)
{
    /// <summary>Text before the first ':' of <see cref="Id"/>.</summary>
    public string PackId
    {
        get
        {
            var i = Id.IndexOf(':');
            return i < 0 ? Id : Id[..i];
        }
    }
}
