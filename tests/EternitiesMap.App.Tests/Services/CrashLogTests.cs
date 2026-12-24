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
