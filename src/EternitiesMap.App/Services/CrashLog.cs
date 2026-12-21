using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

namespace EternitiesMap.App.Services;

/// <summary>
/// Writes crash reports to a folder (normally AppPaths.Logs) and finds the one left by a crash that ended the previous
/// session. File names: crash-yyyyMMdd-HHmmss-fff[-fatal].txt; a fatal report is renamed to *-seen.txt once reported.
/// Only the newest <see cref="KeepReports"/> reports are kept.
/// </summary>
public sealed class CrashLog(string folder)
{
    public const int KeepReports = 20;

    public string Folder { get; } = folder;

    /// <summary>"2.0.0-preview+abc1234" (the SDK adds the git commit), or the assembly version.</summary>
    public static string AppVersion { get; } =
        typeof(CrashLog).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(CrashLog).Assembly.GetName().Version?.ToString() ?? "unknown";

    private static readonly DateTime Started = DateTime.UtcNow;

    /// <summary>The path written, or null when it couldn't be written (a crash report must never throw).</summary>
    public string? Write(Exception exception, bool fatal, string context = "")
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var now = DateTime.Now;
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
            if (!Directory.Exists(Folder)) return null;
            var fatals = Directory.GetFiles(Folder, "crash-*-fatal.txt").OrderDescending(StringComparer.Ordinal).ToList();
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
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void Prune()
    {
        // Names start with the timestamp, so ordinal order is age order.
        foreach (var old in Directory.GetFiles(Folder, "crash-*.txt").OrderDescending(StringComparer.Ordinal).Skip(KeepReports))
        {
            try { File.Delete(old); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
