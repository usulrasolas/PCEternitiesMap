using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Geometry;

namespace EternitiesMap.Core.Events;

public abstract record GameEvent;

public sealed record PlaneRevealed(CardDef Card, Coord At) : GameEvent;
/// <summary><paramref name="Step"/> is the walk's target, relative to the planes left behind.</summary>
public sealed record Planeswalked(IReadOnlyList<CardDef> To, bool Hellride, Coord Step = default) : GameEvent;
public sealed record PhenomenonEncountered(CardDef Card) : GameEvent;
public sealed record CountersChanged(CardDef Card, int From, int To) : GameEvent;
public sealed record CountersReset(CardDef Card, string Reason) : GameEvent;
/// <summary><paramref name="Distant"/> is false when a merged planeswalk returned the target's card.</summary>
public sealed record CardsReturned(IReadOnlyList<CardDef> Cards, bool Distant = true) : GameEvent;
public sealed record DeckShuffled : GameEvent;
/// <summary>The action drew the last card of the planar deck (reported once each time it becomes empty).</summary>
public sealed record DeckEmptied : GameEvent;
public sealed record ForcedPlaneswalk(CardDef Source, string Message) : GameEvent;
public sealed record Reminder(CardDef Source, string Text, bool MustAcknowledge) : GameEvent;
public sealed record ChaosRolled(CardDef Card, bool Automated) : GameEvent;
public sealed record TurnAdvanced(string Player, bool Extra) : GameEvent;
public sealed record PlayerRemoved(string Player) : GameEvent;
public sealed record ExtraTurnGranted(string Player) : GameEvent;
public sealed record ActivePlayerSet(string Player) : GameEvent;
/// <summary>A card was put on top of (<paramref name="ToTop"/>) or under the planar deck by a choice.</summary>
public sealed record CardMovedInDeck(CardDef Card, bool ToTop) : GameEvent;
public sealed record WalkCancelled : GameEvent;
/// <summary><paramref name="Description"/> names the undone action, e.g. "Planeswalk" or "Chaos".</summary>
public sealed record UndoPerformed(string Description) : GameEvent;
