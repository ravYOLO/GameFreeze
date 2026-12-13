using System.Runtime.InteropServices;

namespace GameFreeze.Core.Native;

internal static class NativeMethods
{
    internal const uint ProcessQueryLimitedInformation = 0x1000;
    internal const uint ProcessSetLimitedInformation = 0x2000;
    internal const uint ProcessSuspendResume = 0x0800;
    internal const uint ProcessSetQuota = 0x0100;
    internal const uint ProcessSetInformation = 0x0200;

    internal const uint NormalPriorityClass = 0x0020;
    internal const uint IdlePriorityClass = 0x0040;
    internal const uint HighPriorityClass = 0x0080;
    internal const uint BelowNormalPriorityClass = 0x4000;
    internal const uint AboveNormalPriorityClass = 0x8000;

    internal const int ProcessPowerThrottlingInfoClass = 4;
    internal const uint ProcessPowerThrottlingCurrentVersion = 1;
    internal const uint ProcessPowerThrottlingExecutionSpeed = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    internal struct ProcessPowerThrottlingState
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [DllImport("ntdll.dll", SetLastError = false)]
    internal static extern int NtSuspendProcess(nint processHandle);

    [DllImport("ntdll.dll", SetLastError = false)]
    internal static extern int NtResumeProcess(nint processHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern nint OpenProcess(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CloseHandle(nint handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetProcessTimes(
        nint processHandle,
        out long creationTime,
        out long exitTime,
        out long kernelTime,
        out long userTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern uint GetPriorityClass(nint processHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetPriorityClass(nint processHandle, uint priorityClass);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetProcessInformation(
        nint processHandle,
        int processInformationClass,
        ref ProcessPowerThrottlingState processInformation,
        int processInformationSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern nint LocalFree(nint hMem);

    [DllImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool EmptyWorkingSet(nint processHandle);

    [DllImport("user32.dll")]
    internal static extern nint GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern uint GetWindowThreadProcessId(nint hWnd, out uint processId);

    [DllImport("powrprof.dll", SetLastError = false)]
    internal static extern uint PowerGetActiveScheme(nint userRootPowerKey, out nint activePolicyGuidPtr);

    [DllImport("powrprof.dll", SetLastError = false)]
    internal static extern uint PowerSetActiveScheme(nint userRootPowerKey, ref Guid schemeGuid);

    [DllImport("powrprof.dll", SetLastError = false)]
    internal static extern uint PowerReadFriendlyName(
        nint rootPowerKey,
        ref Guid schemeGuid,
        nint subGroupOfPowerSettingsGuid,
        nint powerSettingGuid,
        nint buffer,
        ref uint bufferSize);
}
