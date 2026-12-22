using System.Collections.Concurrent;
using EternitiesMap.App.Services;

namespace EternitiesMap.App.Tests.TestSupport;

/// <summary>Runs posted work at once, on the posting thread.</summary>
internal sealed class InlineDispatcher : IUiDispatcher
{
    public void Post(Action action) => action();
}

/// <summary>Holds posted work until the test runs it with <see cref="RunAll"/> or <see cref="RunOne"/> (stands in for the UI thread).</summary>
internal sealed class QueuedDispatcher : IUiDispatcher
{
    private readonly ConcurrentQueue<Action> _queue = new();

    public int Pending => _queue.Count;

    public void Post(Action action) => _queue.Enqueue(action);

    public void RunAll()
    {
        while (_queue.TryDequeue(out var action)) action();
    }

    /// <summary>Runs one queued callback (a throttled UI thread); false when the queue is empty.</summary>
    public bool RunOne()
    {
        if (!_queue.TryDequeue(out var action)) return false;
        action();
        return true;
    }
}

/// <summary>Simulates a dispatcher that refuses work (e.g. the UI thread is shutting down).</summary>
internal sealed class ThrowingDispatcher(Exception? error = null) : IUiDispatcher
{
    public int Posts { get; private set; }

    public void Post(Action action)
    {
        Posts++;
        throw error ?? new InvalidOperationException("dispatcher failed");
    }
}
