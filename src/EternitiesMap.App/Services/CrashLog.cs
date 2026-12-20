using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

namespace EternitiesMap.App.Services;

/// <summary>
/// Writes crash reports to a folder (normally AppPaths.Logs) and finds the one left by a crash that ended the previous
/// session. File names: crash-yyyyMMdd-HHmmss-fff[-fatal].txt; a fatal report is renamed to *-seen.txt once reported.
/// </summary>
public sealed class CrashLog(string folder)
{
    public string Folder { get; } = folder;

    /// <summary>The path written, or null when it couldn't be written (a crash report must never throw).</summary>
    public string? Write(Exception exception, bool fatal)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            var path = Path.Combine(Folder, $"crash-{stamp}{(fatal ? "-fatal" : "")}.txt");
            var version = Assembly.GetExecutingAssembly().GetName().Version;
            File.WriteAllText(path,
                $"""
                Eternities Map {version} crash report
                Time: {DateTime.Now:O}
                Fatal: {fatal}
                OS: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})
                Runtime: {RuntimeInformation.FrameworkDescription}

                What were you doing just before this happened? (add it here before sending)


                {exception}
                """);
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
            var newest = Directory.GetFiles(Folder, "crash-*-fatal.txt").OrderDescending(StringComparer.Ordinal).FirstOrDefault();
            if (newest is null) return null;
            var seen = Path.ChangeExtension(newest, null) + "-seen.txt";
            File.Move(newest, seen, overwrite: true);
            return seen;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
