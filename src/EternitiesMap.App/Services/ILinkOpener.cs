using Avalonia.Controls;

namespace EternitiesMap.App.Services;

public interface ILinkOpener
{
    void Open(Uri uri);
}

/// <summary>Opens links in the system browser through the window's launcher.</summary>
public sealed class LauncherLinkOpener(Func<TopLevel?> topLevel) : ILinkOpener
{
    public void Open(Uri uri)
    {
        var launcher = topLevel()?.Launcher;
        if (launcher is null) return;
        _ = launcher.LaunchUriAsync(uri);
    }
}
