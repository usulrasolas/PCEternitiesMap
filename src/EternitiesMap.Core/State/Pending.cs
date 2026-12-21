using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Geometry;

namespace EternitiesMap.Core.State;

public abstract record Pending;

public sealed record ChoosingWalkTarget(IReadOnlyList<Coord> Targets, IReadOnlyList<Coord> HellrideTargets) : Pending;
/// <summary>Choice: "continue". <see cref="Revealed"/> planes, when any, become the walk's destination (merge).</summary>
public sealed record AcknowledgePhenomenon(CardDef Phenomenon, IReadOnlyList<CardDef> Revealed) : Pending;
/// <summary>Choice: card Id.</summary>
public sealed record PickOne(CardDef Source, string Purpose, IReadOnlyList<CardDef> Options) : Pending;
/// <summary>Choice: "done".</summary>
public sealed record RevealResolve(CardDef Source, IReadOnlyList<CardDef> Cards) : Pending;
/// <summary>Choice: "top" or "bottom".</summary>
public sealed record ScryTop(CardDef Source, CardDef Card) : Pending;
