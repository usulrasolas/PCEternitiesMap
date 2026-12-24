using System.Diagnostics;
using System.Globalization;

namespace EternitiesMap.App.Services;

/// <summary>What a marker left behind says about the session that wrote it.</summary>
public sealed record PreviousSession(int ProcessId, DateTime? StartedUtc, string? Version);

/// <summary>
/// Tells a session that ended properly from one that did not. A small file, <c>session-&lt;pid&gt;.lock</c>, is
/// written in the logs folder when the app starts and removed when it closes. A marker still there at the next
/// start, whose process is gone, means the last session never reached its own closing code: a crash the crash
/// handlers could not see (out of stack, a fault in the graphics driver, the process killed), or the system ending
/// it at shutdown. Crash reports only exist for what the handlers saw; this catches the rest.
/// One file per process, so two windows open at once do not report each other. Best effort: never throws.
/// </summary>
public sealed class SessionMarker
{
    private const string Prefix = "session-";
    private const string Suffix = ".lock";

    private readonly string _folder;
    private readonly int _processId;
    private readonly Func<int, bool> _isRunning;
    private readonly Func<DateTime> _now;

    public SessionMarker(string folder) : this(folder, Environment.ProcessId, IsThisAppRunning, () => DateTime.UtcNow) { }

    /// <summary>Test seam: the process id, which processes count as running, and the clock.</summary>
    internal SessionMarker(string folder, int processId, Func<int, bool> isRunning, Func<DateTime> now)
    {
        _folder = folder;
        _processId = processId;
        _isRunning = isRunning;
        _now = now;
    }

    internal string OwnPath => PathFor(_processId);

    private string PathFor(int processId) =>
        Path.Combine(_folder, Prefix + processId.ToString(CultureInfo.InvariantCulture) + Suffix);

    /// <summary>
    /// Starts this session's marker. Returns the most recent earlier session that did not close properly (its marker
    /// is removed, so it is told once), or null. A marker whose process is still running is another window, and is
    /// left alone.
    /// </summary>
    public PreviousSession? Begin(string version)
    {
        PreviousSession? unclean = null;
        try
        {
            Directory.CreateDirectory(_folder);
            foreach (var path in Directory.GetFiles(_folder, Prefix + "*" + Suffix))
            {
                if (ProcessIdOf(path) is not { } processId) continue;
                // Our own id on an old marker: the system gave this process the number of one that is gone.
                if (processId != _processId && StillRunning(processId)) continue;
                var session = Read(path, processId);
                try { File.Delete(path); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; } // told again next time otherwise
                if (unclean is null || (session.StartedUtc ?? DateTime.MinValue) > (unclean.StartedUtc ?? DateTime.MinValue))
                    unclean = session;
            }
        }
        catch (Exception) { /* the folder can't be read: nothing to tell */ }

        try
        {
            Directory.CreateDirectory(_folder);
            var now = _now();
            var utc = now.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(now, DateTimeKind.Utc) : now.ToUniversalTime();
            File.WriteAllLines(OwnPath, [$"started={utc.ToString("O", CultureInfo.InvariantCulture)}", $"version={version}"]);
        }
        catch (Exception) { /* no marker: this session's end simply can't be told apart next time */ }
        return unclean;
    }

    /// <summary>The session is closing properly: removes its marker.</summary>
    public void End()
    {
        try { File.Delete(OwnPath); }
        catch (Exception) { /* left behind: the next start will say this session may not have closed properly */ }
    }

    private bool StillRunning(int processId)
    {
        try { return _isRunning(processId); }
        catch (Exception) { return true; } // can't tell: say nothing rather than cry wolf
    }

    private static int? ProcessIdOf(string path)
    {
        var name = Path.GetFileName(path);
        if (name.Length <= Prefix.Length + Suffix.Length) return null;
        var digits = name[Prefix.Length..^Suffix.Length];
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;
    }

    private static PreviousSession Read(string path, int processId)
    {
        DateTime? started = null;
        string? version = null;
        try
        {
            foreach (var line in File.ReadLines(path).Take(8))
            {
                if (line.StartsWith("started=", StringComparison.Ordinal)
                    && DateTime.TryParse(line["started=".Length..], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time))
                    started = time.ToUniversalTime();
                else if (line.StartsWith("version=", StringComparison.Ordinal))
                    version = line["version=".Length..].Trim() is { Length: > 0 and <= 100 } text ? text : null;
            }
        }
        catch (Exception) { /* an unreadable marker still means a session did not close */ }
        return new PreviousSession(processId, started, version);
    }

    /// <summary>True when a process with this id is alive and is this app (the id may have been given to something else since).</summary>
    internal static bool IsThisAppRunning(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            using var self = Process.GetCurrentProcess();
            // The name first: it can be read of a process this one may not otherwise look into, and a number now
            // worn by something else settles the matter without asking more.
            if (!string.Equals(process.ProcessName, self.ProcessName, StringComparison.OrdinalIgnoreCase)) return false;
            return !process.HasExited;
        }
        catch (ArgumentException) { return false; } // no such process
        catch (InvalidOperationException) { return false; } // it exited while being looked at
    }
}
