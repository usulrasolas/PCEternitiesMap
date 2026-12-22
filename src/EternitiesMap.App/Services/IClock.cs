using Avalonia.Threading;

namespace EternitiesMap.App.Services;

public interface IClock
{
    /// <summary>Current UTC time; used for short debounce guards around user input.</summary>
    DateTimeOffset UtcNow { get; }

    /// <summary>Runs <paramref name="action"/> once after <paramref name="delay"/>; disposing cancels it.</summary>
    IDisposable Schedule(TimeSpan delay, Action action);
}

/// <summary>One-shot timers on the Avalonia UI thread.</summary>
public sealed class DispatcherClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;

    public IDisposable Schedule(TimeSpan delay, Action action)
    {
        var timer = new DispatcherTimer { Interval = delay };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            action();
        };
        timer.Start();
        return new Handle(timer);
    }

    private sealed class Handle(DispatcherTimer timer) : IDisposable
    {
        public void Dispose() => timer.Stop();
    }
}
