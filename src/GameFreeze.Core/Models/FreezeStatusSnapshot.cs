namespace GameFreeze.Core.Models;

public enum EngineMode
{
    Disabled,
    Idle,
    Freezing,
    PausedOnAltTab,
    ManualFreeze
}

public enum AppControlState
{
    Normal,
    Frozen,
    SoftEcoQoS,
    ActiveGame,
    Protected
}

public sealed record FrozenEntry(
    int Pid,
    string Name,
    long StartTimeUtcTicks,
    double WorkingSetBeforeMb,
    double FreedMb);

public sealed record ThrottledEntry(
    int Pid,
    string Name,
    long StartTimeUtcTicks,
    int OriginalPriorityClass,
    double WorkingSetBeforeMb,
    double FreedMb);

public sealed record BoostedGameEntry(
    int Pid,
    string Name,
    long StartTimeUtcTicks,
    int OriginalPriorityClass);

public sealed record JournalState(
    List<FrozenEntry> Frozen,
    List<ThrottledEntry> Throttled,
    BoostedGameEntry? BoostedGame,
    string? PreviousPowerSchemeGuid);

public sealed record SystemTelemetrySnapshot(
    double TotalRamGb,
    double AvailableRamGb,
    double UsedRamPercent,
    double SystemCpuPercent,
    double SelfRamMb);

public sealed record GroupedAppMetric(
    string ProcessName,
    int InstanceCount,
    double TotalRamMb,
    double CpuPercent,
    AppControlState ControlState,
    bool IsBloat,
    bool SafeToAutoClose,
    bool IsHeavy,
    string HintText);

public sealed record FreezeStatusSnapshot(
    EngineMode Mode,
    string? ActiveGameName,
    int? ActiveGamePid,
    bool IsGameForeground,
    bool IsGameBoosted,
    bool IsHighPerfPowerActive,
    bool IsTimerBoostActive,
    IReadOnlyList<FrozenEntry> FrozenProcesses,
    IReadOnlyList<ThrottledEntry> ThrottledProcesses,
    double LiveSavedMb,
    double CumulativeSessionFreedMb,
    double TotalSuspendedWorkingSetMb,
    SystemTelemetrySnapshot SystemTelemetry,
    IReadOnlyList<GroupedAppMetric> TopResourceApps,
    IReadOnlyList<string> RecentEvents,
    double ClosedBloatFreedMb = 0);
