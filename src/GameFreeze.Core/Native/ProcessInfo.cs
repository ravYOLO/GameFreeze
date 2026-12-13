using System.Diagnostics;
using System.Runtime.InteropServices;
using GameFreeze.Core.Models;

namespace GameFreeze.Core.Native;

public sealed record ProcessSnapshot(
    int Pid,
    string Name,
    long WorkingSetBytes,
    long StartTimeUtcTicks);

public interface IProcessControl
{
    int CurrentProcessId { get; }
    IReadOnlyList<ProcessSnapshot> GetRunningProcesses();
    int? GetForegroundProcessId();
    long? TryGetProcessStartTimeUtcTicks(int pid);
    bool SuspendProcess(int pid);
    bool ResumeProcess(int pid);
    long TrimWorkingSet(int pid);
    int? TryGetPriorityClass(int pid);
    bool SetPriorityClass(int pid, int priorityClass);
    bool SetEcoQoS(int pid, bool enable);
    Guid? GetActivePowerScheme();
    Guid? FindHighPerformanceScheme();
    bool SetActivePowerScheme(Guid schemeGuid);
}

public sealed class WinProcessControl : IProcessControl
{
    public const int PriorityNormal = (int)NativeMethods.NormalPriorityClass;
    public const int PriorityBelowNormal = (int)NativeMethods.BelowNormalPriorityClass;
    public const int PriorityAboveNormal = (int)NativeMethods.AboveNormalPriorityClass;
    public const int PriorityHigh = (int)NativeMethods.HighPriorityClass;

    private static readonly Guid HighPerformanceGuid = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
    private static readonly Guid UltimatePerformanceGuid = new("e9a42b02-d5df-448d-aa00-03f14749eb61");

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
                var startTicks = TryGetProcessStartTimeUtcTicks(pid) ?? 0L;
                result.Add(new ProcessSnapshot(pid, normName, ws, startTicks));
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
        var handle = NativeMethods.OpenProcess(NativeMethods.ProcessQueryLimitedInformation, false, pid);
        if (handle == nint.Zero)
        {
            return null;
        }

        try
        {
            if (NativeMethods.GetProcessTimes(handle, out var creationTime, out _, out _, out _))
            {
                return creationTime;
            }
            return null;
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
        long before = 0;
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
        var handle = NativeMethods.OpenProcess(NativeMethods.ProcessSetInformation, false, pid);
        if (handle == nint.Zero)
        {
            handle = NativeMethods.OpenProcess(NativeMethods.ProcessSetLimitedInformation, false, pid);
            if (handle == nint.Zero)
            {
                return false;
            }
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

    private static bool PowerSchemeExists(Guid guid)
    {
        var g = guid;
        uint size = 0;
        var res = NativeMethods.PowerReadFriendlyName(nint.Zero, ref g, nint.Zero, nint.Zero, nint.Zero, ref size);
        // ERROR_MORE_DATA (234) or ERROR_SUCCESS (0) means the scheme exists on this system.
        return res == 0 || res == 234;
    }
}
