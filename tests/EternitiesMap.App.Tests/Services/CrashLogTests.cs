using System.Globalization;
using EternitiesMap.App.Services;

namespace EternitiesMap.App.Tests.Services;

public sealed class CrashLogTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "emap-crash-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private static Exception Thrown(string message = "boom")
    {
        try { throw new InvalidOperationException(message); }
        catch (Exception ex) { return ex; }
    }

    private static string ReportName(string stamp, int sequence, bool fatal = false) =>
        $"crash-{stamp}{(sequence == 1 ? "" : $"-{sequence}")}{(fatal ? "-fatal" : "")}.txt";

    [Fact]
    public void Write_CreatesFolderAndFile_WithExceptionDetails()
    {
        var path = new CrashLog(_dir).Write(Thrown(), fatal: false);
        Assert.NotNull(path);
        Assert.StartsWith(_dir, path);
        var text = File.ReadAllText(path!);
        Assert.Contains("InvalidOperationException", text);
        Assert.Contains("boom", text);
        Assert.Contains("Eternities Map", text);
        Assert.Null(new CrashLog(_dir).TakeUnseenFatal()); // not fatal: not reported on the next start
    }

    [Fact]
    public void Write_FormatTwo_HeaderHasTheFormatSessionAndFingerprint_AndKeepsTheOlderLines()
    {
        var ex = Thrown();
        var log = new CrashLog(_dir);
        var lines = File.ReadAllLines(log.Write(ex, fatal: false, card: "major-logic — Multiverse Degradation Detected (degraded)")!);

        Assert.Equal("Eternities Map crash report", lines[0]);
        Assert.Equal("Report-Format: 2", lines[1]); // first after the title: a reader checks it before anything else
        Assert.Contains($"Version: {CrashLog.AppVersion}", lines);
        Assert.Contains($"Session: {CrashLog.SessionId}", lines);
        Assert.Contains($"Fingerprint: {ErrorFingerprint.Of(ex)}", lines);
        Assert.Contains("Fatal: no, the app kept running", lines);
        Assert.Contains("Error card (shown, or only named): major-logic — Multiverse Degradation Detected (degraded)", lines);
        Assert.Contains(lines, l => l.StartsWith("Time: ", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("OS: ", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("Runtime: ", StringComparison.Ordinal));
        Assert.Matches("^[0-9a-f]{8}$", CrashLog.SessionId);
        // The sections, in the order a reader gets them.
        var sections = lines.Where(l => l.StartsWith("=====", StringComparison.Ordinal)).ToList();
        Assert.Equal(["===== State =====", "===== Recent log =====", "===== Exception ====="], sections);
    }

    [Fact]
    public void Write_SeveralReportsInOneRun_ShareTheSession_AndTheSameBugSharesTheFingerprint()
    {
        var log = new CrashLog(_dir);
        string Line(string path, string label) => File.ReadAllLines(path).Single(l => l.StartsWith(label, StringComparison.Ordinal));
        var first = log.Write(Thrown("one"), fatal: false)!;
        var second = log.Write(Thrown("two"), fatal: false)!;
        var other = log.Write(new FormatException("never thrown"), fatal: false)!;

        Assert.Equal(Line(first, "Session: "), Line(other, "Session: "));
        Assert.Equal(Line(first, "Fingerprint: "), Line(second, "Fingerprint: "));
        Assert.NotEqual(Line(first, "Fingerprint: "), Line(other, "Fingerprint: "));
    }

    [Fact]
    public void Write_RecentLog_IsItsOwnSection_BeforeTheException()
    {
        var text = File.ReadAllText(new CrashLog(_dir).Write(Thrown(), fatal: false, "state", null, ["12:00 started", "12:01 warned"])!);
        var recent = text.IndexOf("===== Recent log =====", StringComparison.Ordinal);
        Assert.True(text.IndexOf("===== State =====", StringComparison.Ordinal) < recent);
        Assert.True(recent < text.IndexOf("12:00 started", StringComparison.Ordinal));
        Assert.True(text.IndexOf("12:00 started", StringComparison.Ordinal) < text.IndexOf("12:01 warned", StringComparison.Ordinal));
        Assert.True(text.IndexOf("12:01 warned", StringComparison.Ordinal) < text.IndexOf("===== Exception =====", StringComparison.Ordinal));

        var empty = File.ReadAllText(new CrashLog(_dir).Write(Thrown(), fatal: false)!);
        Assert.Contains($"===== Recent log ====={Environment.NewLine}(nothing logged)", empty);
    }

    [Fact]
    public void Write_TakesTheHomeFolderUserNameAndPlayerNames_OutOfTheWholeBody()
    {
        var log = new CrashLog(_dir, () => DateTime.UtcNow, new Redactor("/home/annika", "annika", ignoreCase: false));
        var ex = Thrown("Couldn't read /home/annika/.local/share/EternitiesMap/packs/mine/pack.json for Ann");
        var state = "Players: Ann, Annabel; active: Annabel\nRecent messages (newest first):\n  Ann's turn\n  Annabel rolled chaos";

        var text = File.ReadAllText(log.Write(ex, fatal: false, state, null,
            ["03:04 Images: /home/annika/cache/x.png unreadable", "03:05 /mnt/annika/y by Annabel"], ["Ann", "Annabel"])!);

        Assert.DoesNotContain("annika", text);
        Assert.DoesNotContain("Ann", text); // neither player, in the state, the log or the exception
        Assert.Contains("Players: Player 1, Player 2; active: Player 2", text);
        Assert.Contains("  Player 1's turn", text);
        Assert.Contains("  Player 2 rolled chaos", text);
        Assert.Contains("03:04 Images: ~/cache/x.png unreadable", text);
        Assert.Contains("03:05 /mnt/<user>/y by Player 2", text);
        Assert.Contains("Couldn't read ~/.local/share/EternitiesMap/packs/mine/pack.json for Player 1", text);
        Assert.Contains("InvalidOperationException", text);
    }

    [Fact]
    public void Write_TheHeader_IsNotRedacted_AndSaysWhatWasTakenOutAndWhatCanRemain()
    {
        // A player called like a word of the header must not rewrite the header.
        var log = new CrashLog(_dir, () => DateTime.UtcNow, Redactor.None);
        var lines = File.ReadAllLines(log.Write(Thrown(), fatal: true, "Fatal Version", null, null, ["Fatal", "Version", "Session"])!);

        Assert.Contains($"Version: {CrashLog.AppVersion}", lines);
        Assert.Contains($"Session: {CrashLog.SessionId}", lines);
        Assert.Contains("Fatal: yes, the app closed", lines);
        Assert.Contains("Player 1 Player 2", lines); // the state is
        var review = lines.Single(l => l.StartsWith("Please review this report before sending it", StringComparison.Ordinal));
        Assert.Contains("home folder", review);
        Assert.Contains("user name", review);
        Assert.Contains("players' names", review);
        Assert.Contains("card-set folders", review);
        Assert.Contains("UTC offset", review);
    }

    [Fact]
    public void Write_RedactionFails_StillWritesTheReport_AndSaysSo()
    {
        var path = new CrashLog(_dir).Write(Thrown(), fatal: false, "the state", null, null, new ThrowingNames());
        var text = File.ReadAllText(path!);
        Assert.Contains("REDACTION INCOMPLETE: could not take out the player names (InvalidOperationException)", text);
        Assert.Contains("the state", text);
        Assert.Contains("boom", text);
        // The header no longer promises a clean report.
        Assert.Contains("READ THIS REPORT BEFORE SENDING IT. Part of it could not be cleaned", text);
        Assert.DoesNotContain("Taken out automatically", text);
    }

    /// <summary>The log the app really makes (no redactor handed in) cleans with this machine's home folder.</summary>
    [Fact]
    public void Write_DefaultLog_TakesOutThisMachinesHomeFolder()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify)
            .TrimEnd('/', '\\');
        if (home.Length < 4) return; // a container running as root in "/": nothing to take out
        var inside = home + "/packs/secret-file.png";
        var path = new CrashLog(_dir).Write(new IOException($"cannot read {inside}"), fatal: false, $"state mentions {inside}");
        var text = File.ReadAllText(path!);
        Assert.Contains("~/packs/secret-file.png", text);
        Assert.DoesNotContain(inside, text);
    }

    [Fact]
    public void Write_NeverThrows_ForAnExceptionThatThrowsWhenRead()
    {
        var path = new CrashLog(_dir).Write(new Unreadable(), fatal: false);
        Assert.NotNull(path);
        var text = File.ReadAllText(path!);
        Assert.Contains(typeof(Unreadable).FullName!, text);
        Assert.Matches(@"Fingerprint: [0-9a-f]{8}", text);
    }

    [Fact]
    public void ReadFingerprint_ReadsAReportsCode_AndIsNullForAnythingElse()
    {
        var ex = Thrown();
        var path = new CrashLog(_dir).Write(ex, fatal: true)!;
        Assert.Equal(ErrorFingerprint.Of(ex), CrashLog.ReadFingerprint(path));

        var old = Path.Combine(_dir, "old.txt");
        File.WriteAllText(old, "Eternities Map crash report\nVersion: 1\n\n===== Exception =====\nSystem.Exception: x\n");
        Assert.Null(CrashLog.ReadFingerprint(old)); // a report from before the code existed
        File.WriteAllText(old, "Fingerprint: <script>\n");
        Assert.Null(CrashLog.ReadFingerprint(old));
        Assert.Null(CrashLog.ReadFingerprint(Path.Combine(_dir, "missing.txt")));
        Assert.Null(CrashLog.ReadFingerprint(_dir));
        Assert.Null(CrashLog.ReadFingerprint(null));
        Assert.Null(CrashLog.ReadFingerprint(""));
    }

    private sealed class Unreadable : Exception
    {
        public override string Message => throw new InvalidOperationException("message");
        public override string? StackTrace => throw new InvalidOperationException("trace");
        public override string ToString() => throw new InvalidOperationException("text");
    }

    private sealed class ThrowingNames : IReadOnlyList<string>
    {
        public int Count => throw new InvalidOperationException("names");
        public string this[int index] => throw new InvalidOperationException();
        public IEnumerator<string> GetEnumerator() => throw new InvalidOperationException();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => throw new InvalidOperationException();
    }

    [Fact]
    public void Fatal_IsReportedOnce_OnTheNextStart()
    {
        var written = new CrashLog(_dir).Write(Thrown(), fatal: true);
        var next = new CrashLog(_dir);
        var seen = next.TakeUnseenFatal();
        Assert.NotNull(seen);
        Assert.True(File.Exists(seen));
        Assert.False(File.Exists(written)); // renamed so it isn't reported again
        Assert.Contains("boom", File.ReadAllText(seen!));
        Assert.Null(new CrashLog(_dir).TakeUnseenFatal());
    }

    [Fact]
    public void Fatal_MultipleUnseen_OnlyNewestIsReturned_AllMarkedSeen()
    {
        var now = new DateTime(2026, 1, 2, 3, 4, 5, 678);
        var log = new CrashLog(_dir, () => now);
        log.Write(Thrown("old"), fatal: true);
        now = now.AddMilliseconds(2);
        var newest = log.Write(Thrown("new"), fatal: true);
        var seen = new CrashLog(_dir, () => now).TakeUnseenFatal();
        Assert.NotNull(seen);
        Assert.False(File.Exists(newest));
        Assert.Contains("new", File.ReadAllText(seen!));
        Assert.Null(new CrashLog(_dir, () => now).TakeUnseenFatal());
    }

    [Fact]
    public void Fatal_SameTimestampMultipleReports_NewestSequenceIsReturned_AllMarkedSeen()
    {
        const string stamp = "20260102-030405-678";
        var now = new DateTime(2026, 1, 2, 3, 4, 5, 678);
        var log = new CrashLog(_dir, () => now);
        var written = Enumerable.Range(0, 12).Select(i => log.Write(Thrown("crash " + i), fatal: true)).ToList();
        Assert.All(written, path => Assert.NotNull(path));
        Assert.EndsWith(ReportName(stamp, 1, fatal: true), written[0]);
        Assert.EndsWith(ReportName(stamp, 12, fatal: true), written[11]);

        var seen = new CrashLog(_dir, () => now).TakeUnseenFatal();

        Assert.Equal(Path.Combine(_dir, $"crash-{stamp}-12-fatal-seen.txt"), seen);
        Assert.Contains("crash 11", File.ReadAllText(seen!));
        Assert.Equal(12, Directory.GetFiles(_dir, "crash-*-seen.txt").Length);
        Assert.Empty(Directory.GetFiles(_dir, "crash-*-fatal.txt")); // all marked seen
        Assert.Null(new CrashLog(_dir, () => now).TakeUnseenFatal());
    }

    [Fact]
    public void Prune_KeepsNewestByTimestampThenSequence()
    {
        const string firstStamp = "20260102-030405-678";
        const string secondStamp = "20260102-030405-679";
        var now = new DateTime(2026, 1, 2, 3, 4, 5, 678);
        var log = new CrashLog(_dir, () => now);
        for (var i = 1; i <= 15; i++) log.Write(Thrown("first " + i), fatal: false);
        now = now.AddMilliseconds(1);
        for (var i = 1; i <= 10; i++) log.Write(Thrown("second " + i), fatal: false);

        var expected = Enumerable.Range(6, 10).Select(n => Path.Combine(_dir, ReportName(firstStamp, n)))
            .Concat(Enumerable.Range(1, 10).Select(n => Path.Combine(_dir, ReportName(secondStamp, n))))
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();
        var actual = Directory.GetFiles(_dir, "crash-*.txt").OrderBy(p => p, StringComparer.Ordinal).ToList();

        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task Write_ConcurrentSameTimestamp_CreatesOneFilePerWrite()
    {
        var now = new DateTime(2026, 1, 2, 3, 4, 5, 678);
        var log = new CrashLog(_dir, () => now);
        const int count = 16;

        var tasks = Enumerable.Range(0, count)
            .Select(i => Task.Run(() => log.Write(Thrown("concurrent " + i), fatal: false)))
            .ToArray();
        var paths = await Task.WhenAll(tasks);

        Assert.All(paths, path => Assert.NotNull(path));
        Assert.Equal(count, paths.Distinct().Count());
        Assert.Equal(count, Directory.GetFiles(_dir, "crash-*.txt").Length);
    }

    [Fact]
    public void Write_NeverThrows_WhenTheFolderCantBeCreated()
    {
        var file = Path.Combine(Path.GetTempPath(), "emap-crash-file-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(file, "x"); // a file where the folder should be
        try { Assert.Null(new CrashLog(file).Write(Thrown(), fatal: true)); }
        finally { File.Delete(file); }
    }

    [Fact]
    public void Write_PublicClock_UsesUtcTimestamps()
    {
        var path = new CrashLog(_dir).Write(Thrown(), fatal: false)!;
        var line = File.ReadAllLines(path).Single(l => l.StartsWith("Time: ", StringComparison.Ordinal));
        var timestamp = line["Time: ".Length..].Split(' ')[0];

        Assert.EndsWith("Z", timestamp, StringComparison.Ordinal);
        var utc = DateTime.Parse(timestamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        Assert.Equal(DateTimeKind.Utc, utc.Kind);
        // The player's own clock time follows, with its offset, so "around 8 pm" in a bug report can be matched.
        var local = utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture);
        Assert.Contains($"(UTC; local {local})", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Write_MultipleInstancesSameTimestamp_CreatesOneFilePerWrite()
    {
        var now = new DateTime(2026, 1, 2, 3, 4, 5, 678);
        const int instances = 4;
        const int perInstance = 4;
        var logs = Enumerable.Range(0, instances).Select(_ => new CrashLog(_dir, () => now)).ToList();
        using var start = new ManualResetEventSlim(false);

        var tasks = logs.SelectMany((log, instance) => Enumerable.Range(0, perInstance).Select(i => Task.Run(() =>
        {
            start.Wait();
            return log.Write(Thrown($"instance {instance} write {i}"), fatal: false);
        }))).ToArray();
        start.Set();
        var paths = await Task.WhenAll(tasks);

        Assert.All(paths, path => Assert.NotNull(path));
        Assert.Equal(instances * perInstance, paths.Distinct().Count());
        var files = Directory.GetFiles(_dir, "crash-*.txt");
        Assert.Equal(instances * perInstance, files.Length);
        var text = string.Join("\n", files.Select(File.ReadAllText));
        for (var instance = 0; instance < instances; instance++)
            for (var i = 0; i < perInstance; i++)
                Assert.Contains($"instance {instance} write {i}", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TakeUnseenFatal_ClockMovedBackward_StillReturnsNewestWrittenReport()
    {
        var now = new DateTime(2026, 1, 2, 3, 4, 5, 678);
        var log = new CrashLog(_dir, () => now);
        log.Write(Thrown("first"), fatal: true);
        Thread.Sleep(20); // distinct filesystem write times
        now = now.AddMinutes(-10);
        var backwards = log.Write(Thrown("written later with an older filename"), fatal: true)!;
        Assert.Contains("20260102-025405-678", Path.GetFileName(backwards));

        var seen = new CrashLog(_dir).TakeUnseenFatal();

        Assert.NotNull(seen);
        Assert.Contains("written later with an older filename", File.ReadAllText(seen!));
        Assert.False(File.Exists(backwards));
        Assert.Empty(Directory.GetFiles(_dir, "crash-*-fatal.txt"));
    }

    [Fact]
    public void Prune_ClockMovedBackward_NeverDeletesJustWrittenReport()
    {
        var now = new DateTime(2026, 2, 1, 0, 0, 0);
        var log = new CrashLog(_dir, () => now);
        for (var i = 0; i < CrashLog.KeepReports; i++)
        {
            log.Write(Thrown("newer " + i), fatal: false);
            now = now.AddMilliseconds(1);
        }
        now = now.AddDays(-1); // its filename now sorts as the oldest report
        Thread.Sleep(20);
        var backwards = log.Write(Thrown("backward clock"), fatal: false)!;

        Assert.NotNull(backwards);
        Assert.True(File.Exists(backwards));
        var remaining = Directory.GetFiles(_dir, "crash-*.txt");
        Assert.Equal(CrashLog.KeepReports, remaining.Length);
        Assert.Contains(backwards, remaining);
    }

    [Fact]
    public void TakeUnseenFatal_ExistingSeenFile_IsNotOverwritten()
    {
        var written = new CrashLog(_dir).Write(Thrown("fresh crash"), fatal: true)!;
        var existingSeen = written[..^".txt".Length] + "-seen.txt";
        File.WriteAllText(existingSeen, "older seen report");

        var seen = new CrashLog(_dir).TakeUnseenFatal();

        Assert.NotNull(seen);
        Assert.NotEqual(existingSeen, seen);
        Assert.True(File.Exists(seen));
        Assert.Contains("fresh crash", File.ReadAllText(seen!));
        Assert.Equal("older seen report", File.ReadAllText(existingSeen));
        Assert.False(File.Exists(written));
    }

    [Fact]
    public async Task TakeUnseenFatal_MultipleInstances_AreAtomicAndLoseNoReports()
    {
        var now = new DateTime(2026, 1, 2, 3, 4, 5, 678);
        var log = new CrashLog(_dir, () => now);
        log.Write(Thrown("newest crash"), fatal: true);
        Thread.Sleep(20);
        now = now.AddMilliseconds(1);
        log.Write(Thrown("older crash"), fatal: true);
        using var start = new ManualResetEventSlim(false);

        var tasks = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            start.Wait();
            return new CrashLog(_dir).TakeUnseenFatal();
        })).ToArray();
        start.Set();
        var results = await Task.WhenAll(tasks);

        Assert.All(results.Where(r => r is not null), seen => Assert.True(File.Exists(seen)));
        Assert.Empty(Directory.GetFiles(_dir, "crash-*-fatal.txt"));
        var seenFiles = Directory.GetFiles(_dir, "crash-*-seen.txt");
        Assert.Equal(2, seenFiles.Length);
        var text = string.Join("\n", seenFiles.Select(File.ReadAllText));
        Assert.Contains("newest crash", text);
        Assert.Contains("older crash", text);
    }
}
