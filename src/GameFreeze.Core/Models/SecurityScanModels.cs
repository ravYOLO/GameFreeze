namespace GameFreeze.Core.Models;

public enum ThreatSeverity
{
    Safe,
    LowWarning,
    MediumSuspicious,
    HighRisk
}

public sealed record ProcessThreatReport(
    int Pid,
    string ProcessName,
    long StartTimeUtcTicks,
    string ExecutablePath,
    ThreatSeverity Severity,
    int RiskScore,
    IReadOnlyList<string> ReasonsRu,
    IReadOnlyList<string> ReasonsEn,
    bool IsSigned,
    string? SignerName,
    bool IsHiddenFile,
    bool InStartup,
    double CpuPercent,
    double RamMb);

public sealed record StartupItemThreat(
    string Name,
    string Location,
    string Command,
    string? ExecutablePath,
    ThreatSeverity Severity,
    int RiskScore,
    IReadOnlyList<string> ReasonsRu,
    IReadOnlyList<string> ReasonsEn,
    bool IsSigned);

public sealed record QuarantinedItemInfo(
    string QuarantineId,
    string OriginalFileName,
    string OriginalPath,
    string QuarantineFilePath,
    DateTime QuarantinedAtUtc,
    long SizeBytes,
    string ReasonSummary);

public sealed record SecurityScanSnapshot(
    DateTime ScannedAtUtc,
    int TotalProcessesChecked,
    int TotalStartupChecked,
    int HighRiskCount,
    int MediumRiskCount,
    int LowWarningCount,
    IReadOnlyList<ProcessThreatReport> Findings,
    IReadOnlyList<StartupItemThreat> StartupFindings,
    IReadOnlyList<QuarantinedItemInfo> QuarantineItems);
