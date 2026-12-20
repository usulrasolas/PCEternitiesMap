using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EternitiesMap.App.Presentation;

namespace EternitiesMap.App.ViewModels;

/// <summary>
/// An error card shown over the whole window, with the reason, the crash report and what to do next:
/// OK, Copy report, Report on GitHub, Open log folder, Quit.
/// </summary>
public sealed partial class ErrorNoticeViewModel : ViewModelBase
{
    public const string IssuesUrl = "https://github.com/usulrasolas/PCEternitiesMap/issues/new";

    private readonly Func<string, Task>? _copy;
    private readonly Action<Uri>? _open;

    public ErrorNoticeViewModel(ErrorCard card, string? details, string? logPath, Action dismiss, Action? quit,
        Action<string>? openFolder, Func<string, Task>? copy = null, Action<Uri>? open = null)
    {
        Card = card;
        Details = details;
        LogPath = logPath;
        _copy = copy;
        _open = open;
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

    /// <summary>What happened to the last "Copy report"; null before one.</summary>
    [ObservableProperty]
    private string? _copyStatus;

    private bool CanCopy() => LogPath is not null && _copy is not null;

    [RelayCommand(CanExecute = nameof(CanCopy))]
    private async Task CopyReport()
    {
        try
        {
            await _copy!(await File.ReadAllTextAsync(LogPath!));
            CopyStatus = "Report copied — paste it into your bug report";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CopyStatus = $"Couldn't read the report: {ex.Message}";
        }
    }

    /// <summary>Opens a new GitHub issue titled with the card and the error; the report is pasted or attached by the player.</summary>
    [RelayCommand]
    private void ReportOnGitHub()
    {
        var title = $"{Card.Name}: {Details ?? Card.Meaning}";
        if (title.Length > 120) title = title[..117] + "...";
        var body = "Paste the crash report here (Copy report), and say what you were doing just before it happened.";
        _open?.Invoke(new Uri($"{IssuesUrl}?labels=bug&title={Uri.EscapeDataString(title)}&body={Uri.EscapeDataString(body)}"));
    }
}
