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
}
