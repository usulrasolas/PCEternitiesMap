using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace EternitiesMap.App.Services;

/// <summary>Opens links and folders outside the app; the result says whether it worked, so callers can say so.</summary>
public interface ILinkOpener
{
    /// <summary>Opens a web link in the system browser; false when it couldn't be launched.</summary>
    Task<bool> OpenAsync(Uri uri);

    /// <summary>Opens a folder in the system file manager; false when it couldn't be launched.</summary>
    Task<bool> OpenFolderAsync(string path);
}

/// <summary>Launches through the window's launcher; never throws (a failure is reported as false).</summary>
public sealed class LauncherLinkOpener : ILinkOpener
{
    private readonly Func<ILauncher?> _getLauncher;

    public LauncherLinkOpener(Func<TopLevel?> topLevel) => _getLauncher = () => topLevel()?.Launcher;

    /// <summary>Test seam: supplies the launcher directly instead of through a TopLevel.</summary>
    internal LauncherLinkOpener(Func<ILauncher?> launcherProvider, bool useLauncherProvider) => _getLauncher = launcherProvider;

    public Task<bool> OpenAsync(Uri uri) => Launch(launcher => launcher.LaunchUriAsync(uri));

    public Task<bool> OpenFolderAsync(string path) => Launch(launcher => launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(path)));

    private async Task<bool> Launch(Func<ILauncher, Task<bool>> launch)
    {
        try
        {
            if (_getLauncher() is not { } launcher) return false;
            return await launch(launcher);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
