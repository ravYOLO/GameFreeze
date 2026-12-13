using System.Diagnostics;
using System.Runtime.InteropServices;
using GameFreeze.Core.Models;

namespace GameFreeze.Core.Native;

public sealed record ProcessSnapshot(
    int Pid,
    string Name,
    long WorkingSetBytes,
    long StartTimeUtcTicks,
    long TotalCpuTicks = 0,
    string? ExecutablePath = null);

public sealed record RawMemoryInfo(
    double TotalRamGb,
    double AvailableRamGb,
    double UsedRamPercent);

public interface IProcessControl
{
    int CurrentProcessId { get; }
    IReadOnlyList<ProcessSnapshot> GetRunningProcesses();
    int? GetForegroundProcessId();
    long? TryGetProcessStartTimeUtcTicks(int pid);
    string? TryGetExecutablePath(int pid) => null;
    bool SuspendProcess(int pid);
    bool ResumeProcess(int pid);
    long TrimWorkingSet(int pid);
    int? TryGetPriorityClass(int pid);
    bool SetPriorityClass(int pid, int priorityClass);
    bool SetEcoQoS(int pid, bool enable);
    bool SetIoAndPagePriority(int pid, bool veryLow);
    bool CloseOrKillProcess(int pid);
    Guid? GetActivePowerScheme();
    Guid? FindHighPerformanceScheme();
    bool SetActivePowerScheme(Guid schemeGuid);
    bool SetTimerResolution1Ms(bool enable);
    RawMemoryInfo GetSystemMemory();
    double SampleSystemCpuPercent();
}

public sealed class WinProcessControl : IProcessControl
{
    public const int PriorityNormal = (int)NativeMethods.NormalPriorityClass;
    public const int PriorityBelowNormal = (int)NativeMethods.BelowNormalPriorityClass;
    public const int PriorityAboveNormal = (int)NativeMethods.AboveNormalPriorityClass;
    public const int PriorityHigh = (int)NativeMethods.HighPriorityClass;

    private static readonly Guid HighPerformanceGuid = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
    private static readonly Guid UltimatePerformanceGuid = new("e9a42b02-d5df-448d-aa00-03f14749eb61");

    private long _prevIdleTicks;
    private long _prevKernelTicks;
    private long _prevUserTicks;
    private bool _hasCpuSample;

    public int CurrentProcessId => Environment.ProcessId;

    public IReadOnlyList<ProcessSnapshot> GetRunningProcesses()
    {
        var result = new List<ProcessSnapshot>();
        var processes = Process.GetProcesses();
        foreach (var proc in processes)
        {
            try
            {
                var pid = proc.Id;
                if (pid <= 4)
                {
                    continue;
                }

                var normName = PresetCatalog.NormalizeProcessName(proc.ProcessName);
                if (normName.Length == 0)
                {
                    continue;
                }

                var ws = proc.WorkingSet64;
                var (startTicks, cpuTicks, exePath) = TryGetTimesAndPath(pid);
                result.Add(new ProcessSnapshot(pid, normName, ws, startTicks, cpuTicks, exePath));
            }
            catch
            {
                // Processes can exit mid-enumeration; skip cleanly.
            }
            finally
            {
                proc.Dispose();
            }
        }

        return result;
    }

    public int? GetForegroundProcessId()
    {
        var hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == nint.Zero)
        {
            return null;
        }

        _ = NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
        return pid > 0 ? (int)pid : null;
    }

    public long? TryGetProcessStartTimeUtcTicks(int pid)
    {
        var (startTicks, _, _) = TryGetTimesAndPath(pid);
        return startTicks > 0 ? startTicks : null;
    }

    public string? TryGetExecutablePath(int pid)
    {
        var (_, _, path) = TryGetTimesAndPath(pid, includePath: true);
        return path;
    }

    private static (long StartTicks, long CpuTicks, string? ExePath) TryGetTimesAndPath(int pid, bool includePath = true)
    {
        var handle = NativeMethods.OpenProcess(NativeMethods.ProcessQueryLimitedInformation, false, pid);
        if (handle == nint.Zero)
        {
            return (0, 0, null);
        }

        try
        {
            long start = 0;
            long cpu = 0;
            if (NativeMethods.GetProcessTimes(handle, out var creationTime, out _, out var kernelTime, out var userTime))
            {
                start = creationTime;
                cpu = kernelTime + userTime;
            }

            string? exePath = null;
            if (includePath)
            {
                var buf = new char[512];
                uint size = (uint)buf.Length;
                if (NativeMethods.QueryFullProcessImageNameW(handle, 0, buf, ref size) && size > 0)
                {
                    exePath = new string(buf, 0, (int)size);
                }
            }

            return (start, cpu, exePath);
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }
    }

    public bool SuspendProcess(int pid) => InvokeNtSuspendResume(pid, suspend: true);
    public bool ResumeProcess(int pid) => InvokeNtSuspendResume(pid, suspend: false);

    private static bool InvokeNtSuspendResume(int pid, bool suspend)
    {
        var handle = NativeMethods.OpenProcess(NativeMethods.ProcessSuspendResume, false, pid);
        if (handle == nint.Zero)
        {
            return false;
        }

        try
        {
            var status = suspend
                ? NativeMethods.NtSuspendProcess(handle)
                : NativeMethods.NtResumeProcess(handle);
            return status == 0;
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }
    }

    public long TrimWorkingSet(int pid)
    {
        long before;
        try
        {
            using var proc = Process.GetProcessById(pid);
            before = proc.WorkingSet64;
        }
        catch
        {
            return 0;
        }

        var handle = NativeMethods.OpenProcess(
            NativeMethods.ProcessQueryLimitedInformation | NativeMethods.ProcessSetQuota,
            false,
            pid);
        if (handle == nint.Zero)
        {
            return 0;
        }

        try
        {
            if (!NativeMethods.EmptyWorkingSet(handle))
            {
                return 0;
            }
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }

        try
        {
            using var procAfter = Process.GetProcessById(pid);
            return Math.Max(0, before - procAfter.WorkingSet64);
        }
        catch
        {
            return 0;
        }
    }

    public int? TryGetPriorityClass(int pid)
    {
        var handle = NativeMethods.OpenProcess(NativeMethods.ProcessQueryLimitedInformation, false, pid);
        if (handle == nint.Zero)
        {
            return null;
        }

        try
        {
            var cls = NativeMethods.GetPriorityClass(handle);
            return cls == 0 ? null : (int)cls;
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }
    }

    public bool SetPriorityClass(int pid, int priorityClass)
    {
        var handle = NativeMethods.OpenProcess(NativeMethods.ProcessSetInformation, false, pid);
        if (handle == nint.Zero)
        {
            return false;
        }

        try
        {
            return NativeMethods.SetPriorityClass(handle, (uint)priorityClass);
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }
    }

    public bool SetEcoQoS(int pid, bool enable)
    {
        var handle = OpenForSetInfo(pid);
        if (handle == nint.Zero)
        {
            return false;
        }

        try
        {
            var state = new NativeMethods.ProcessPowerThrottlingState
            {
                Version = NativeMethods.ProcessPowerThrottlingCurrentVersion,
                ControlMask = NativeMethods.ProcessPowerThrottlingExecutionSpeed,
                StateMask = enable ? NativeMethods.ProcessPowerThrottlingExecutionSpeed : 0
            };

            return NativeMethods.SetProcessInformation(
                handle,
                NativeMethods.ProcessPowerThrottlingInfoClass,
                ref state,
                Marshal.SizeOf<NativeMethods.ProcessPowerThrottlingState>());
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }
    }

    public bool SetIoAndPagePriority(int pid, bool veryLow)
    {
        var handle = OpenForSetInfo(pid);
        if (handle == nint.Zero)
        {
            return false;
        }

        try
        {
            var ioPrio = veryLow ? 0 : 2;   // VeryLow (0) / Normal (2)
            var pagePrio = veryLow ? 1 : 5; // VeryLow (1) / Normal (5)
            var okIo = NativeMethods.NtSetInformationProcess(handle, NativeMethods.ProcessIoPriorityInfoClass, ref ioPrio, sizeof(int)) == 0;
            var okPage = NativeMethods.NtSetInformationProcess(handle, NativeMethods.ProcessPagePriorityInfoClass, ref pagePrio, sizeof(int)) == 0;
            return okIo || okPage;
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }
    }

    public bool CloseOrKillProcess(int pid)
    {
        try
        {
            using var proc = Process.GetProcessById(pid);
            if (proc.HasExited)
            {
                return true;
            }

            if (proc.CloseMainWindow() && proc.WaitForExit(450))
            {
                return true;
            }

            proc.Kill(entireProcessTree: false);
            return proc.WaitForExit(450);
        }
        catch
        {
            return false;
        }
    }

    public Guid? GetActivePowerScheme()
    {
        if (NativeMethods.PowerGetActiveScheme(nint.Zero, out var ptr) != 0 || ptr == nint.Zero)
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStructure<Guid>(ptr);
        }
        finally
        {
            NativeMethods.LocalFree(ptr);
        }
    }

    public Guid? FindHighPerformanceScheme()
    {
        if (PowerSchemeExists(UltimatePerformanceGuid))
        {
            return UltimatePerformanceGuid;
        }

        if (PowerSchemeExists(HighPerformanceGuid))
        {
            return HighPerformanceGuid;
        }

        return null;
    }

    public bool SetActivePowerScheme(Guid schemeGuid)
    {
        var g = schemeGuid;
        return NativeMethods.PowerSetActiveScheme(nint.Zero, ref g) == 0;
    }

    public bool SetTimerResolution1Ms(bool enable) =>
        (enable ? NativeMethods.timeBeginPeriod(1) : NativeMethods.timeEndPeriod(1)) == 0;

    public RawMemoryInfo GetSystemMemory()
    {
        var mem = new NativeMethods.MemoryStatusEx { Length = (uint)Marshal.SizeOf<NativeMethods.MemoryStatusEx>() };
        if (!NativeMethods.GlobalMemoryStatusEx(ref mem) || mem.TotalPhys == 0)
        {
            return new RawMemoryInfo(0, 0, 0);
        }

        const double gb = 1024.0 * 1024.0 * 1024.0;
        var total = Math.Round(mem.TotalPhys / gb, 1);
        var avail = Math.Round(mem.AvailPhys / gb, 1);
        return new RawMemoryInfo(total, avail, mem.MemoryLoad);
    }

    public double SampleSystemCpuPercent()
    {
        if (!NativeMethods.GetSystemTimes(out var idleFt, out var kernelFt, out var userFt))
        {
            return 0;
        }

        var idle = idleFt.ToTicks();
        var kernel = kernelFt.ToTicks();
        var user = userFt.ToTicks();

        if (!_hasCpuSample)
        {
            _prevIdleTicks = idle;
            _prevKernelTicks = kernel;
            _prevUserTicks = user;
            _hasCpuSample = true;
            return 0;
        }

        var idleDelta = idle - _prevIdleTicks;
        var kernelDelta = kernel - _prevKernelTicks;
        var userDelta = user - _prevUserTicks;

        _prevIdleTicks = idle;
        _prevKernelTicks = kernel;
        _prevUserTicks = user;

        var total = kernelDelta + userDelta;
        if (total <= 0)
        {
            return 0;
        }

        var busy = total - idleDelta;
        return Math.Round(Math.Clamp(busy * 100.0 / total, 0.0, 100.0), 1);
    }

    private static nint OpenForSetInfo(int pid)
    {
        var handle = NativeMethods.OpenProcess(NativeMethods.ProcessSetInformation, false, pid);
        if (handle != nint.Zero)
        {
            return handle;
        }

        return NativeMethods.OpenProcess(NativeMethods.ProcessSetLimitedInformation, false, pid);
    }

    private static bool PowerSchemeExists(Guid guid)
    {
        var g = guid;
        uint size = 0;
        var res = NativeMethods.PowerReadFriendlyName(nint.Zero, ref g, nint.Zero, nint.Zero, nint.Zero, ref size);
        return res == 0 || res == 234;
    }
}
