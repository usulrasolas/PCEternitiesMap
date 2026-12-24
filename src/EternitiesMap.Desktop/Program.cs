using System.Runtime.InteropServices;
using Avalonia;
using EternitiesMap.App;
using EternitiesMap.App.Services;
using EternitiesMap.Packs;

namespace EternitiesMap.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Length == 1 && args[0] is "--version" or "-v")
        {
            AttachParentConsole();
            Console.WriteLine(CrashLog.AppVersion);
            return;
        }
        // First thing: a crash anywhere after this line, start-up included, leaves a report in the logs folder.
        var reporter = CrashReporter.EnsureInstalled(new CrashLog(AppPaths.Logs()));
        try
        {
            App.App.BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            var report = reporter.Report(ex, fatal: true) ?? reporter.Log.Folder;
            StartupFailure.Show(ex, report);
            throw;
        }
    }

    /// <summary>
    /// The Windows build is a GUI-subsystem exe (no console window), so when it is started from cmd/PowerShell
    /// without redirection it has no stdout and --version would print nothing. Attach to the parent's console in
    /// that case; a redirected stdout (pipe or file, as CI uses) is left alone. Best effort, Windows only.
    /// </summary>
    private static void AttachParentConsole()
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            const int StdOutputHandle = -11;
            const uint AttachParentProcess = 0xFFFFFFFF;
            var handle = GetStdHandle(StdOutputHandle);
            if (handle != IntPtr.Zero && handle != new IntPtr(-1)) return;
            AttachConsole(AttachParentProcess);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachConsole(uint processId);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetStdHandle(int standardHandle);
}
