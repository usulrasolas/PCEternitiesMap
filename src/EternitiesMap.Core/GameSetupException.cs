namespace EternitiesMap.Core;

/// <summary>
/// A game can't be created from what it was given (settings out of range, duplicate or invalid cards, bad player
/// names); <see cref="Exception.Message"/> is fit to show to the player. Deliberately not an
/// <see cref="ArgumentException"/>: callers catch this type alone, so an ArgumentOutOfRangeException or
/// ArgumentNullException from a bug in the engine is never mistaken for a setup problem.
/// </summary>
public sealed class GameSetupException(string message) : Exception(message);
