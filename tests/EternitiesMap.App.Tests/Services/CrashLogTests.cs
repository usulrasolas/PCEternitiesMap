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
        var log = new CrashLog(_dir);
        log.Write(Thrown("old"), fatal: true);
        Thread.Sleep(2);
        var newest = log.Write(Thrown("new"), fatal: true);
        var seen = new CrashLog(_dir).TakeUnseenFatal();
        Assert.NotNull(seen);
        Assert.False(File.Exists(newest));
        Assert.Contains("new", File.ReadAllText(seen!));
        Assert.Null(new CrashLog(_dir).TakeUnseenFatal());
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
