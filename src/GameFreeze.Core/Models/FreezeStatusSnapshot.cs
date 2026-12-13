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

public sealed record FreezeStatusSnapshot(
    EngineMode Mode,
    string? ActiveGameName,
    int? ActiveGamePid,
    bool IsGameForeground,
    IReadOnlyList<FrozenEntry> FrozenProcesses,
    double TotalFreedMb,
    double TotalSuspendedWorkingSetMb,
    IReadOnlyList<string> RecentEvents);
