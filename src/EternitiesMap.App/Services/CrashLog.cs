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

    /// <summary>The version of the report's layout, on its "Report-Format:" line; raise it when a reader would have to care.</summary>
    public const int FormatVersion = 2;

    /// <summary>Made once per run and written on every report, so the reports of one run can be told from another's.</summary>
    public static string SessionId { get; } = Guid.NewGuid().ToString("N")[..8];

    private const string FingerprintLabel = "Fingerprint: ";

    private static readonly DateTime Started = DateTime.UtcNow;

    private readonly object _gate = new();
    private readonly Func<DateTime> _now;
    private readonly Redactor _redactor;

    public CrashLog(string folder) : this(folder, () => DateTime.UtcNow) { }

    /// <summary>
    /// Test seam: controls the timestamp used for report names and the report's Time line, and whose home folder and
    /// user name are taken out of the report (null: this machine's).
    /// </summary>
    /// <summary>What reports are cleaned with; the same cleaning is applied to what is shown on screen (CrashReporter).</summary>
    internal Redactor Redactor => _redactor;

    internal CrashLog(string folder, Func<DateTime> now, Redactor? redactor = null)
    {
        Folder = folder;
        _now = now;
        _redactor = redactor ?? Redactor.Machine;
    }

    /// <summary>The path written, or null when it couldn't be written (a crash report must never throw).</summary>
    /// <param name="card">The error card the error stands under ("major-logic — Multiverse Degradation Detected (degraded)"), when it has one.</param>
    /// <param name="recentLog">The newest lines of the app log (<see cref="AppLog.Tail"/>), oldest first.</param>
    /// <param name="playerNames">The players' names, which the report replaces with "Player 1", "Player 2", ….</param>
    public string? Write(Exception exception, bool fatal, string context = "", string? card = null,
        IReadOnlyList<string>? recentLog = null, IReadOnlyList<string>? playerNames = null)
    {
        try
        {
            // The three parts that carry what the app and the machine said are redacted, each on its own so a
            // failure in one is named where it happened; the header above them is the app's own fixed wording.
            var state = _redactor.Redact(string.IsNullOrWhiteSpace(context) ? "(not available)" : context, playerNames);
            var recent = _redactor.Redact(recentLog is { Count: > 0 } ? string.Join(Environment.NewLine, recentLog) : "(nothing logged)", playerNames);
            var error = _redactor.Redact(Text(exception), playerNames);
            // The header must not promise what did not happen.
            var review = Redactor.IsIncomplete(state) || Redactor.IsIncomplete(recent) || Redactor.IsIncomplete(error)
                ? $"READ THIS REPORT BEFORE SENDING IT. Part of it could not be cleaned ({Redactor.IncompleteMark} below): it can hold your home folder, your user name or the players' names."
                : "Please review this report before sending it. Taken out automatically: your home folder (now ~), your user name (now <user>) and the players' names (now Player 1, Player 2, ...). What can remain: the names of your own card-set folders, a player name of one Latin letter, unusual spellings of a path (a Windows short name like ANNIKA~1), and your time zone (the UTC offset on the Time line).";
            var fingerprint = ErrorFingerprint.Of(exception);
            lock (_gate)
            {
                Directory.CreateDirectory(Folder);
                var now = _now();
                // One instant for the file name and the Time line: the clock is UTC, and a time of no stated kind is read as UTC.
                var utc = now.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(now, DateTimeKind.Utc) : now.ToUniversalTime();
                var stamp = utc.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
                var text = $"""
                    Eternities Map crash report
                    Report-Format: {FormatVersion}
                    Version: {AppVersion}
                    Session: {SessionId}
                    {FingerprintLabel}{fingerprint}
                    Time: {utc:O} (UTC; local {utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture)}), {(DateTime.UtcNow - Started).TotalMinutes:0} min after start
                    Fatal: {(fatal ? "yes, the app closed" : "no, the app kept running")}
                    Error card (shown, or only named): {(string.IsNullOrWhiteSpace(card) ? "(none)" : card)}
                    OS: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})
                    Runtime: {RuntimeInformation.FrameworkDescription}, culture {CultureInfo.CurrentCulture.Name}

                    {review}

                    What were you doing just before this happened? (add it here)


                    ===== State =====
                    {state}

                    ===== Recent log =====
                    {recent}

                    ===== Exception =====
                    {error}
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

    /// <summary>The exception as text; an exception whose own ToString throws still gets its type into the report.</summary>
    private static string Text(Exception? exception)
    {
        if (exception is null) return "(no exception)";
        try { return exception.ToString(); }
        catch (Exception ex) { return $"{exception.GetType().FullName} (its text is unavailable: {ex.GetType().Name})"; }
    }

    /// <summary>The "Fingerprint:" of a report on disk (<see cref="ErrorFingerprint"/>); null when it has none or can't be read.</summary>
    public static string? ReadFingerprint(string? reportPath)
    {
        if (string.IsNullOrEmpty(reportPath)) return null;
        try
        {
            // The header is the first few lines: no need to read a whole report for one of them.
            foreach (var line in File.ReadLines(reportPath).Take(12))
            {
                if (!line.StartsWith(FingerprintLabel, StringComparison.Ordinal)) continue;
                var value = line[FingerprintLabel.Length..].Trim();
                return value.Length is > 0 and <= 16 && value.All(char.IsAsciiHexDigit) ? value : null;
            }
        }
        catch (Exception)
        {
            // Unreadable, gone, not a report: there is no code to show.
        }
        return null;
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

    private string? _pinned;

    /// <summary>
    /// Keeps one report out of the tidying-up, whatever is written after it: the report of the error card on screen,
    /// which its Copy button still has to read. Null: none. The next pin replaces this one.
    /// </summary>
    public void Pin(string? path)
    {
        lock (_gate)
        {
            try { _pinned = path is null ? null : Path.GetFullPath(path); }
            catch (Exception) { _pinned = null; }
        }
    }

    private void Prune(string keepPath)
    {
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var pinned = _pinned;
        // The pinned report is neither counted nor removed.
        var files = NewestFirst(Directory.GetFiles(Folder, "crash-*.txt")
            .Where(f => pinned is null || !comparer.Equals(Path.GetFullPath(f), pinned)));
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
