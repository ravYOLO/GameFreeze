namespace GameFreeze.Core.Models;

public sealed record InstalledAppInfo(
    string Name,
    string Publisher,
    string Version,
    long SizeBytes,
    double SizeMb,
    string InstallLocation,
    string? LaunchOrExePath,
    bool IsRunning,
    double LiveRamMb,
    string? RunningProcessName,
    string SourceTag);
