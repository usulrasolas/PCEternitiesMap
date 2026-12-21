using System.Collections.ObjectModel;
using EternitiesMap.App.Presentation;
using EternitiesMap.App.Services;

namespace EternitiesMap.App.ViewModels;

/// <summary>
/// Toasts in the bottom-right corner and the log behind them. Every message goes into <see cref="Log"/>
/// (newest first); Info and Warning messages also show as a toast for <see cref="Lifetime"/>, at most
/// <see cref="MaxVisible"/> at once (the oldest is dropped from view first). Must-acknowledge messages are
/// shown by the board's modal dialog instead, so they are only logged.
/// </summary>
public sealed class ToastsViewModel(IClock clock) : ViewModelBase
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(5);
    public const int MaxVisible = 3;

    // Parallel to Visible; equal messages are distinct toasts, so removal goes by reference, not Equals.
    private readonly List<(PlayerMessage Message, IDisposable Timer)> _shown = [];

    public ObservableCollection<PlayerMessage> Visible { get; } = [];
    public ObservableCollection<PlayerMessage> Log { get; } = [];

    public void Add(PlayerMessage message)
    {
        Log.Insert(0, message);
        if (message.Kind == MessageKind.MustAcknowledge) return;

        if (_shown.Count == MaxVisible) RemoveAt(0);
        var timer = clock.Schedule(Lifetime, () => Expire(message));
        _shown.Add((message, timer));
        Visible.Add(message);
    }

    private void Expire(PlayerMessage message)
    {
        var index = _shown.FindIndex(s => ReferenceEquals(s.Message, message));
        if (index >= 0) RemoveAt(index);
    }

    private void RemoveAt(int index)
    {
        _shown[index].Timer.Dispose();
        _shown.RemoveAt(index);
        Visible.RemoveAt(index);
    }

    /// <summary>Cancels the visible toasts' timers (called when the board is closed).</summary>
    public void Dispose()
    {
        foreach (var (_, timer) in _shown) timer.Dispose();
        _shown.Clear();
        Visible.Clear();
    }
}
