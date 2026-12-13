using System.Diagnostics;
using GameFreeze.Core.Models;
using GameFreeze.Core.Native;
using GameFreeze.Core.Services;

namespace GameFreeze.Tests;

internal sealed class FakeProcessControl : IProcessControl
{
    public static readonly Guid BalancedScheme = new("381b4222-f694-41f0-9685-ff5bb260df2e");
    public static readonly Guid HighPerfScheme = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");

    public int CurrentProcessId => 9999;
    public List<ProcessSnapshot> Running { get; set; } = [];
    public int? ForegroundPid { get; set; }
    public List<int> SuspendedPids { get; } = [];
    public List<int> ResumedPids { get; } = [];
    public List<(int Pid, int Priority)> PriorityCalls { get; } = [];
    public List<(int Pid, bool Enable)> EcoQoSCalls { get; } = [];
    public List<Guid> SetPowerSchemeCalls { get; } = [];
    public Guid ActiveScheme { get; set; } = BalancedScheme;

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
    public int? TryGetPriorityClass(int pid) => WinProcessControl.PriorityNormal;

    public bool SetPriorityClass(int pid, int priorityClass)
    {
        PriorityCalls.Add((pid, priorityClass));
        return true;
    }

    public bool SetEcoQoS(int pid, bool enable)
    {
        EcoQoSCalls.Add((pid, enable));
        return true;
    }

    public Guid? GetActivePowerScheme() => ActiveScheme;
    public Guid? FindHighPerformanceScheme() => HighPerfScheme;

    public bool SetActivePowerScheme(Guid schemeGuid)
    {
        ActiveScheme = schemeGuid;
        SetPowerSchemeCalls.Add(schemeGuid);
        return true;
    }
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
    public void EngineAppliesFreezeEcoQoSGamePriorityAndPowerPlanAndRevertsOnAltTabAndExit()
    {
        var journal = new FrozenStateJournal(Path.Combine(_tempDir, "journal.json"));
        var fake = new FakeProcessControl
        {
            Running =
            [
                new(100, "robloxplayerbeta", 400_000_000, 10),
                new(200, "chrome", 500_000_000, 20),
                new(250, "discord", 220_000_000, 25),
                new(300, "steamwebhelper", 200_000_000, 30)
            ],
            ForegroundPid = 100
        };

        var engine = new GameFreezeEngine(fake, journal, FreezeConfig.CreateDefault());

        // 1. Game focused -> freeze heavy targets + EcoQoS Discord + boost Roblox + HighPerf Power.
        var snap1 = engine.Tick();
        Assert.Equal(EngineMode.Freezing, snap1.Mode);
        Assert.True(snap1.IsGameBoosted);
        Assert.True(snap1.IsHighPerfPowerActive);
        Assert.Equal(2, snap1.FrozenProcesses.Count);
        Assert.Single(snap1.ThrottledProcesses);
        Assert.Equal(FakeProcessControl.HighPerfScheme, fake.ActiveScheme);
        Assert.Contains((100, WinProcessControl.PriorityAboveNormal), fake.PriorityCalls);
        Assert.Contains((250, true), fake.EcoQoSCalls);
        Assert.Contains((250, WinProcessControl.PriorityBelowNormal), fake.PriorityCalls);

        // 2. Alt+Tab -> resumes frozen, removes EcoQoS, restores game priority & Balanced power plan.
        fake.ForegroundPid = 200;
        var snap2 = engine.Tick();
        Assert.Equal(EngineMode.PausedOnAltTab, snap2.Mode);
        Assert.False(snap2.IsGameBoosted);
        Assert.False(snap2.IsHighPerfPowerActive);
        Assert.Empty(snap2.FrozenProcesses);
        Assert.Empty(snap2.ThrottledProcesses);
        Assert.Equal(FakeProcessControl.BalancedScheme, fake.ActiveScheme);
        Assert.Contains((100, WinProcessControl.PriorityNormal), fake.PriorityCalls);
        Assert.Contains((250, false), fake.EcoQoSCalls);

        // 3. Return to game -> re-applies, then ResumeSingleProcess works on Chrome without halting game boost.
        fake.ForegroundPid = 100;
        var snap3 = engine.Tick();
        Assert.Equal(2, snap3.FrozenProcesses.Count);
        var snapAfterOne = engine.ResumeSingleProcess(200);
        Assert.Single(snapAfterOne.FrozenProcesses);

        // 4. Game exits -> reverts cleanly to Idle.
        fake.Running.RemoveAll(p => p.Pid == 100);
        fake.ForegroundPid = null;
        var snap4 = engine.Tick();
        Assert.Equal(EngineMode.Idle, snap4.Mode);
        Assert.Empty(snap4.FrozenProcesses);
        Assert.Empty(snap4.ThrottledProcesses);
        Assert.Equal(FakeProcessControl.BalancedScheme, fake.ActiveScheme);
    }

    [Fact]
    public void InspectStatusIsReadOnlyAndDoesNotSuspendOrBoostRunningTargets()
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
        Assert.Empty(fake.PriorityCalls);
        Assert.Empty(fake.SetPowerSchemeCalls);
    }

    [Fact]
    public void RealWin32SuspendEcoQoSPriorityTrimAndResumeRoundTripWorksOnChildProcess()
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

            var origPrio = control.TryGetPriorityClass(child.Id);
            Assert.NotNull(origPrio);

            Assert.True(control.SetPriorityClass(child.Id, WinProcessControl.PriorityBelowNormal));
            Assert.Equal(WinProcessControl.PriorityBelowNormal, control.TryGetPriorityClass(child.Id));
            Assert.True(control.SetEcoQoS(child.Id, true));
            Assert.True(control.SetEcoQoS(child.Id, false));
            Assert.True(control.SetPriorityClass(child.Id, origPrio!.Value));

            Assert.True(control.SuspendProcess(child.Id));
            child.Refresh();
            Assert.True(child.Threads.Cast<ProcessThread>().All(t =>
                t.ThreadState == System.Diagnostics.ThreadState.Wait &&
                t.WaitReason == ThreadWaitReason.Suspended));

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
