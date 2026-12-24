namespace EternitiesMap.Packs.Images;

/// <summary>
/// Serialises callers so consecutive requests start at least <c>minInterval</c> apart, and a request run through
/// <see cref="RunAsync{T}"/> is also followed by <c>minInterval</c> of quiet after it ends. Intervals are measured on the
/// monotonic <see cref="TimeProvider.GetTimestamp"/> clock, so a wall-clock change (NTP correction, manual change,
/// VM resume) can neither stall the queue nor void a pending pause.
/// </summary>
public sealed class RequestGate(TimeSpan minInterval, TimeProvider time)
{
    private readonly SemaphoreSlim _turn = new(1, 1);
    private readonly object _lock = new();
    /// <summary>Monotonic timestamp before which no request may start; null = no restriction yet.</summary>
    private long? _nextAllowed;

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
        finally
        {
            // Also count the interval from the end of the request: the next one then starts at least minInterval
            // after this one finished, however long it took to get going or to run. (A longer pause set meanwhile
            // by Pause() is kept.)
            lock (_lock)
            {
                var earliest = time.GetTimestamp() + ToTimestampTicks(minInterval);
                if (_nextAllowed is not { } next || next < earliest) _nextAllowed = earliest;
            }
            _turn.Release();
        }
    }

    private async Task WaitUntilAllowedAsync(CancellationToken ct)
    {
        while (true)
        {
            TimeSpan wait;
            lock (_lock) wait = Remaining(time.GetTimestamp());
            if (wait <= TimeSpan.Zero) break;
            // Re-check after the delay: a Pause() may have moved _nextAllowed meanwhile.
            await Task.Delay(wait, time, ct).ConfigureAwait(false);
        }
        lock (_lock)
        {
            var now = time.GetTimestamp();
            _nextAllowed = Later(now) + ToTimestampTicks(minInterval);
        }
    }

    /// <summary>Delays the next request by an extra <paramref name="extra"/> (used after HTTP 429).</summary>
    public void Pause(TimeSpan extra)
    {
        lock (_lock) _nextAllowed = Later(time.GetTimestamp()) + ToTimestampTicks(extra);
    }

    private TimeSpan Remaining(long now) =>
        _nextAllowed is { } next && next > now ? time.GetElapsedTime(now, next) : TimeSpan.Zero;

    /// <summary>The later of <paramref name="now"/> and the current restriction.</summary>
    private long Later(long now) => _nextAllowed is { } next && next > now ? next : now;

    private long ToTimestampTicks(TimeSpan span) =>
        (long)Math.Ceiling(span.TotalSeconds * time.TimestampFrequency);
}
