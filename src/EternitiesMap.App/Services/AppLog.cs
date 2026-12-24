using System.Globalization;
using System.Text;

namespace EternitiesMap.App.Services;

/// <summary>
/// The app's running log: one line per thing worth knowing when reading a crash report later (start, warnings, the
/// reports written). Lines go to app.log in the logs folder; past <see cref="MaxBytes"/> the file becomes app.log.1
/// (replacing the one before) and a new one is started, so the two never take much more than twice the cap.
/// The newest lines are also kept in memory, for the crash report. Best effort all through: nothing here throws,
/// and a line that can't be written to disk is kept in memory only.
/// </summary>
public sealed class AppLog
{
    public const string FileName = "app.log";
    public const string OldFileName = "app.log.1";
    public const long DefaultMaxBytes = 256 * 1024;
    public const int DefaultKeepLines = 200;
    private const int MaxLineLength = 2000;

    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly object _gate = new();
    private readonly Func<DateTime> _now;
    private readonly Redactor _redactor;
    private readonly Queue<string> _recent = new();
    private readonly int _keepLines;

    public string Folder { get; }
    public long MaxBytes { get; }
    public string FilePath => Path.Combine(Folder, FileName);
    public string OldFilePath => Path.Combine(Folder, OldFileName);

    public AppLog(string folder) : this(folder, () => DateTime.UtcNow, Redactor.ForThisMachine()) { }

    /// <summary>Test seam: the clock, who to redact, and smaller limits.</summary>
    internal AppLog(string folder, Func<DateTime> now, Redactor? redactor = null, long maxBytes = DefaultMaxBytes,
        int keepLines = DefaultKeepLines)
    {
        Folder = folder;
        _now = now;
        _redactor = redactor ?? Redactor.None;
        MaxBytes = Math.Max(1, maxBytes);
        _keepLines = Math.Max(1, keepLines);
    }

    /// <summary>Adds one line, stamped with the time (UTC); the home folder and user name are taken out. Never throws.</summary>
    public void Write(string? message)
    {
        try
        {
            var line = Format(message);
            lock (_gate)
            {
                _recent.Enqueue(line);
                while (_recent.Count > _keepLines) _recent.Dequeue();
                try { Append(line); }
                catch (Exception) { /* no disk, no rights, a folder that is a file: the line stays in memory */ }
            }
        }
        catch (Exception)
        {
            // Must never throw: this is called from crash handlers and from background threads.
        }
    }

    /// <summary>The newest <paramref name="count"/> lines written by this process, oldest first.</summary>
    public IReadOnlyList<string> Tail(int count)
    {
        try
        {
            lock (_gate)
            {
                return _recent.Skip(Math.Max(0, _recent.Count - Math.Max(0, count))).ToList();
            }
        }
        catch (Exception)
        {
            return [];
        }
    }

    private string Format(string? message)
    {
        var now = _now();
        var utc = now.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(now, DateTimeKind.Utc) : now.ToUniversalTime();
        // One entry, one line: the tail in a report and the size cap both count lines.
        var text = (message ?? "").ReplaceLineEndings(" ").Trim();
        if (text.Length > MaxLineLength) text = text[..MaxLineLength] + "…";
        return $"{utc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture)} {_redactor.Redact(text).ReplaceLineEndings(" ")}";
    }

    private void Append(string line)
    {
        Directory.CreateDirectory(Folder);
        var bytes = Utf8.GetBytes(line + "\n");
        var file = new FileInfo(FilePath);
        // The size on disk, not a count kept here: a second running copy of the app writes to the same file.
        if (file.Exists && file.Length > 0 && file.Length + bytes.Length > MaxBytes)
            File.Move(FilePath, OldFilePath, overwrite: true);
        using var stream = new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        stream.Write(bytes);
    }
}
