namespace GameFreeze.Core.Models;

public enum EngineMode
{
    Disabled,
    Idle,
    Freezing,
    PausedOnAltTab,
    ManualFreeze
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

public sealed record FreezeStatusSnapshot(
    EngineMode Mode,
    string? ActiveGameName,
    int? ActiveGamePid,
    bool IsGameForeground,
    bool IsGameBoosted,
    bool IsHighPerfPowerActive,
    IReadOnlyList<FrozenEntry> FrozenProcesses,
    IReadOnlyList<ThrottledEntry> ThrottledProcesses,
    double TotalFreedMb,
    double TotalSuspendedWorkingSetMb,
    IReadOnlyList<string> RecentEvents);
