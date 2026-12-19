using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Geometry;

namespace EternitiesMap.Core.Events;

public abstract record GameEvent;

public sealed record PlaneRevealed(CardDef Card, Coord At) : GameEvent;
public sealed record Planeswalked(IReadOnlyList<CardDef> To, bool Hellride) : GameEvent;
public sealed record PhenomenonEncountered(CardDef Card) : GameEvent;
public sealed record CountersChanged(CardDef Card, int From, int To) : GameEvent;
public sealed record CountersReset(CardDef Card, string Reason) : GameEvent;
public sealed record CardsReturned(IReadOnlyList<CardDef> Cards) : GameEvent;
public sealed record DeckShuffled : GameEvent;
public sealed record ForcedPlaneswalk(CardDef Source, string Message) : GameEvent;
public sealed record Reminder(CardDef Source, string Text, bool MustAcknowledge) : GameEvent;
public sealed record ChaosRolled(CardDef Card, bool Automated) : GameEvent;
public sealed record TurnAdvanced(string Player, bool Extra) : GameEvent;
public sealed record PlayerRemoved(string Player) : GameEvent;
public sealed record UndoPerformed : GameEvent;
