namespace EternitiesMap.Packs.Tests.TestSupport;

/// <summary>Manual clock: timers fire only when <see cref="Advance"/> moves time past them.</summary>
internal sealed class FakeTimeProvider : TimeProvider
{
    private readonly object _lock = new();
    private readonly List<FakeTimer> _timers = [];
    private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Epoch = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private TimeSpan _wallClockSkew;

    public override DateTimeOffset GetUtcNow() { lock (_lock) return _now + _wallClockSkew; }

    /// <summary>Monotonic: follows <see cref="Advance"/> only, never <see cref="SkewWallClock"/>.</summary>
    public override long GetTimestamp() { lock (_lock) return (_now - Epoch).Ticks; }

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <summary>Moves the wall clock (as an NTP correction would) without touching timers or the timestamp.</summary>
    public void SkewWallClock(TimeSpan by) { lock (_lock) _wallClockSkew += by; }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var t = new FakeTimer(this, callback, state);
        t.Change(dueTime, period);
        return t;
    }

    public void Advance(TimeSpan by)
    {
        DateTimeOffset target;
        lock (_lock) target = _now + by;
        while (true)
        {
            FakeTimer? next;
            lock (_lock)
            {
                next = _timers.Where(t => t.Due is not null && t.Due <= target).OrderBy(t => t.Due).FirstOrDefault();
                if (next is null) { _now = target; return; }
                if (next.Due > _now) _now = next.Due!.Value;
            }
            next.Fire();
        }
    }

    private sealed class FakeTimer(FakeTimeProvider owner, TimerCallback callback, object? state) : ITimer
    {
        private TimeSpan _period;
        public DateTimeOffset? Due { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (owner._lock)
            {
                _period = period;
                if (dueTime == Timeout.InfiniteTimeSpan) { Due = null; owner._timers.Remove(this); }
                else { Due = owner._now + dueTime; if (!owner._timers.Contains(this)) owner._timers.Add(this); }
            }
            return true;
        }

        public void Fire()
        {
            lock (owner._lock)
            {
                if (_period > TimeSpan.Zero && _period != Timeout.InfiniteTimeSpan) Due = owner._now + _period;
                else { Due = null; owner._timers.Remove(this); }
            }
            callback(state);
        }

        public void Dispose() { lock (owner._lock) { Due = null; owner._timers.Remove(this); } }
        public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
    }
}
