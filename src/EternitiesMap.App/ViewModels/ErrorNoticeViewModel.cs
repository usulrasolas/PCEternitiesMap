using CommunityToolkit.Mvvm.Input;
using EternitiesMap.App.Presentation;

namespace EternitiesMap.App.ViewModels;

/// <summary>An error card shown over the whole window, with the reason, the crash report's path and what to do next.</summary>
public sealed class ErrorNoticeViewModel : ViewModelBase
{
    public ErrorNoticeViewModel(ErrorCard card, string? details, string? logPath, Action dismiss, Action? quit, Action<string>? openFolder)
    {
        Card = card;
        Details = details;
        LogPath = logPath;
        DismissCommand = new RelayCommand(dismiss);
        QuitCommand = new RelayCommand(() => quit?.Invoke(), () => quit is not null);
        OpenLogFolderCommand = new RelayCommand(
            () => openFolder?.Invoke(Path.GetDirectoryName(logPath!)!), () => logPath is not null && openFolder is not null);
        CanQuit = quit is not null;
    }

    public ErrorCard Card { get; }
    public string? Details { get; }
    public string? LogPath { get; }
    public bool HasDetails => !string.IsNullOrWhiteSpace(Details);
    public bool HasLog => LogPath is not null;
    public bool CanQuit { get; }
    public string LogText => LogPath is null ? "" : $"Crash report saved to {LogPath}";
    public IRelayCommand DismissCommand { get; }
    public IRelayCommand QuitCommand { get; }
    public IRelayCommand OpenLogFolderCommand { get; }
}
