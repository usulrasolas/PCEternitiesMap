using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace EternitiesMap.App.Services;

/// <summary>
/// Writes crash reports to a folder (normally AppPaths.Logs) and finds the one left by a crash that ended the previous
/// session. File names: crash-yyyyMMdd-HHmmss-fff[-n][-fatal].txt; a fatal report is renamed to *-seen.txt once reported.
/// Only the newest <see cref="KeepReports"/> reports are kept.
/// </summary>
public sealed class CrashLog
{
    public const int KeepReports = 20;
    private const int MaxNameAttempts = 10_000;

    public string Folder { get; }

    /// <summary>"2.0.0-preview+abc1234" (the SDK adds the git commit), or the assembly version.</summary>
    public static string AppVersion { get; } =
        typeof(CrashLog).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(CrashLog).Assembly.GetName().Version?.ToString() ?? "unknown";

    private static readonly DateTime Started = DateTime.UtcNow;

    private readonly object _gate = new();
    private readonly Func<DateTime> _now;

    public CrashLog(string folder) : this(folder, () => DateTime.UtcNow) { }

    /// <summary>Test seam: controls the timestamp used for report names and the report's Time line.</summary>
    internal CrashLog(string folder, Func<DateTime> now)
    {
        Folder = folder;
        _now = now;
    }

    /// <summary>The path written, or null when it couldn't be written (a crash report must never throw).</summary>
    /// <param name="card">The error card the error stands under ("major-logic — Multiverse Degradation Detected (degraded)"), when it has one.</param>
    public string? Write(Exception exception, bool fatal, string context = "", string? card = null)
    {
        try
        {
            lock (_gate)
            {
                Directory.CreateDirectory(Folder);
                var now = _now();
                // One instant for the file name and the Time line: the clock is UTC, and a time of no stated kind is read as UTC.
                var utc = now.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(now, DateTimeKind.Utc) : now.ToUniversalTime();
                var stamp = utc.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
                var text = $"""
                    Eternities Map crash report
                    Version: {AppVersion}
                    Time: {utc:O} (UTC; local {utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture)}), {(DateTime.UtcNow - Started).TotalMinutes:0} min after start
                    Fatal: {(fatal ? "yes, the app closed" : "no, the app kept running")}
                    Error card (shown, or only named): {(string.IsNullOrWhiteSpace(card) ? "(none)" : card)}
                    OS: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})
                    Runtime: {RuntimeInformation.FrameworkDescription}, culture {CultureInfo.CurrentCulture.Name}

                    Please review this report before sending it: file paths in it can include your user name.

                    What were you doing just before this happened? (add it here)


                    ===== State =====
                    {(string.IsNullOrWhiteSpace(context) ? "(not available)" : context)}

                    ===== Exception =====
                    {exception}
                    """;
                var path = WriteNewFile(stamp, fatal, text);
                if (path is null) return null;
                // The report is on disk: a failure while tidying old ones must not hide its path from the caller.
                try { Prune(path); }
                catch (Exception) { }
                return path;
            }
        }
        catch (Exception)
        {
            // Must never throw: this runs from crash handlers, including on the finalizer thread.
            return null;
        }
    }

    /// <summary>
    /// Creates the report with <see cref="FileMode.CreateNew"/> so concurrent instances/processes can never overwrite
    /// each other's file; a taken name moves on to the next -n suffix.
    /// </summary>
    private string? WriteNewFile(string stamp, bool fatal, string text)
    {
        for (var n = 1; n <= MaxNameAttempts; n++)
        {
            var path = ReportPath(stamp, fatal, n);
            FileStream stream;
            try
            {
                stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            }
            catch (IOException) when (File.Exists(path))
            {
                continue; // the name was taken between our check and CreateNew: try the next suffix
            }
            try
            {
                using (stream)
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                    writer.Write(text);
            }
            catch
            {
                try { File.Delete(path); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                throw;
            }
            return path;
        }
        return null;
    }

    private string ReportPath(string stamp, bool fatal, int sequence)
    {
        var suffix = fatal ? "-fatal" : "";
        return sequence == 1
            ? Path.Combine(Folder, $"crash-{stamp}{suffix}.txt")
            : Path.Combine(Folder, $"crash-{stamp}-{sequence}{suffix}.txt");
    }

    /// <summary>The newest fatal report not yet reported (marked as reported now), or null.</summary>
    public string? TakeUnseenFatal()
    {
        try
        {
            lock (_gate)
            {
                if (!Directory.Exists(Folder)) return null;
                var fatals = NewestFirst(Directory.GetFiles(Folder, "crash-*-fatal.txt"));
                if (fatals.Count == 0) return null;
                // Older fatal reports from the same crash loop must not surface on later launches as new crashes.
                foreach (var old in fatals.Skip(1))
                {
                    try { MoveToSeen(old); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
                try { return MoveToSeen(fatals[0]); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Atomically renames a fatal report to a unique *-seen.txt name without overwriting an existing file.
    /// Returns null when another instance already took the source.
    /// </summary>
    private static string? MoveToSeen(string source)
    {
        var basePath = Path.ChangeExtension(source, null) + "-seen";
        for (var n = 1; n <= MaxNameAttempts; n++)
        {
            var dest = n == 1 ? basePath + ".txt" : $"{basePath}-{n}.txt";
            try
            {
                File.Move(source, dest, overwrite: false);
                return dest;
            }
            catch (IOException) when (File.Exists(dest))
            {
                // An existing seen report is never overwritten; try another suffix.
            }
            catch (IOException) when (!File.Exists(source))
            {
                return null; // another instance already marked/moved this report
            }
        }
        return null;
    }

    private void Prune(string keepPath)
    {
        var files = NewestFirst(Directory.GetFiles(Folder, "crash-*.txt"));
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var keepFull = Path.GetFullPath(keepPath);
        var hasKeep = files.Any(f => comparer.Equals(Path.GetFullPath(f), keepFull));
        var othersBudget = hasKeep ? KeepReports - 1 : KeepReports;
        var othersKept = 0;
        foreach (var old in files)
        {
            if (comparer.Equals(Path.GetFullPath(old), keepFull)) continue; // never prune the report just written
            if (othersKept < othersBudget)
            {
                othersKept++;
                continue;
            }
            try { File.Delete(old); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// Orders report files newest first. Filesystem write time is primary (so a report written after the system clock
    /// moved backward still counts as newest); the filename timestamp and same-millisecond sequence are fallbacks /
    /// ties.
    /// </summary>
    private static List<string> NewestFirst(IEnumerable<string> paths)
    {
        var files = new List<ReportFile>();
        foreach (var path in paths)
        {
            var (stamp, sequence) = OrderKey(path);
            var writeTime = DateTime.MinValue;
            try
            {
                var info = new FileInfo(path);
                if (info.Exists) writeTime = info.LastWriteTimeUtc;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            {
                // A file vanished or can't be inspected: fall back to the name ordering.
            }
            files.Add(new ReportFile(path, writeTime, stamp, sequence));
        }
        files.Sort((a, b) =>
        {
            var byWriteTime = b.WriteTimeUtc.CompareTo(a.WriteTimeUtc);
            if (byWriteTime != 0) return byWriteTime;
            var byStamp = string.CompareOrdinal(b.Stamp, a.Stamp);
            if (byStamp != 0) return byStamp;
            var bySequence = b.Sequence.CompareTo(a.Sequence);
            return bySequence != 0 ? bySequence : string.CompareOrdinal(b.Path, a.Path);
        });
        return files.Select(f => f.Path).ToList();
    }

    private sealed record ReportFile(string Path, DateTime WriteTimeUtc, string Stamp, int Sequence);

    private static (string Stamp, int Sequence) OrderKey(string path)
    {
        var stem = Path.GetFileNameWithoutExtension(path);
        const string prefix = "crash-";
        if (!stem.StartsWith(prefix, StringComparison.Ordinal)) return (stem, 0);
        var rest = stem[prefix.Length..];
        const int stampLength = 19; // yyyyMMdd-HHmmss-fff
        if (rest.Length < stampLength) return (rest, 0);
        var stamp = rest[..stampLength];
        var tail = rest[stampLength..];
        var sequence = 1;
        if (tail.StartsWith('-'))
        {
            var end = tail.IndexOf('-', 1);
            var token = end < 0 ? tail[1..] : tail[1..end];
            if (int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= 2)
                sequence = n;
        }
        return (stamp, sequence);
    }
}
