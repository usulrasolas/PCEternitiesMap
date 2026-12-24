using EternitiesMap.App.Services;

namespace EternitiesMap.App.Tests.Services;

public sealed class SessionMarkerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "emap-marker-" + Guid.NewGuid().ToString("N"));
    private readonly HashSet<int> _running = [];
    private DateTime _now = new(2026, 12, 24, 20, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private SessionMarker Marker(int pid) => new(_dir, pid, _running.Contains, () => _now);

    private string[] Markers() => Directory.Exists(_dir)
        ? Directory.GetFiles(_dir, "session-*.lock").Select(f => Path.GetFileName(f)!).Order().ToArray()
        : [];

    [Fact]
    public void Begin_FirstEverStart_NothingToTell_AndLeavesItsMarker()
    {
        Assert.Null(Marker(100).Begin("2.0.1"));
        Assert.Equal(["session-100.lock"], Markers());
    }

    [Fact]
    public void End_RemovesTheMarker_SoTheNextStartHasNothingToTell()
    {
        var first = Marker(100);
        first.Begin("2.0.1");
        first.End();
        Assert.Empty(Markers());

        Assert.Null(Marker(101).Begin("2.0.1"));
    }

    [Fact]
    public void Begin_MarkerOfAProcessThatIsGone_IsToldOnce_WithWhenItStartedAndItsVersion()
    {
        Marker(100).Begin("2.0.1-preview+abc"); // never ended: the process died
        _now = _now.AddHours(1);

        var previous = Marker(200).Begin("2.0.1");

        Assert.NotNull(previous);
        Assert.Equal(100, previous!.ProcessId);
        Assert.Equal(new DateTime(2026, 12, 24, 20, 0, 0, DateTimeKind.Utc), previous.StartedUtc);
        Assert.Equal(DateTimeKind.Utc, previous.StartedUtc!.Value.Kind);
        Assert.Equal("2.0.1-preview+abc", previous.Version);
        Assert.Equal(["session-200.lock"], Markers());

        // Told once: a third start hears nothing about process 100 (200 is still running).
        _running.Add(200);
        Assert.Null(Marker(300).Begin("2.0.1"));
    }

    [Fact]
    public void Begin_MarkerOfAnotherWindowStillOpen_IsLeftAlone_AndNotTold()
    {
        Marker(100).Begin("2.0.1");
        _running.Add(100);

        Assert.Null(Marker(200).Begin("2.0.1"));

        Assert.Equal(["session-100.lock", "session-200.lock"], Markers());
    }

    [Fact]
    public void End_OnlyRemovesItsOwnMarker()
    {
        Marker(100).Begin("2.0.1");
        _running.Add(100);
        var second = Marker(200);
        second.Begin("2.0.1");

        second.End();

        Assert.Equal(["session-100.lock"], Markers());
    }

    [Fact]
    public void Begin_OldMarkerWithThisProcesssOwnNumber_IsAnEarlierSession_NotThisOne()
    {
        Marker(100).Begin("old");
        _running.Add(100); // "running" is this very process: the system reused the number
        _now = _now.AddDays(1);

        var previous = Marker(100).Begin("new");

        Assert.Equal("old", previous?.Version);
        Assert.Contains("version=new", File.ReadAllText(Path.Combine(_dir, "session-100.lock")));
    }

    [Fact]
    public void Begin_SeveralLeftBehind_TellsTheMostRecent_AndClearsThemAll()
    {
        // Three windows open at once, started at different times; then all three die.
        _running.UnionWith([100, 101, 102]);
        Marker(100).Begin("a");
        _now = _now.AddHours(2);
        Marker(101).Begin("b");
        _now = _now.AddHours(-1);
        Marker(102).Begin("c");
        _running.Clear();

        var previous = Marker(200).Begin("d");

        Assert.Equal("b", previous?.Version);
        Assert.Equal(["session-200.lock"], Markers());
    }

    [Fact]
    public void Begin_FilesThatAreNotMarkers_AreIgnoredAndKept()
    {
        Directory.CreateDirectory(_dir);
        foreach (var name in new[] { "session-.lock", "session-abc.lock", "session--5.lock", "session-12.lock.bak", "crash-1.txt", "app.log" })
            File.WriteAllText(Path.Combine(_dir, name), "x");

        Assert.Null(Marker(200).Begin("v"));

        Assert.Equal(7, Directory.GetFiles(_dir).Length);
    }

    [Fact]
    public void Begin_MarkerThatCannotBeUnderstood_StillMeansASessionDidNotClose()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllBytes(Path.Combine(_dir, "session-100.lock"), [0xFF, 0xFE, 0x00, 0x01]);

        var previous = Marker(200).Begin("v");

        Assert.Equal(100, previous?.ProcessId);
        Assert.Null(previous!.StartedUtc);
        Assert.Null(previous.Version);
    }

    [Fact]
    public void Begin_WhenRunningCannotBeTold_SaysNothing_RatherThanCryWolf()
    {
        Marker(100).Begin("v");
        var marker = new SessionMarker(_dir, 200, _ => throw new InvalidOperationException("no access"), () => _now);

        Assert.Null(marker.Begin("v"));

        Assert.Equal(["session-100.lock", "session-200.lock"], Markers());
    }

    [Fact]
    public void BeginAndEnd_NeverThrow_WhenTheFolderCannotBeUsed()
    {
        var file = Path.Combine(Path.GetTempPath(), "emap-marker-file-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(file, "a file where the folder should be");
        try
        {
            var marker = new SessionMarker(file, 100, _ => false, () => _now);
            Assert.Null(marker.Begin("v"));
            marker.End();
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void RealProcessCheck_ThisProcessIsThisAppRunning_AndANumberNothingHasIsNot()
    {
        Assert.True(SessionMarker.IsThisAppRunning(Environment.ProcessId));
        Assert.False(SessionMarker.IsThisAppRunning(int.MaxValue));
    }

    [Fact]
    public void RealProcessCheck_AnotherProgramWearingTheNumber_IsNotThisApp()
    {
        // Any other live process will do: its name is not this test host's.
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        var other = System.Diagnostics.Process.GetProcesses()
            .FirstOrDefault(p => { try { return p.Id != self.Id && !p.HasExited && p.ProcessName != self.ProcessName; } catch (Exception) { return false; } });
        if (other is null) return; // nothing else visible (a locked-down sandbox): nothing to check
        Assert.False(SessionMarker.IsThisAppRunning(other.Id));
    }

    [Fact]
    public void PublicConstructor_UsesTheRealCheck_SoAMarkerOfThisLiveProcessIsLeftForAnotherInstance()
    {
        new SessionMarker(_dir).Begin("mine"); // this test process, really running
        var other = new SessionMarker(_dir, int.MaxValue, SessionMarker.IsThisAppRunning, () => _now);

        Assert.Null(other.Begin("other"));

        Assert.Equal(2, Markers().Length);
    }
}
