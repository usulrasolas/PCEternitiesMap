using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Geometry;

namespace EternitiesMap.Core.State;

/// <summary>
/// A planeswalk suspended while a phenomenon resolves. <paramref name="DrawsLeft"/> bounds the
/// Official-mode hellride redraws (the deck size when the hellride began, minus draws so far).
/// </summary>
internal sealed record WalkInProgress(Coord Target, bool Hellride, CardDef? Phenomenon, int DrawsLeft = 0);
