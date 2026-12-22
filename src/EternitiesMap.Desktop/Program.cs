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
            Console.WriteLine(CrashLog.AppVersion);
            return;
        }
        // First thing: a crash anywhere after this line, start-up included, leaves a report in the logs folder.
        var reporter = CrashReporter.Current = new CrashReporter(new CrashLog(AppPaths.Logs()));
        reporter.InstallProcessHandlers();
        try
        {
            App.App.BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            reporter.Report(ex, fatal: true);
            throw;
        }
    }
}
