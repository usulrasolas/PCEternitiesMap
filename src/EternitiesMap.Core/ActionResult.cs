using EternitiesMap.Core.Events;

namespace EternitiesMap.Core;

public sealed record ActionResult(bool Ok, string? Reason, IReadOnlyList<GameEvent> Events)
{
    public static ActionResult Refused(string reason) => new(false, reason, []);
}
