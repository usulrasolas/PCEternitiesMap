using EternitiesMap.App.Services;

namespace EternitiesMap.App.Tests.TestSupport;

/// <summary>Manual clock: scheduled actions run when <see cref="Advance"/> passes their due time.</summary>
internal sealed class FakeClock : IClock
{
    private readonly List<Entry> _entries = [];
    public TimeSpan Now { get; private set; }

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
