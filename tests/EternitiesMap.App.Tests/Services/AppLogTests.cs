using EternitiesMap.App.Services;

namespace EternitiesMap.App.Tests.Services;

public sealed class AppLogTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "emap-applog-" + Guid.NewGuid().ToString("N"));
    private DateTime _now = new(2026, 1, 2, 3, 4, 5, 678, DateTimeKind.Utc);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private AppLog Log(long maxBytes = AppLog.DefaultMaxBytes, int keepLines = AppLog.DefaultKeepLines, Redactor? redactor = null) =>
        new(_dir, () => _now, redactor, maxBytes, keepLines);

    [Fact]
    public void Write_CreatesTheFolder_AndAppendsLinesStampedInUtc()
    {
        var log = Log();
        log.Write("first");
        _now = _now.AddSeconds(1);
        log.Write("second");

        Assert.Equal(Path.Combine(_dir, "app.log"), log.FilePath);
        Assert.Equal(["2026-01-02T03:04:05.678Z first", "2026-01-02T03:04:06.678Z second"], File.ReadAllLines(log.FilePath));
    }

    [Fact]
    public void Write_LocalClock_IsWrittenAsUtc()
    {
        var local = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Local);
        new AppLog(_dir, () => local).Write("x");
        Assert.StartsWith(local.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss"), File.ReadAllLines(Path.Combine(_dir, "app.log"))[0]);
    }

    [Fact]
    public void Write_AMessageOfSeveralLines_IsOneLine()
    {
        var log = Log();
        log.Write("one\r\ntwo\nthree");
        log.Write(null);
        var lines = File.ReadAllLines(log.FilePath);
        Assert.Equal(2, lines.Length);
        Assert.EndsWith(" one two three", lines[0]);
    }

    [Fact]
    public void Write_AnotherInstance_AppendsToTheSameFile()
    {
        Log().Write("yesterday");
        Log().Write("today");
        Assert.Equal(2, File.ReadAllLines(Path.Combine(_dir, "app.log")).Length);
    }

    [Fact]
    public void Write_PastTheCap_RollsToOneOldFile_AndKeepsExactlyOne()
    {
        var log = Log(maxBytes: 200);
        var line = new string('x', 50); // 25 for the stamp and space, 1 for the newline: 77 bytes a line

        log.Write(line + "1");
        log.Write(line + "2");
        Assert.False(File.Exists(log.OldFilePath)); // 154 bytes: under the cap
        log.Write(line + "3");

        Assert.EndsWith("3", Assert.Single(File.ReadAllLines(log.FilePath)));
        Assert.Equal(2, File.ReadAllLines(log.OldFilePath).Length);

        log.Write(line + "4");
        log.Write(line + "5"); // rolls again: the old file is replaced, not numbered on
        Assert.EndsWith("5", Assert.Single(File.ReadAllLines(log.FilePath)));
        Assert.Equal(["3", "4"], File.ReadAllLines(log.OldFilePath).Select(l => l[^1..]));
        Assert.Equal(["app.log", "app.log.1"], Directory.GetFiles(_dir).Select(Path.GetFileName).Order());
        Assert.True(new FileInfo(log.FilePath).Length <= 200);
        Assert.True(new FileInfo(log.OldFilePath).Length <= 200);
    }

    [Fact]
    public void Write_OneLineLongerThanTheCap_IsStillWritten()
    {
        var log = Log(maxBytes: 10);
        log.Write("a line longer than the whole cap");
        log.Write("and another");
        Assert.EndsWith("and another", Assert.Single(File.ReadAllLines(log.FilePath)));
        Assert.EndsWith("a line longer than the whole cap", Assert.Single(File.ReadAllLines(log.OldFilePath)));
    }

    [Fact]
    public void DefaultCap_Is256Kilobytes()
    {
        Assert.Equal(256 * 1024, AppLog.DefaultMaxBytes);
        Assert.Equal(AppLog.DefaultMaxBytes, new AppLog(_dir).MaxBytes);
    }

    [Fact]
    public void Tail_GivesTheNewestLines_OldestFirst_FromMemory()
    {
        var log = Log(keepLines: 5);
        for (var i = 1; i <= 8; i++) log.Write("line " + i);
        File.Delete(log.FilePath); // the tail does not read the file

        Assert.Equal(["line 6", "line 7", "line 8"], log.Tail(3).Select(l => l[25..]));
        Assert.Equal(["line 4", "line 5", "line 6", "line 7", "line 8"], log.Tail(50).Select(l => l[25..])); // only 5 are kept
        Assert.Empty(log.Tail(0));
        Assert.Empty(log.Tail(-1));
        Assert.Empty(Log().Tail(10));
    }

    [Fact]
    public void Write_TakesOutTheHomeFolderAndTheUserName()
    {
        var log = Log(redactor: new Redactor("/home/annika", "annika", false));
        log.Write("Images: /home/annika/.local/share/EternitiesMap/cache/x.png is not an image (owner annika)");
        var expected = "Images: ~/.local/share/EternitiesMap/cache/x.png is not an image (owner <user>)";
        Assert.EndsWith(expected, File.ReadAllText(log.FilePath).TrimEnd());
        Assert.EndsWith(expected, log.Tail(1)[0]);
    }

    [Fact]
    public async Task Write_FromManyThreads_LosesNothing_AndNeverThrows()
    {
        var log = Log(keepLines: 10_000);
        const int writers = 8, each = 100;

        await Task.WhenAll(Enumerable.Range(0, writers).Select(w => Task.Run(() =>
        {
            for (var i = 0; i < each; i++) log.Write($"writer {w} line {i}");
        })));

        var lines = File.ReadAllLines(log.FilePath);
        Assert.Equal(writers * each, lines.Length);
        Assert.Equal(writers * each, lines.Select(l => l[25..]).Distinct().Count()); // whole lines, none torn or doubled
        Assert.All(lines, l => Assert.Matches(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{3}Z writer \d line \d+$", l));
        Assert.Equal(writers * each, log.Tail(10_000).Count);
    }

    [Fact]
    public async Task Write_FromManyThreads_WhileRolling_KeepsBothFilesWhole()
    {
        var log = Log(maxBytes: 2_000);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(w => Task.Run(() =>
        {
            for (var i = 0; i < 100; i++) log.Write($"writer {w} line {i}");
        })));

        var lines = File.ReadAllLines(log.OldFilePath).Concat(File.ReadAllLines(log.FilePath)).ToList();
        Assert.All(lines, l => Assert.Matches(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{3}Z writer \d line \d+$", l));
        Assert.Equal(lines.Count, lines.Distinct().Count());
        Assert.True(new FileInfo(log.FilePath).Length <= 2_000);
        Assert.True(new FileInfo(log.OldFilePath).Length <= 2_000);
    }

    [Fact]
    public void Write_NeverThrows_WhenTheFolderCantBeCreated_AndKeepsTheLineInMemory()
    {
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, "not-a-folder");
        File.WriteAllText(file, "x"); // a file where the folder should be
        var log = new AppLog(Path.Combine(file, "logs"), () => _now);

        log.Write("still here");

        Assert.EndsWith("still here", Assert.Single(log.Tail(10)));
        Assert.Equal("x", File.ReadAllText(file));
    }

    [Fact]
    public void Write_NeverThrows_WhenTheClockThrows()
    {
        var log = new AppLog(_dir, () => throw new InvalidOperationException("no clock"));
        log.Write("lost");
        Assert.Empty(log.Tail(10));
    }
}
