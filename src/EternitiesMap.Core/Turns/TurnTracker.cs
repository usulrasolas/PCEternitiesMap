namespace EternitiesMap.Core.Turns;

/// <summary>Turn order. Read-only to callers; the engine mutates it through <see cref="Game"/> actions.</summary>
public sealed class TurnTracker
{
    private readonly List<string> _players;

    internal TurnTracker(IEnumerable<string> players)
    {
        _players = [.. players];
        Active = _players[0];
    }

    private TurnTracker(TurnTracker other)
    {
        _players = [.. other._players];
        Active = other.Active;
        NextOverride = other.NextOverride;
    }

    /// <summary>Snapshot of the players in order. Later roster changes do not affect it.</summary>
    public IReadOnlyList<string> Players => Array.AsReadOnly(_players.ToArray());
    public string Active { get; private set; }

    /// <summary>The player who takes the next turn instead of the normal order (set by an extra turn).</summary>
    public string? NextOverride { get; private set; }

    public TurnTracker Clone() => new(this);

    /// <summary>Returns the stored name matching <paramref name="player"/> (trimmed, case-insensitive), or null when unknown.</summary>
    public string? Resolve(string? player)
    {
        var trimmed = player?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return null;
        foreach (var p in _players)
            if (string.Equals(p, trimmed, StringComparison.OrdinalIgnoreCase)) return p;
        return null;
    }

    internal bool Contains(string player) => Resolve(player) is not null;

    internal void SetOverride(string player) => NextOverride = Resolve(player) ?? player;

    internal void SetActive(string player) => Active = Resolve(player) ?? player;

    /// <summary>Advances to the override or the next player in order; returns true when the override was used.</summary>
    internal bool Advance()
    {
        var extra = NextOverride is not null;
        Active = NextOverride ?? _players[(_players.IndexOf(Active) + 1) % _players.Count];
        NextOverride = null;
        return extra;
    }

    /// <summary>
    /// Removes <paramref name="player"/>. When they were active, the next turn starts at once: the
    /// override's player when one is set (returns Extra = true), otherwise the next in order.
    /// </summary>
    internal (bool TurnStarted, bool Extra) Remove(string player)
    {
        var canonical = Resolve(player) ?? player;
        var index = _players.IndexOf(canonical);
        _players.RemoveAt(index);
        if (string.Equals(NextOverride, canonical, StringComparison.OrdinalIgnoreCase)) NextOverride = null;
        if (Active != canonical) return (false, false);
        var extra = NextOverride is not null;
        Active = NextOverride ?? _players[index % _players.Count];
        NextOverride = null;
        return (true, extra);
    }
}
