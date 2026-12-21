using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

namespace EternitiesMap.App.Services;

/// <summary>
/// Writes crash reports to a folder (normally AppPaths.Logs) and finds the one left by a crash that ended the previous
/// session. File names: crash-yyyyMMdd-HHmmss-fff[-n][-fatal].txt; a fatal report is renamed to *-seen.txt once reported.
/// Only the newest <see cref="KeepReports"/> reports are kept.
/// </summary>
public sealed class CrashLog
{
    public const int KeepReports = 20;

    public string Folder { get; }

    /// <summary>"2.0.0-preview+abc1234" (the SDK adds the git commit), or the assembly version.</summary>
    public static string AppVersion { get; } =
        typeof(CrashLog).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(CrashLog).Assembly.GetName().Version?.ToString() ?? "unknown";

    private static readonly DateTime Started = DateTime.UtcNow;

    private readonly object _gate = new();
    private readonly Func<DateTime> _now;

    public CrashLog(string folder) : this(folder, () => DateTime.Now) { }

    /// <summary>Test seam: controls the timestamp used for report names and the report's Time line.</summary>
    internal CrashLog(string folder, Func<DateTime> now)
    {
        Folder = folder;
        _now = now;
    }

    /// <summary>The path written, or null when it couldn't be written (a crash report must never throw).</summary>
    public string? Write(Exception exception, bool fatal, string context = "")
    {
        try
        {
            lock (_gate)
            {
                Directory.CreateDirectory(Folder);
                var now = _now();
                var stamp = now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
                // Several crashes in one millisecond (a crash loop) each get their own file: -2, -3, ... never overwrite.
                var path = Path.Combine(Folder, $"crash-{stamp}{(fatal ? "-fatal" : "")}.txt");
                for (var n = 2; File.Exists(path); n++)
                    path = Path.Combine(Folder, $"crash-{stamp}-{n}{(fatal ? "-fatal" : "")}.txt");
                File.WriteAllText(path,
                    $"""
                    Eternities Map crash report
                    Version: {AppVersion}
                    Time: {now:O} (UTC {now.ToUniversalTime():O}), {(DateTime.UtcNow - Started).TotalMinutes:0} min after start
                    Fatal: {(fatal ? "yes, the app closed" : "no, the app kept running")}
                    OS: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})
                    Runtime: {RuntimeInformation.FrameworkDescription}, culture {CultureInfo.CurrentCulture.Name}

                    Please review this report before sending it: file paths in it can include your user name.

                    What were you doing just before this happened? (add it here)


                    ===== State =====
                    {(string.IsNullOrWhiteSpace(context) ? "(not available)" : context)}

                    ===== Exception =====
                    {exception}
                    """);
                Prune();
                return path;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return null;
        }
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
                    try { File.Move(old, Path.ChangeExtension(old, null) + "-seen.txt", overwrite: true); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
                var newest = fatals[0];
                var seen = Path.ChangeExtension(newest, null) + "-seen.txt";
                File.Move(newest, seen, overwrite: true);
                return seen;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void Prune()
    {
        foreach (var old in NewestFirst(Directory.GetFiles(Folder, "crash-*.txt")).Skip(KeepReports))
        {
            try { File.Delete(old); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Orders report files newest first by timestamp, then by same-millisecond sequence (base = 1, "-2" = 2, ...).</summary>
    private static List<string> NewestFirst(IEnumerable<string> paths)
    {
        var files = paths.ToList();
        files.Sort((a, b) =>
        {
            var (stampA, sequenceA) = OrderKey(a);
            var (stampB, sequenceB) = OrderKey(b);
            var byStamp = string.CompareOrdinal(stampB, stampA);
            if (byStamp != 0) return byStamp;
            var bySequence = sequenceB.CompareTo(sequenceA);
            return bySequence != 0 ? bySequence : string.CompareOrdinal(b, a);
        });
        return files;
    }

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
