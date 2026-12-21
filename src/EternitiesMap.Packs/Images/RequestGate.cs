namespace EternitiesMap.Packs.Images;

/// <summary>Serialises callers so consecutive requests start at least <c>minInterval</c> apart.</summary>
public sealed class RequestGate(TimeSpan minInterval, TimeProvider time)
{
    private readonly SemaphoreSlim _turn = new(1, 1);
    private readonly object _lock = new();
    private DateTimeOffset _nextAllowed = DateTimeOffset.MinValue;

    public async Task WaitAsync(CancellationToken ct)
    {
        await _turn.WaitAsync(ct).ConfigureAwait(false);
        try { await WaitUntilAllowedAsync(ct).ConfigureAwait(false); }
        finally { _turn.Release(); }
    }

    /// <summary>
    /// Runs <paramref name="action"/> while holding the gate, so its request actually starts at least
    /// <c>minInterval</c> after the previous one and no later caller slips in between.
    /// </summary>
    public async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken ct)
    {
        await _turn.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await WaitUntilAllowedAsync(ct).ConfigureAwait(false);
            return await action(ct).ConfigureAwait(false);
        }
        finally { _turn.Release(); }
    }

    private async Task WaitUntilAllowedAsync(CancellationToken ct)
    {
        while (true)
        {
            TimeSpan wait;
            lock (_lock) wait = _nextAllowed - time.GetUtcNow();
            if (wait <= TimeSpan.Zero) break;
            // Re-check after the delay: a Pause() may have moved _nextAllowed meanwhile.
            await Task.Delay(wait, time, ct).ConfigureAwait(false);
        }
        lock (_lock) _nextAllowed = DateTimeOffset.Compare(_nextAllowed, time.GetUtcNow() + minInterval) > 0
            ? _nextAllowed : time.GetUtcNow() + minInterval;
    }

    /// <summary>Delays the next request by an extra <paramref name="extra"/> (used after HTTP 429).</summary>
    public void Pause(TimeSpan extra)
    {
        lock (_lock)
        {
            var now = time.GetUtcNow();
            _nextAllowed = (_nextAllowed > now ? _nextAllowed : now) + extra;
        }
    }
}
