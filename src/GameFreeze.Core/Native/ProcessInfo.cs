using System.Diagnostics;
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
}

public sealed class WinProcessControl : IProcessControl
{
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

    public bool SuspendProcess(int pid)
    {
        var handle = NativeMethods.OpenProcess(NativeMethods.ProcessSuspendResume, false, pid);
        if (handle == nint.Zero)
        {
            return false;
        }

        try
        {
            return NativeMethods.NtSuspendProcess(handle) == 0;
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }
    }

    public bool ResumeProcess(int pid)
    {
        var handle = NativeMethods.OpenProcess(NativeMethods.ProcessSuspendResume, false, pid);
        if (handle == nint.Zero)
        {
            return false;
        }

        try
        {
            return NativeMethods.NtResumeProcess(handle) == 0;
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
            var after = procAfter.WorkingSet64;
            return Math.Max(0, before - after);
        }
        catch
        {
            return 0;
        }
    }
}
