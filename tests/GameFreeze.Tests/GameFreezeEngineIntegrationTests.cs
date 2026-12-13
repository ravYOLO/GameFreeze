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
    public List<(int Pid, bool VeryLow)> IoPageCalls { get; } = [];
    public List<int> KilledPids { get; } = [];
    public List<bool> TimerResolutionCalls { get; } = [];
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

    public long TrimWorkingSet(int pid)
    {
        var idx = Running.FindIndex(p => p.Pid == pid);
        if (idx < 0)
        {
            return 0;
        }

        var proc = Running[idx];
        var trim = Math.Min(64L * 1024 * 1024, Math.Max(0, proc.WorkingSetBytes - 16L * 1024 * 1024));
        Running[idx] = proc with { WorkingSetBytes = proc.WorkingSetBytes - trim };
        return trim;
    }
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

    public bool SetIoAndPagePriority(int pid, bool veryLow)
    {
        IoPageCalls.Add((pid, veryLow));
        return true;
    }

    public bool CloseOrKillProcess(int pid)
    {
        KilledPids.Add(pid);
        Running.RemoveAll(p => p.Pid == pid);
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

    public bool SetTimerResolution1Ms(bool enable)
    {
        TimerResolutionCalls.Add(enable);
        return true;
    }

    public RawMemoryInfo GetSystemMemory() => new(16.0, 9.5, 41.0);
    public double SampleSystemCpuPercent() => 18.5;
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
    public void EngineAppliesFreezeEcoQoSIoPageTimerGamePriorityAndPowerPlanAndRevertsOnAltTab()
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

        // 1. Game focused -> full 3-tier boost active.
        var snap1 = engine.Tick();
        Assert.Equal(EngineMode.Freezing, snap1.Mode);
        Assert.True(snap1.IsGameBoosted);
        Assert.True(snap1.IsHighPerfPowerActive);
        Assert.True(snap1.IsTimerBoostActive);
        Assert.Equal(2, snap1.FrozenProcesses.Count);
        Assert.Single(snap1.ThrottledProcesses);
        Assert.True(snap1.CumulativeSessionFreedMb > 0);
        Assert.Contains((250, true), fake.EcoQoSCalls);
        Assert.Contains((250, true), fake.IoPageCalls);
        Assert.Contains(true, fake.TimerResolutionCalls);

        // 2. Alt+Tab -> reverts everything cleanly.
        fake.ForegroundPid = 200;
        var snap2 = engine.Tick();
        Assert.Equal(EngineMode.PausedOnAltTab, snap2.Mode);
        Assert.False(snap2.IsGameBoosted);
        Assert.False(snap2.IsHighPerfPowerActive);
        Assert.False(snap2.IsTimerBoostActive);
        Assert.Contains(false, fake.TimerResolutionCalls);
        Assert.Contains((250, false), fake.IoPageCalls);
        Assert.Equal(FakeProcessControl.BalancedScheme, fake.ActiveScheme);
    }

    [Fact]
    public void CleanRamAndCloseSafeBloatUpdateLiveFreedCounterAndRespectProtections()
    {
        var journal = new FrozenStateJournal(Path.Combine(_tempDir, "journal_bloat.json"));
        var fake = new FakeProcessControl
        {
            Running =
            [
                new(100, "robloxplayerbeta", 300_000_000, 10),
                new(200, "chrome", 450_000_000, 20),
                new(201, "chrome", 250_000_000, 21),
                new(300, "widgets", 120_000_000, 30),
                new(301, "onedrive", 90_000_000, 31),
                new(400, "winws", 15_000_000, 40)
            ]
        };

        var cfg = FreezeConfig.CreateDefault();
        cfg.HiddenFromRadarProcesses.Add("onedrive");
        var engine = new GameFreezeEngine(fake, journal, cfg);

        var snapRam = engine.CleanAllBackgroundRamNow();
        Assert.True(snapRam.CumulativeSessionFreedMb >= 192.0); // Background apps trimmed

        // Grouped TopResourceApps merges chrome (2x) and hides hidden entries right after clean.
        var chromeMetric = snapRam.TopResourceApps.First(a => a.ProcessName == "chrome");
        Assert.Equal(2, chromeMetric.InstanceCount);
        Assert.True(chromeMetric.IsHeavy);
        Assert.DoesNotContain(snapRam.TopResourceApps, a => a.ProcessName == "onedrive");

        // Calling CleanAllBackgroundRamNow repeatedly compresses down to floor, never exceeding real background RAM.
        for (var i = 0; i < 12; i++)
        {
            snapRam = engine.CleanAllBackgroundRamNow();
        }
        var atFloor = snapRam.CumulativeSessionFreedMb;
        Assert.InRange(atFloor, 192.0, 870.0);

        // Additional clicks once already trimmed add 0 MB (no infinite runaway).
        var afterExtraClicks = engine.CleanAllBackgroundRamNow();
        Assert.Equal(atFloor, afterExtraClicks.CumulativeSessionFreedMb);

        var snapBloat = engine.CloseSafeBloatNow();
        Assert.Contains(300, fake.KilledPids);
        Assert.Contains(301, fake.KilledPids);
        Assert.DoesNotContain(100, fake.KilledPids); // Never closes game
        Assert.DoesNotContain(200, fake.KilledPids); // Never closes user's browser automatically
        Assert.DoesNotContain(400, fake.KilledPids); // Never closes zapret/winws
        Assert.True(snapBloat.ClosedBloatFreedMb > 0);
    }

    [Fact]
    public void RepeatedAltTabCyclesNeverInflateFreedRamCounter()
    {
        var journal = new FrozenStateJournal(Path.Combine(_tempDir, "journal_noinflate.json"));
        var fake = new FakeProcessControl
        {
            Running =
            [
                new(100, "robloxplayerbeta", 400_000_000, 10),
                new(200, "chrome", 400_000_000, 20)
            ],
            ForegroundPid = 100
        };
        var engine = new GameFreezeEngine(fake, journal, FreezeConfig.CreateDefault());

        for (var i = 0; i < 20; i++)
        {
            fake.ForegroundPid = 100;
            var boostSnap = engine.Tick();
            // Chrome only had 400 MB total; saved memory can never inflate across 20 cycles.
            Assert.InRange(boostSnap.CumulativeSessionFreedMb, 1.0, 400.0);

            fake.ForegroundPid = 200;
            var altTabSnap = engine.Tick();
            Assert.Equal(EngineMode.PausedOnAltTab, altTabSnap.Mode);
            // Simulate Chrome regaining its trimmed memory while unfocused.
            var idx = fake.Running.FindIndex(p => p.Pid == 200);
            fake.Running[idx] = fake.Running[idx] with { WorkingSetBytes = 400_000_000 };
        }

        fake.ForegroundPid = 100;
        var finalSnap = engine.Tick();
        Assert.True(finalSnap.CumulativeSessionFreedMb <= 400.0);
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
    public void RealWin32SuspendIoPageTimerMemoryAndResumeRoundTripWorksOnChildProcess()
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

            var mem = control.GetSystemMemory();
            Assert.True(mem.TotalRamGb > 0);
            _ = control.SampleSystemCpuPercent();

            Assert.True(control.SetTimerResolution1Ms(true));
            Assert.True(control.SetTimerResolution1Ms(false));

            var origPrio = control.TryGetPriorityClass(child.Id);
            Assert.NotNull(origPrio);
            Assert.True(control.SetPriorityClass(child.Id, WinProcessControl.PriorityBelowNormal));
            Assert.True(control.SetEcoQoS(child.Id, true));
            _ = control.SetIoAndPagePriority(child.Id, true);
            _ = control.SetIoAndPagePriority(child.Id, false);
            Assert.True(control.SetEcoQoS(child.Id, false));
            Assert.True(control.SetPriorityClass(child.Id, origPrio!.Value));

            Assert.True(control.SuspendProcess(child.Id));
            child.Refresh();
            Assert.True(child.Threads.Cast<ProcessThread>().All(t =>
                t.ThreadState == System.Diagnostics.ThreadState.Wait &&
                t.WaitReason == ThreadWaitReason.Suspended));

            Assert.True(control.TrimWorkingSet(child.Id) >= 0);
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
