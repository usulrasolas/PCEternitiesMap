using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EternitiesMap.App.Presentation;
using EternitiesMap.App.Services;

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
        Func<string, Task<bool>>? openFolder, Func<string, Task<bool>>? copy = null, Func<Uri, Task<bool>>? open = null,
        string? fingerprint = null, int earlierErrors = 0, string? logFolder = null)
    {
        LogFolder = logFolder ?? (logPath is null ? null : Path.GetDirectoryName(logPath));
        EarlierErrors = Math.Max(0, earlierErrors);
        Fingerprint = string.IsNullOrWhiteSpace(fingerprint) ? null : fingerprint.Trim();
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

    // The buttons' labels live here, not as x:Static in the window: the window is built once, a notice each time,
    // so a language change reaches them.
    public string OkText { get; } = Strings.Common_Ok;
    public string CopyReportText { get; } = Strings.Error_CopyReport;
    public string ReportOnGitHubText { get; } = Strings.Error_ReportOnGitHub;
    public string OpenLogFolderText { get; } = Strings.Error_OpenLogFolder;
    public string QuitText { get; } = Strings.Error_Quit;

    public ErrorCard Card { get; }
    public string? Details { get; }
    public string? LogPath { get; }
    public bool HasDetails => !string.IsNullOrWhiteSpace(Details);
    public bool HasLog => LogPath is not null;

    /// <summary>The folder "Open log folder" opens: the report's, or one given for a notice that has no report.</summary>
    public string? LogFolder { get; }
    public bool HasLogFolder => !string.IsNullOrEmpty(LogFolder);

    /// <summary>The error's short code (Services/ErrorFingerprint): the same bug gives the same code on every machine. Null: none.</summary>
    public string? Fingerprint { get; }
    public bool HasFingerprint => Fingerprint is not null;
    public string FingerprintText => Fingerprint is null ? "" : string.Format(Strings.Error_Code, Fingerprint);

    /// <summary>The panel under the card has something to say: where the report is, the error's code, or both.</summary>
    public bool HasReportInfo => HasLog || HasFingerprint || HasMore;

    /// <summary>Errors that were on screen or counted before this one took their place (it is more severe).</summary>
    public int EarlierErrors { get; }

    /// <summary>Errors that arrived while this card was up; they are counted here and do not replace it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMore), nameof(MoreText), nameof(HasReportInfo))]
    private int _moreErrors;

    private string? _latest;
    private int _withoutReport;

    public bool HasMore => MoreErrors > 0 || EarlierErrors > 0;

    /// <summary>"+2 more errors since this one (latest: …)" and/or "1 error before this one"; empty when there are none.</summary>
    public string MoreText
    {
        get
        {
            var parts = new List<string>();
            if (EarlierErrors > 0) parts.Add(Plural.Format(EarlierErrors, Strings.Error_Earlier_One, Strings.Error_Earlier_Other));
            if (MoreErrors > 0) parts.Add(Plural.Format(MoreErrors, Strings.Error_More_One, Strings.Error_More_Other, _latest ?? ""));
            if (parts.Count == 0) return "";
            // Only what is true: later errors past a limit, or whose report could not be written, have none.
            var reports = _withoutReport == 0
                ? Strings.Error_AllReports
                : MoreErrors - _withoutReport + EarlierErrors > 0
                    ? Strings.Error_SomeReports
                    : Strings.Error_NoReports;
            return string.Format(Strings.Error_Summary, string.Join(Strings.Common_ClauseSeparator, parts), reports);
        }
    }

    /// <summary>Counts an error that arrived while this card is up.</summary>
    /// <param name="hasReport">False when no report was written for it (past the limit, or the write failed).</param>
    public void AddFollowUp(ErrorCard card, string? fingerprint, bool hasReport = true)
    {
        if (!hasReport) _withoutReport++;
        _latest = string.IsNullOrWhiteSpace(fingerprint) ? card.Name : string.Format(Strings.Error_LatestWithCode, card.Name, fingerprint);
        MoreErrors++;
    }
    public bool CanQuit { get; }
    /// <summary>Shown on screen (and so in screenshots): the path with the home folder and user name taken out.</summary>
    public string LogText => LogPath is null ? "" : string.Format(Strings.Error_SavedTo, Redactor.Machine.Redact(LogPath));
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
                ? Strings.Error_Copied
                : Strings.Error_NoClipboard;
        }
        catch (Exception ex)
        {
            CopyStatus = string.Format(Strings.Error_CopyFailed, ex.Message);
        }
    }

    private bool CanOpenLogFolder() => HasLogFolder && _openFolder is not null;

    [RelayCommand(CanExecute = nameof(CanOpenLogFolder))]
    private async Task OpenLogFolder()
    {
        try
        {
            if (!await _openFolder!(LogFolder!))
                CopyStatus = Strings.Error_CantOpenFolder;
        }
        catch (Exception ex)
        {
            CopyStatus = string.Format(Strings.Error_CantOpenFolderBecause, ex.Message);
        }
    }

    /// <summary>The bug report form (.github/ISSUE_TEMPLATE); GitHub fills its fields from query parameters named after their ids.</summary>
    public const string IssueTemplate = "bug_report.yml";

    private const int MaxTitleLength = 120;
    private const int MaxFieldLength = 200;

    /// <summary>
    /// The link "Report on GitHub" opens: the bug report form with the title, version, OS, error card and error code
    /// filled in. The report itself is not in the link (far too long for one): the player pastes it with Copy report.
    /// </summary>
    internal Uri IssueUri()
    {
        var title = $"{Card.Name}: {Details ?? Card.Meaning}";
        if (Fingerprint is not null) title = $"[{Fingerprint}] {title}";
        title = Cut(title.ReplaceLineEndings(" "), MaxTitleLength);
        string os;
        try { os = $"{RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})"; }
        catch (Exception) { os = ""; }
        var query = new List<string> { "template=" + IssueTemplate };
        void Add(string id, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value)) query.Add($"{id}={Uri.EscapeDataString(Cut(value.Trim(), MaxFieldLength))}");
        }
        Add("title", title);
        Add("version", CrashLog.AppVersion);
        Add("os", os);
        Add("error-card", $"{Card.Name} ({Card.Id})");
        Add("error-code", Fingerprint);
        return new Uri($"{IssuesUrl}?{string.Join('&', query)}");
    }

    private static string Cut(string text, int length) => text.Length > length ? text[..(length - 3)] + "..." : text;

    /// <summary>Opens a new GitHub issue titled with the error's code, the card and the error; the report is pasted or attached by the player.</summary>
    [RelayCommand]
    private async Task ReportOnGitHub()
    {
        if (_open is null) return;
        try
        {
            if (!await _open(IssueUri()))
                CopyStatus = Strings.Error_CantOpenGitHub;
        }
        catch (Exception ex)
        {
            CopyStatus = string.Format(Strings.Error_CantOpenGitHubBecause, ex.Message);
        }
    }
}
