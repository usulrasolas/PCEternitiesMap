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

    private readonly Func<string, Task<bool>>? _copy;
    private readonly Func<Uri, Task<bool>>? _open;
    private readonly Func<string, Task<bool>>? _openFolder;

    public ErrorNoticeViewModel(ErrorCard card, string? details, string? logPath, Action dismiss, Action? quit,
        Func<string, Task<bool>>? openFolder, Func<string, Task<bool>>? copy = null, Func<Uri, Task<bool>>? open = null)
    {
        Card = card;
        Details = details;
        LogPath = logPath;
        _copy = copy;
        _open = open;
        _openFolder = openFolder;
        DismissCommand = new RelayCommand(dismiss);
        QuitCommand = new RelayCommand(() => quit?.Invoke(), () => quit is not null);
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

    /// <summary>What happened to the last Copy/Open/GitHub action; null before one.</summary>
    [ObservableProperty]
    private string? _copyStatus;

    private bool CanCopy() => LogPath is not null && _copy is not null;

    [RelayCommand(CanExecute = nameof(CanCopy))]
    private async Task CopyReport()
    {
        try
        {
            var copied = await _copy!(await File.ReadAllTextAsync(LogPath!));
            CopyStatus = copied
                ? "Report copied — paste it into your bug report"
                : "Couldn't copy the report — the clipboard isn't available";
        }
        catch (Exception ex)
        {
            CopyStatus = $"Couldn't copy the report: {ex.Message}";
        }
    }

    private bool CanOpenLogFolder() => LogPath is not null && _openFolder is not null;

    [RelayCommand(CanExecute = nameof(CanOpenLogFolder))]
    private async Task OpenLogFolder()
    {
        try
        {
            if (!await _openFolder!(Path.GetDirectoryName(LogPath!)!))
                CopyStatus = "Couldn't open the log folder";
        }
        catch (Exception ex)
        {
            CopyStatus = $"Couldn't open the log folder: {ex.Message}";
        }
    }

    /// <summary>Opens a new GitHub issue titled with the card and the error; the report is pasted or attached by the player.</summary>
    [RelayCommand]
    private async Task ReportOnGitHub()
    {
        if (_open is null) return;
        var title = $"{Card.Name}: {Details ?? Card.Meaning}";
        if (title.Length > 120) title = title[..117] + "...";
        var body = "Paste the crash report here (Copy report), and say what you were doing just before it happened.";
        try
        {
            if (!await _open(new Uri($"{IssuesUrl}?labels=bug&title={Uri.EscapeDataString(title)}&body={Uri.EscapeDataString(body)}")))
                CopyStatus = "Couldn't open GitHub in your browser";
        }
        catch (Exception ex)
        {
            CopyStatus = $"Couldn't open GitHub in your browser: {ex.Message}";
        }
    }
}
