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
public sealed class LauncherLinkOpener(Func<TopLevel?> topLevel) : ILinkOpener
{
    public Task<bool> OpenAsync(Uri uri) => Launch(launcher => launcher.LaunchUriAsync(uri));

    public Task<bool> OpenFolderAsync(string path) => Launch(launcher => launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(path)));

    private async Task<bool> Launch(Func<ILauncher, Task<bool>> launch)
    {
        if (topLevel()?.Launcher is not { } launcher) return false;
        try
        {
            return await launch(launcher);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
