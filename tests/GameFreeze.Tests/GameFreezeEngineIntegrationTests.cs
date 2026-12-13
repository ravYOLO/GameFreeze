using System.Diagnostics;
using GameFreeze.Core.Models;
using GameFreeze.Core.Native;
using GameFreeze.Core.Services;

namespace GameFreeze.Tests;

internal sealed class FakeProcessControl : IProcessControl
{
    public int CurrentProcessId => 9999;
    public List<ProcessSnapshot> Running { get; set; } = [];
    public int? ForegroundPid { get; set; }
    public List<int> SuspendedPids { get; } = [];
    public List<int> ResumedPids { get; } = [];

    public IReadOnlyList<ProcessSnapshot> GetRunningProcesses() => Running;
    public int? GetForegroundProcessId() => ForegroundPid;
    public long? TryGetProcessStartTimeUtcTicks(int pid) => Running.FirstOrDefault(p => p.Pid == pid)?.StartTimeUtcTicks;

    public bool SuspendProcess(int pid)
    {
        SuspendedPids.Add(pid);
        return true;
    }

    public bool ResumeProcess(int pid)
    {
        ResumedPids.Add(pid);
        return true;
    }

    public long TrimWorkingSet(int pid) => 64L * 1024 * 1024;
}

public class GameFreezeEngineIntegrationTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "gf_eng_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void EngineFreezesWhenGameFocusedPausesOnAltTabAndResumesOnExit()
    {
        var journal = new FrozenStateJournal(Path.Combine(_tempDir, "journal.json"));
        var fake = new FakeProcessControl
        {
            Running =
            [
                new(100, "robloxplayerbeta", 400_000_000, 10),
                new(200, "chrome", 500_000_000, 20),
                new(300, "steamwebhelper", 200_000_000, 30)
            ],
            ForegroundPid = 100
        };

        var engine = new GameFreezeEngine(fake, journal, FreezeConfig.CreateDefault());

        // 1. Game focused -> freezes background apps.
        var snap1 = engine.Tick();
        Assert.Equal(EngineMode.Freezing, snap1.Mode);
        Assert.Equal(2, snap1.FrozenProcesses.Count);
        Assert.Equal(128.0, snap1.TotalFreedMb);
        Assert.Equal([200, 300], fake.SuspendedPids);

        // 2. Alt+Tab away from game -> instantly resumes background apps.
        fake.ForegroundPid = 200;
        var snap2 = engine.Tick();
        Assert.Equal(EngineMode.PausedOnAltTab, snap2.Mode);
        Assert.Empty(snap2.FrozenProcesses);
        Assert.Equal([200, 300], fake.ResumedPids);

        // 3. Return to game -> freezes again, then game closes -> resumes all.
        fake.ForegroundPid = 100;
        var snap3 = engine.Tick();
        Assert.Equal(EngineMode.Freezing, snap3.Mode);
        Assert.Equal(2, snap3.FrozenProcesses.Count);

        fake.Running.RemoveAll(p => p.Pid == 100);
        fake.ForegroundPid = null;
        var snap4 = engine.Tick();
        Assert.Equal(EngineMode.Idle, snap4.Mode);
        Assert.Empty(snap4.FrozenProcesses);
    }

    [Fact]
    public void InspectStatusIsReadOnlyAndDoesNotSuspendRunningTargets()
    {
        var journal = new FrozenStateJournal(Path.Combine(_tempDir, "journal_ro.json"));
        var fake = new FakeProcessControl
        {
            Running =
            [
                new(100, "robloxplayerbeta", 400_000_000, 10),
                new(200, "chrome", 500_000_000, 20)
            ],
            ForegroundPid = 100
        };
        var engine = new GameFreezeEngine(fake, journal, FreezeConfig.CreateDefault());

        var snap = engine.InspectStatus();

        Assert.Equal("robloxplayerbeta", snap.ActiveGameName);
        Assert.True(snap.IsGameForeground);
        Assert.Empty(fake.SuspendedPids);
        Assert.Empty(snap.FrozenProcesses);
    }

    [Fact]
    public void RealWin32SuspendTrimAndResumeRoundTripWorksOnChildProcess()
    {
        using var child = Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = "/c ping -n 20 127.0.0.1 >nul",
            UseShellExecute = false,
            CreateNoWindow = true
        })!;

        try
        {
            Thread.Sleep(250);
            var control = new WinProcessControl();
            var startTicks = control.TryGetProcessStartTimeUtcTicks(child.Id);
            Assert.NotNull(startTicks);
            Assert.True(startTicks > 0);

            Assert.True(control.SuspendProcess(child.Id));
            child.Refresh();
            Assert.True(child.Threads.Cast<ProcessThread>().All(t =>
                t.ThreadState == System.Diagnostics.ThreadState.Wait &&
                t.WaitReason == ThreadWaitReason.Suspended));

            // Trimming standby RAM returns >= 0 without failing.
            var freed = control.TrimWorkingSet(child.Id);
            Assert.True(freed >= 0);

            Assert.True(control.ResumeProcess(child.Id));
            Thread.Sleep(150);
            child.Refresh();
            Assert.False(child.HasExited);
        }
        finally
        {
            if (!child.HasExited)
            {
                child.Kill(entireProcessTree: true);
            }
        }
    }
}
