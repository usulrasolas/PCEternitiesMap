using Avalonia.Threading;

namespace EternitiesMap.App.Services;

/// <summary>Runs work on the UI thread; used for notifications that arrive on background threads (image downloads).</summary>
public interface IUiDispatcher
{
    /// <summary>Queues <paramref name="action"/> to run on the UI thread; returns at once.</summary>
    void Post(Action action);
}

/// <summary>Posts to the Avalonia UI thread.</summary>
public sealed class AvaloniaUiDispatcher : IUiDispatcher
{
    public void Post(Action action) => Dispatcher.UIThread.Post(action);
}
