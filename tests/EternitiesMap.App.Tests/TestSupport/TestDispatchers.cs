using System.Collections.Concurrent;
using EternitiesMap.App.Services;

namespace EternitiesMap.App.Tests.TestSupport;

/// <summary>Runs posted work at once, on the posting thread.</summary>
internal sealed class InlineDispatcher : IUiDispatcher
{
    public void Post(Action action) => action();
}

/// <summary>Holds posted work until the test runs it with <see cref="RunAll"/> (stands in for the UI thread).</summary>
internal sealed class QueuedDispatcher : IUiDispatcher
{
    private readonly ConcurrentQueue<Action> _queue = new();

    public int Pending => _queue.Count;

    public void Post(Action action) => _queue.Enqueue(action);

    public void RunAll()
    {
        while (_queue.TryDequeue(out var action)) action();
    }
}
