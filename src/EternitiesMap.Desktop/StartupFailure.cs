using System.Diagnostics;
using System.Runtime.InteropServices;

namespace EternitiesMap.Desktop;

/// <summary>
/// Tells the player why the app closed when it dies outside the running UI (most importantly: before its window
/// ever opened). The Windows build has no console and macOS/Linux launches are usually not from a terminal, so
/// without this a deterministic startup failure is just "nothing happens". Best effort: never throws.
/// </summary>
internal static class StartupFailure
{
    private const string Title = "Eternities Map";

    public static void Show(Exception exception, string? reportPath)
    {
        var message = "Eternities Map has to close.\n\n" + exception.Message
            + (reportPath is null ? "" : "\n\nA report was saved to:\n" + reportPath);
        try { Console.Error.WriteLine(message); }
        catch (Exception) { /* no console */ }
        try
        {
            if (OperatingSystem.IsWindows()) MessageBoxW(IntPtr.Zero, message, Title, 0x10 /* MB_ICONERROR */);
            else if (OperatingSystem.IsMacOS())
                Run("osascript", "-e", "on run argv", "-e", "display alert (item 1 of argv) message (item 2 of argv) as critical",
                    "-e", "end run", Title, message);
            else if (!Run("zenity", "--error", "--no-markup", "--title", Title, "--text", message)
                     && !Run("kdialog", "--title", Title, "--error", message))
                Run("xmessage", "-center", message);
        }
        catch (Exception) { /* showing the message must never be the problem */ }
    }

    /// <summary>Runs a helper with the text passed as arguments (never through a shell); false when it isn't there.</summary>
    private static bool Run(string fileName, params string[] arguments)
    {
        try
        {
            var start = new ProcessStartInfo(fileName) { UseShellExecute = false, CreateNoWindow = true };
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            using var process = Process.Start(start);
            if (process is null) return false;
            process.WaitForExit(TimeSpan.FromMinutes(2));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);
}
