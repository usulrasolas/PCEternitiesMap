using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Geometry;

namespace EternitiesMap.Core.State;

/// <summary>
/// A planeswalk suspended while a phenomenon resolves. <paramref name="DrawsLeft"/> bounds the redraw chain
/// (Official hellride: the deck size when the hellride began, minus draws so far; OnMap walk into a phenomenon:
/// the deck size before it joined the deck, minus draws so far).
/// <paramref name="EarlierPhenomena"/> are the phenomena already met on this walk before <paramref name="Phenomenon"/>
/// (redraw chain); null when there were none.
/// </summary>
internal sealed record WalkInProgress(
    Coord Target, bool Hellride, CardDef? Phenomenon, int DrawsLeft = 0, IReadOnlyList<CardDef>? EarlierPhenomena = null);
