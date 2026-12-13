using GameFreeze.Core.Models;
using GameFreeze.Core.Native;
using GameFreeze.Core.Services;

namespace GameFreeze.Tests;

public class ThreatAndDiskScannerTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "gf_sec_" + Guid.NewGuid().ToString("N"));

    public ThreatAndDiskScannerTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void DetectsSpoofedSystemBinaryDoubleExtensionAndMinerWithoutFalsePositivesOnTrusted()
    {
        var spoofPath = Path.Combine(_tempDir, "svchost.exe");
        var doubleExtPath = Path.Combine(_tempDir, "invoice.pdf.exe");
        var minerPath = Path.Combine(_tempDir, "xmrig.exe");
        var safeWinwsPath = Path.Combine(_tempDir, "winws.exe");

        File.WriteAllText(spoofPath, "dummy");
        File.WriteAllText(doubleExtPath, "dummy");
        File.WriteAllText(minerPath, "dummy");
        File.WriteAllText(safeWinwsPath, "dummy");

        var scanner = new ThreatScannerService(Path.Combine(_tempDir, "Quarantine"));
        var procs = new List<ProcessSnapshot>
        {
            new(1001, "svchost", 25_000_000, 100, 0, spoofPath),
            new(1002, "invoice.pdf", 18_000_000, 101, 0, doubleExtPath),
            new(1003, "xmrig", 120_000_000, 102, 50_000_000, minerPath),
            new(1004, "winws", 10_000_000, 103, 0, safeWinwsPath)
        };

        var snap = scanner.ScanSystem(
            procs,
            currentProcessId: 9999,
            trustedPaths: [],
            includeStartupAndTempScan: false,
            signatureVerifierOverride: _ => false);

        var spoofReport = snap.Findings.FirstOrDefault(f => f.Pid == 1001);
        Assert.NotNull(spoofReport);
        Assert.Equal(ThreatSeverity.HighRisk, spoofReport!.Severity);

        var doubleReport = snap.Findings.FirstOrDefault(f => f.Pid == 1002);
        Assert.NotNull(doubleReport);
        Assert.Equal(ThreatSeverity.HighRisk, doubleReport!.Severity);

        var minerReport = snap.Findings.FirstOrDefault(f => f.Pid == 1003);
        Assert.NotNull(minerReport);
        Assert.Equal(ThreatSeverity.HighRisk, minerReport!.Severity);

        // Adding a path to TrustedSecurityPaths suppresses the alert cleanly.
        var snapTrusted = scanner.ScanSystem(
            procs,
            currentProcessId: 9999,
            trustedPaths: [doubleExtPath],
            includeStartupAndTempScan: false,
            signatureVerifierOverride: _ => false);
        Assert.DoesNotContain(snapTrusted.Findings, f => f.Pid == 1002);
    }

    [Fact]
    public void QuarantineMovesKillsAndRestoresSuspiciousFileCleanly()
    {
        var suspectPath = Path.Combine(_tempDir, "njrat_test.exe");
        File.WriteAllText(suspectPath, "payload");

        var scanner = new ThreatScannerService(Path.Combine(_tempDir, "Quarantine"));
        var fake = new FakeProcessControl
        {
            Running = [new(777, "njrat_test", 40_000_000, 700, 0, suspectPath)]
        };

        var snap = scanner.ScanSystem(
            fake.Running,
            currentProcessId: 9999,
            trustedPaths: [],
            includeStartupAndTempScan: false,
            signatureVerifierOverride: _ => false);
        var finding = Assert.Single(snap.Findings);

        var (ok, qPath) = scanner.QuarantineProcessAndFile(finding, fake);
        Assert.True(ok);
        Assert.Contains(777, fake.KilledPids);
        Assert.False(File.Exists(suspectPath));
        Assert.True(File.Exists(qPath));

        var qItems = scanner.ListQuarantinedItems();
        var item = Assert.Single(qItems);
        Assert.True(scanner.RestoreFromQuarantine(item.QuarantineId));
        Assert.True(File.Exists(suspectPath));
        Assert.Empty(scanner.ListQuarantinedItems());
    }

    [Fact]
    public void InstalledAppScannerFindsAppsSafelyWithoutThrowing()
    {
        var scanner = new InstalledAppScanner();
        var apps = scanner.Scan([], forceRecalculateSizes: false);
        Assert.NotNull(apps);
        Assert.True(apps.Count > 0);
    }

    [Fact]
    public void RealWindowsSystem32ConhostPassesCatalogSignatureCheckWithoutFalsePositive()
    {
        var conhostPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "conhost.exe");
        if (!File.Exists(conhostPath))
        {
            return;
        }

        var scanner = new ThreatScannerService(Path.Combine(_tempDir, "Q2"));
        var snap = scanner.ScanSystem(
            [new(4321, "conhost", 12_000_000, 100, 0, conhostPath)],
            currentProcessId: 9999,
            trustedPaths: [],
            includeStartupAndTempScan: false);

        Assert.DoesNotContain(snap.Findings, f => f.Pid == 4321);
    }
}
