using EternitiesMap.App.Services;

namespace EternitiesMap.App.Tests.TestSupport;

/// <summary>Manual clock: scheduled actions run when <see cref="Advance"/> passes their due time.</summary>
internal sealed class FakeClock : IClock
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly List<Entry> _entries = [];
    public TimeSpan Now { get; private set; }

    /// <summary>Extra wall-clock offset for tests that simulate the system clock jumping; monotonic time is unaffected.</summary>
    public TimeSpan WallOffset { get; set; }

    public DateTimeOffset UtcNow => Start + Now + WallOffset;
    public TimeSpan MonotonicNow => Now;

    /// <summary>Moves only the wall clock (e.g. backwards) while monotonic time keeps its pace.</summary>
    public void JumpWall(TimeSpan by) => WallOffset += by;

    public IDisposable Schedule(TimeSpan delay, Action action)
    {
        var entry = new Entry(Now + delay, action, _entries);
        _entries.Add(entry);
        return entry;
    }

    public int PendingCount => _entries.Count;

    public void Advance(TimeSpan by)
    {
        Now += by;
        foreach (var due in _entries.Where(e => e.Due <= Now).OrderBy(e => e.Due).ToList())
        {
            _entries.Remove(due);
            due.Action();
        }
    }

    private sealed record Entry(TimeSpan Due, Action Action, List<Entry> Owner) : IDisposable
    {
        public void Dispose() => Owner.Remove(this);
    }
}
