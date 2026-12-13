using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using GameFreeze.Core.Models;
using GameFreeze.Core.Native;
using Microsoft.Win32;

namespace GameFreeze.Core.Services;

public sealed partial class ThreatScannerService
{
    private readonly record struct SignatureCheckResult(bool IsSignedTrusted, string? SignerName, long FileLength, long LastWriteUtcTicks);

    private static readonly HashSet<string> CriticalSystemNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "svchost", "csrss", "lsass", "smss", "services", "winlogon", "wininit",
        "dwm", "explorer", "taskhostw", "conhost", "ctfmon", "runtimebroker",
        "spoolsv", "audiodg", "dllhost", "searchindexer", "lsm", "fontdrvhost",
        "sihost", "msdtc", "securityhealthservice", "msmpeng"
    };

    private static readonly HashSet<string> TyposquatSystemNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "svch0st", "scvhost", "svhost", "svchost32", "expl0rer", "exploreer",
        "csrsss", "cssrs", "lsasss", "lsas", "winlog0n", "winl0gon", "winlnit",
        "taskhost32", "taskh0stw", "systen32", "system32", "windefend32", "rundll"
    };

    private static readonly string[] KnownMalwareNameTokens =
    [
        "xmrig", "nanominer", "lolminer", "nbminer", "t-rex", "gminer",
        "phoenixminer", "teamredminer", "ethminer", "minergate", "nicehashminer",
        "njrat", "asyncrat", "quasar", "dcrat", "remcos", "redline", "lumma",
        "raccoostealer", "stealer", "keylogger", "clipper", "cryptominer"
    ];

    private static readonly HashSet<string> ScriptHostProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "mshta", "wscript", "cscript"
    };

    private static readonly HashSet<string> KnownSafeThirdPartyTools = new(StringComparer.OrdinalIgnoreCase)
    {
        "winws", "winws2", "goodbyedpi", "tgwsproxy_windows", "robloxplayerbeta",
        "robloxstudio", "robloxplayerlauncher", "discord", "telegram", "steam",
        "steamwebhelper", "chrome", "msedge", "firefox", "opera", "brave", "yandex"
    };

    private static readonly string[] SafeAppDataVendors =
    [
        @"\appdata\local\programs\",
        @"\appdata\local\roblox\",
        @"\appdata\local\discord\",
        @"\appdata\local\google\",
        @"\appdata\local\microsoft\",
        @"\appdata\local\yandex\",
        @"\appdata\local\spotify\",
        @"\appdata\roaming\telegram desktop\",
        @"\appdata\roaming\discord\",
        @"\appdata\roaming\spotify\",
        @"\appdata\roaming\obs-studio\",
        @"\appdata\local\jetbrains\",
        @"\appdata\local\music presence\",
        @"\appdata\local\gamefreeze\"
    ];

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    [GeneratedRegex(@"\.(pdf|docx?|xlsx?|pptx?|txt|jpe?g|png|gif|mp3|mp4|avi|mkv|zip|rar|7z)\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex DoubleExtensionRegex();

    [GeneratedRegex(@"(-enc\b|-encodedcommand|-w\s+hidden|-windowstyle\s+hidden|frombase64string|invoke-expression|\biex\b|downloadstring|stratum\+tcp://|\\.onion\b|curl\s+http|certutil\s+-urlcache)", RegexOptions.IgnoreCase)]
    private static partial Regex SuspiciousCommandTokenRegex();

    private readonly ConcurrentDictionary<string, SignatureCheckResult> _sigCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, long> _prevCpuTicks = new();
    private readonly string _quarantineDir;
    private DateTime _lastCpuSampleUtc = DateTime.UtcNow;

    public ThreatScannerService(string? customQuarantineDir = null)
    {
        _quarantineDir = customQuarantineDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GameFreeze",
            "Quarantine");
    }

    public string QuarantineDirectory => _quarantineDir;

    public SecurityScanSnapshot ScanSystem(
        IReadOnlyList<ProcessSnapshot> runningProcesses,
        int currentProcessId,
        IReadOnlyCollection<string> trustedPaths,
        bool includeStartupAndTempScan = true,
        Func<string, bool>? signatureVerifierOverride = null)
    {
        var nowUtc = DateTime.UtcNow;
        var elapsedSec = Math.Max(0.25, (nowUtc - _lastCpuSampleUtc).TotalSeconds);
        _lastCpuSampleUtc = nowUtc;
        var procCount = Math.Max(1, Environment.ProcessorCount);

        var trustedSet = new HashSet<string>(
            trustedPaths.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()),
            StringComparer.OrdinalIgnoreCase);

        var startupItems = includeStartupAndTempScan
            ? ScanStartupEntries(trustedSet, signatureVerifierOverride)
            : [];
        var startupExeSet = startupItems
            .Where(s => !string.IsNullOrWhiteSpace(s.ExecutablePath))
            .Select(s => s.ExecutablePath!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var findings = new List<ProcessThreatReport>();
        var checkedCount = 0;

        foreach (var proc in runningProcesses)
        {
            if (proc.Pid <= 4 || proc.Pid == currentProcessId)
            {
                continue;
            }

            checkedCount++;
            double cpuPct = 0;
            if (proc.TotalCpuTicks > 0 && _prevCpuTicks.TryGetValue(proc.Pid, out var prevTicks))
            {
                var delta = (proc.TotalCpuTicks - prevTicks) / 10_000_000.0;
                if (delta > 0)
                {
                    cpuPct = Math.Round(Math.Clamp(delta / (elapsedSec * procCount) * 100.0, 0, 100), 1);
                }
            }
            if (proc.TotalCpuTicks > 0)
            {
                _prevCpuTicks[proc.Pid] = proc.TotalCpuTicks;
            }

            var report = AnalyzeProcess(proc, cpuPct, startupExeSet, trustedSet, signatureVerifierOverride);
            if (report is not null && report.Severity != ThreatSeverity.Safe)
            {
                findings.Add(report);
            }
        }

        // Prune exited PIDs from CPU tracker.
        if (_prevCpuTicks.Count > runningProcesses.Count + 64)
        {
            var livePids = runningProcesses.Select(p => p.Pid).ToHashSet();
            foreach (var stale in _prevCpuTicks.Keys.Where(k => !livePids.Contains(k)).ToList())
            {
                _prevCpuTicks.Remove(stale);
            }
        }

        findings = findings
            .OrderByDescending(f => f.Severity)
            .ThenByDescending(f => f.RiskScore)
            .ThenByDescending(f => f.CpuPercent)
            .ToList();

        var flaggedStartup = startupItems.Where(s => s.Severity != ThreatSeverity.Safe).ToList();
        var quarantine = ListQuarantinedItems();

        var high = findings.Count(f => f.Severity == ThreatSeverity.HighRisk) + flaggedStartup.Count(s => s.Severity == ThreatSeverity.HighRisk);
        var med = findings.Count(f => f.Severity == ThreatSeverity.MediumSuspicious) + flaggedStartup.Count(s => s.Severity == ThreatSeverity.MediumSuspicious);
        var low = findings.Count(f => f.Severity == ThreatSeverity.LowWarning) + flaggedStartup.Count(s => s.Severity == ThreatSeverity.LowWarning);

        return new SecurityScanSnapshot(
            nowUtc,
            checkedCount,
            startupItems.Count,
            high,
            med,
            low,
            findings,
            flaggedStartup,
            quarantine);
    }

    public ProcessThreatReport? AnalyzeProcess(
        ProcessSnapshot proc,
        double cpuPercent,
        IReadOnlySet<string> startupExeSet,
        IReadOnlySet<string> trustedSet,
        Func<string, bool>? signatureVerifierOverride = null)
    {
        var path = proc.ExecutablePath?.Trim() ?? string.Empty;
        if (path.Length > 0 && (trustedSet.Contains(path) || trustedSet.Contains(proc.Name)))
        {
            return null;
        }
        if (path.Length == 0 && trustedSet.Contains(proc.Name))
        {
            return null;
        }

        var reasonsRu = new List<string>();
        var reasonsEn = new List<string>();
        var score = 0;

        var windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\');
        var inWindowsDir = path.Length > 0 && IsSubPathOf(path, windowsDir);
        var inStartup = path.Length > 0 && startupExeSet.Contains(path);
        var fileExists = path.Length > 0 && File.Exists(path);
        var isHidden = false;
        var isSigned = false;
        string? signer = null;

        if (fileExists)
        {
            try
            {
                var attrs = File.GetAttributes(path);
                isHidden = (attrs & (FileAttributes.Hidden | FileAttributes.System)) != 0;
            }
            catch
            {
                // Ignore attribute read error.
            }

            (isSigned, signer) = CheckSignatureCached(path, signatureVerifierOverride);
        }
        else if (inWindowsDir)
        {
            // Protected Windows system executables might deny direct File.Exists / handle checks without admin; assume system dir unless falsified.
            isSigned = true;
        }

        // 1. Typosquatting Windows system executable names
        if (TyposquatSystemNames.Contains(proc.Name))
        {
            score += 85;
            reasonsRu.Add("Имя имитирует системный процесс Windows с опечаткой — ЭТО МОЖЕТ БЫТЬ ВИРУСОМ!");
            reasonsEn.Add("Process name typosquats a Windows system binary — THIS MAY BE MALWARE!");
        }

        // 2. Spoofed Windows core executable outside C:\Windows or unsigned
        if (CriticalSystemNames.Contains(proc.Name) && path.Length > 0 && (!inWindowsDir || !isSigned))
        {
            score += 90;
            reasonsRu.Add("Маскировка под системный процесс Windows вне папки C:\\Windows или без подписи — ЭТО МОЖЕТ БЫТЬ ВИРУСОМ!");
            reasonsEn.Add("System process name running outside C:\\Windows or unsigned — THIS MAY BE MALWARE!");
        }

        // 3. Double extension masquerading (.pdf.exe, .jpg.exe, .txt.exe)
        var fileName = path.Length > 0 ? Path.GetFileName(path) : proc.Name + ".exe";
        if (DoubleExtensionRegex().IsMatch(fileName))
        {
            score += 85;
            reasonsRu.Add($"Двойное расширение ({fileName}) маскируется под документ/картинку — ЭТО МОЖЕТ БЫТЬ ВИРУСОМ!");
            reasonsEn.Add($"Double extension ({fileName}) disguises an executable as a media/document — THIS MAY BE MALWARE!");
        }

        // 4. Known miner / RAT / stealer process names
        if (KnownMalwareNameTokens.Any(tok => proc.Name.Contains(tok, StringComparison.OrdinalIgnoreCase)))
        {
            score += 85;
            reasonsRu.Add("Имя процесса совпадает с известным майнером, трояном или стилером — ЭТО МОЖЕТ БЫТЬ ВИРУСОМ!");
            reasonsEn.Add("Process name matches a known miner, RAT, or stealer pattern — THIS MAY BE MALWARE!");
        }

        // 5. Execution from high-risk locations without trusted signature
        if (fileExists && !isSigned && !KnownSafeThirdPartyTools.Contains(proc.Name))
        {
            if (IsHighRiskTempOrPublicLocation(path))
            {
                score += 45;
                reasonsRu.Add("Запущен из временной/общедоступной папки (Temp / Public / ProgramData) без цифровой подписи — может быть вирусом.");
                reasonsEn.Add("Unsigned executable running from Temp / Public / ProgramData — may be malware.");
            }
            else if (IsUntrustedAppDataLocation(path))
            {
                score += 25;
                reasonsRu.Add("Неподписанная программа запущена напрямую из скрытой папки AppData.");
                reasonsEn.Add("Unsigned app running from an unrecognized AppData subfolder.");
            }
        }

        // 6. Hidden/System attribute outside C:\Windows without signature
        if (isHidden && !inWindowsDir && !isSigned)
        {
            score += 45;
            reasonsRu.Add("Исполняемый файл имеет скрытый/системный атрибут (Hidden) и не подписан — подозрительно.");
            reasonsEn.Add("Executable file is marked Hidden/System outside Windows folder and unsigned.");
        }

        // 7. Heavy CPU consumption by unsigned process in Temp/AppData/Public (possible crypto-miner)
        if (!isSigned && cpuPercent >= 18.0 && path.Length > 0 && !inWindowsDir && !PresetCatalog.DefaultGameProcesses.Contains(proc.Name, StringComparer.OrdinalIgnoreCase))
        {
            score += 40;
            reasonsRu.Add($"Сильная нагрузка на процессор ({cpuPercent:0.#}%) от неподписанного файла — возможен скрытый майнер!");
            reasonsEn.Add($"High CPU usage ({cpuPercent:0.#}%) from an unsigned executable — possible hidden crypto-miner!");
        }

        // 8. Unsigned script hosts (mshta, wscript, cscript)
        if (ScriptHostProcesses.Contains(proc.Name))
        {
            score += 30;
            reasonsRu.Add("В фоне работает интерпретатор скриптов (mshta/wscript/cscript) — проверьте, что вы сами его открыли.");
            reasonsEn.Add("Background script host (mshta/wscript/cscript) active — verify it is intentional.");
        }

        // 9. Persists in Windows startup AND has another warning
        if (inStartup && score > 0 && !isSigned)
        {
            score += 20;
            reasonsRu.Add("Прописан в автозагрузке Windows без цифровой подписи.");
            reasonsEn.Add("Registered in Windows Startup without a valid digital signature.");
        }

        var severity = ScoreToSeverity(score);
        if (severity == ThreatSeverity.Safe)
        {
            return null;
        }

        return new ProcessThreatReport(
            proc.Pid,
            proc.Name,
            proc.StartTimeUtcTicks,
            path.Length > 0 ? path : $"<{proc.Name}>",
            severity,
            Math.Min(100, score),
            reasonsRu,
            reasonsEn,
            isSigned,
            signer,
            isHidden,
            inStartup,
            cpuPercent,
            Math.Round(proc.WorkingSetBytes / (1024.0 * 1024.0), 1));
    }

    public IReadOnlyList<StartupItemThreat> ScanStartupEntries(
        IReadOnlySet<string> trustedSet,
        Func<string, bool>? signatureVerifierOverride = null)
    {
        var results = new List<StartupItemThreat>();

        void ScanRegRun(RegistryHive hive, RegistryView view, string subKey, string label)
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var key = baseKey.OpenSubKey(subKey);
                if (key is null) return;

                foreach (var valName in key.GetValueNames())
                {
                    var cmd = key.GetValue(valName) as string;
                    if (string.IsNullOrWhiteSpace(cmd)) continue;
                    results.Add(AnalyzeStartupEntry(valName, label, cmd, trustedSet, signatureVerifierOverride));
                }
            }
            catch
            {
                // Skip inaccessible registry hive.
            }
        }

        ScanRegRun(RegistryHive.CurrentUser, RegistryView.Default, @"Software\Microsoft\Windows\CurrentVersion\Run", @"HKCU\...\Run");
        ScanRegRun(RegistryHive.CurrentUser, RegistryView.Default, @"Software\Microsoft\Windows\CurrentVersion\RunOnce", @"HKCU\...\RunOnce");
        ScanRegRun(RegistryHive.LocalMachine, RegistryView.Registry64, @"Software\Microsoft\Windows\CurrentVersion\Run", @"HKLM\...\Run");
        ScanRegRun(RegistryHive.LocalMachine, RegistryView.Registry32, @"Software\Microsoft\Windows\CurrentVersion\Run", @"HKLM32\...\Run");

        var startupFolder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        if (Directory.Exists(startupFolder))
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(startupFolder))
                {
                    if (Path.GetFileName(file).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    results.Add(AnalyzeStartupEntry(Path.GetFileName(file), "Startup Folder", file, trustedSet, signatureVerifierOverride));
                }
            }
            catch
            {
                // Ignore Startup folder error.
            }
        }

        return results;
    }

    private StartupItemThreat AnalyzeStartupEntry(
        string name,
        string location,
        string command,
        IReadOnlySet<string> trustedSet,
        Func<string, bool>? signatureVerifierOverride)
    {
        var exe = ExtractExecutablePath(command);
        if ((exe is not null && trustedSet.Contains(exe)) || trustedSet.Contains(name))
        {
            return new StartupItemThreat(name, location, command, exe, ThreatSeverity.Safe, 0, [], [], true);
        }

        var reasonsRu = new List<string>();
        var reasonsEn = new List<string>();
        var score = 0;
        var isSigned = false;

        if (!string.IsNullOrWhiteSpace(exe) && File.Exists(exe))
        {
            (isSigned, _) = CheckSignatureCached(exe, signatureVerifierOverride);
        }

        if (SuspiciousCommandTokenRegex().IsMatch(command))
        {
            score += 75;
            reasonsRu.Add("Подозрительная скрытая/закодированная команда в автозагрузке (-w hidden / -enc / download) — ЭТО МОЖЕТ БЫТЬ ВИРУСОМ!");
            reasonsEn.Add("Obfuscated or hidden startup command (-w hidden / -enc / download) — THIS MAY BE MALWARE!");
        }

        if (!string.IsNullOrWhiteSpace(exe) && !isSigned)
        {
            var baseName = PresetCatalog.NormalizeProcessName(Path.GetFileNameWithoutExtension(exe));
            if (!KnownSafeThirdPartyTools.Contains(baseName))
            {
                if (IsHighRiskTempOrPublicLocation(exe))
                {
                    score += 65;
                    reasonsRu.Add("Автозапуск неподписанного файла из Temp / Public / ProgramData — может быть вирусом!");
                    reasonsEn.Add("Unsigned startup target located in Temp / Public / ProgramData — may be malware!");
                }
                else if (IsUntrustedAppDataLocation(exe))
                {
                    score += 30;
                    reasonsRu.Add("Неподписанный файл в автозагрузке из папки AppData.");
                    reasonsEn.Add("Unsigned startup file running from AppData.");
                }
            }
        }

        if (command.EndsWith(".vbs", StringComparison.OrdinalIgnoreCase)
            || command.EndsWith(".js", StringComparison.OrdinalIgnoreCase)
            || command.EndsWith(".hta", StringComparison.OrdinalIgnoreCase))
        {
            score += 55;
            reasonsRu.Add("Скрипт (.vbs / .js / .hta) в автозагрузке Windows — может быть вирусом!");
            reasonsEn.Add("Script (.vbs / .js / .hta) registered in Windows Startup — may be malware!");
        }

        return new StartupItemThreat(
            name,
            location,
            command,
            exe,
            ScoreToSeverity(score),
            Math.Min(100, score),
            reasonsRu,
            reasonsEn,
            isSigned);
    }

    public (bool Success, string Message) QuarantineProcessAndFile(
        ProcessThreatReport report,
        IProcessControl processControl,
        GameFreezeEngine? engine = null)
    {
        if (string.IsNullOrWhiteSpace(report.ExecutablePath) || !File.Exists(report.ExecutablePath))
        {
            return (false, "File not found on disk");
        }

        // First stop all running instances of this exact executable path (or at least target PID).
        var running = processControl.GetRunningProcesses()
            .Where(p => p.Pid == report.Pid
                || (!string.IsNullOrWhiteSpace(p.ExecutablePath)
                    && string.Equals(p.ExecutablePath, report.ExecutablePath, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        foreach (var proc in running)
        {
            if (processControl.CloseOrKillProcess(proc.Pid))
            {
                engine?.RecordExternalProcessTerminated(proc.Pid, proc.Name, proc.StartTimeUtcTicks, proc.WorkingSetBytes);
            }
        }

        try
        {
            Directory.CreateDirectory(_quarantineDir);
            var id = Guid.NewGuid().ToString("N")[..12];
            var origName = Path.GetFileName(report.ExecutablePath);
            var qFile = Path.Combine(_quarantineDir, $"{id}__{origName}.quarantine");
            var metaFile = Path.Combine(_quarantineDir, $"{id}.meta.json");
            var size = new FileInfo(report.ExecutablePath).Length;

            File.Move(report.ExecutablePath, qFile, overwrite: false);

            var meta = new QuarantinedItemInfo(
                id,
                origName,
                report.ExecutablePath,
                qFile,
                DateTime.UtcNow,
                size,
                report.ReasonsRu.FirstOrDefault() ?? "Suspicious executable");
            File.WriteAllText(metaFile, JsonSerializer.Serialize(meta, JsonOpts));
            return (true, qFile);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public IReadOnlyList<QuarantinedItemInfo> ListQuarantinedItems()
    {
        if (!Directory.Exists(_quarantineDir))
        {
            return [];
        }

        var list = new List<QuarantinedItemInfo>();
        foreach (var metaPath in Directory.EnumerateFiles(_quarantineDir, "*.meta.json"))
        {
            try
            {
                var item = JsonSerializer.Deserialize<QuarantinedItemInfo>(File.ReadAllText(metaPath), JsonOpts);
                if (item is not null && File.Exists(item.QuarantineFilePath))
                {
                    list.Add(item);
                }
            }
            catch
            {
                // Skip corrupt metadata.
            }
        }

        return list.OrderByDescending(x => x.QuarantinedAtUtc).ToList();
    }

    public bool RestoreFromQuarantine(string quarantineId)
    {
        var metaPath = Path.Combine(_quarantineDir, $"{quarantineId}.meta.json");
        if (!File.Exists(metaPath)) return false;

        try
        {
            var meta = JsonSerializer.Deserialize<QuarantinedItemInfo>(File.ReadAllText(metaPath), JsonOpts);
            if (meta is null || !File.Exists(meta.QuarantineFilePath)) return false;

            var dir = Path.GetDirectoryName(meta.OriginalPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.Move(meta.QuarantineFilePath, meta.OriginalPath, overwrite: false);
            File.Delete(metaPath);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool DeleteFromQuarantine(string quarantineId)
    {
        var metaPath = Path.Combine(_quarantineDir, $"{quarantineId}.meta.json");
        if (!File.Exists(metaPath)) return false;

        try
        {
            var meta = JsonSerializer.Deserialize<QuarantinedItemInfo>(File.ReadAllText(metaPath), JsonOpts);
            if (meta is not null && File.Exists(meta.QuarantineFilePath))
            {
                File.Delete(meta.QuarantineFilePath);
            }
            File.Delete(metaPath);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private (bool IsSigned, string? SignerName) CheckSignatureCached(string path, Func<string, bool>? overrideVerifier)
    {
        if (overrideVerifier is not null)
        {
            var signed = overrideVerifier(path);
            return (signed, signed ? "Trusted Test Signer" : null);
        }

        long len = 0;
        long writeTicks = 0;
        try
        {
            var fi = new FileInfo(path);
            len = fi.Length;
            writeTicks = fi.LastWriteTimeUtc.Ticks;
        }
        catch
        {
            return (false, null);
        }

        if (_sigCache.TryGetValue(path, out var cached)
            && cached.FileLength == len
            && cached.LastWriteUtcTicks == writeTicks)
        {
            return (cached.IsSignedTrusted, cached.SignerName);
        }

        var isTrusted = VerifyAuthenticodeOffline(path) || VerifyCatalogSignatureOffline(path);
        string? signer = null;
        if (isTrusted)
        {
            try
            {
                signer = FileVersionInfo.GetVersionInfo(path).CompanyName;
            }
            catch
            {
                signer = null;
            }
        }

        _sigCache[path] = new SignatureCheckResult(isTrusted, signer, len, writeTicks);
        return (isTrusted, signer);
    }

    private static bool VerifyCatalogSignatureOffline(string filePath)
    {
        nint hCatAdmin = nint.Zero;
        nint hCatInfo = nint.Zero;
        try
        {
            if (!NativeMethods.CryptCATAdminAcquireContext(out hCatAdmin, nint.Zero, 0) || hCatAdmin == nint.Zero)
            {
                return false;
            }

            byte[] hash;
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                uint hashSize = 0;
                _ = NativeMethods.CryptCATAdminCalcHashFromFileHandle(fs.SafeFileHandle.DangerousGetHandle(), ref hashSize, null, 0);
                if (hashSize == 0 || hashSize > 256)
                {
                    return false;
                }

                hash = new byte[hashSize];
                if (!NativeMethods.CryptCATAdminCalcHashFromFileHandle(fs.SafeFileHandle.DangerousGetHandle(), ref hashSize, hash, 0))
                {
                    return false;
                }
            }

            nint prev = nint.Zero;
            hCatInfo = NativeMethods.CryptCATAdminEnumCatalogFromHash(hCatAdmin, hash, (uint)hash.Length, 0, ref prev);
            if (hCatInfo == nint.Zero)
            {
                return false;
            }

            var catInfo = new NativeMethods.CatalogInfo { StructSize = (uint)Marshal.SizeOf<NativeMethods.CatalogInfo>() };
            if (!NativeMethods.CryptCATCatalogInfoFromContext(hCatInfo, ref catInfo, 0)
                || string.IsNullOrWhiteSpace(catInfo.CatalogFile))
            {
                return false;
            }

            return VerifyAuthenticodeOffline(catInfo.CatalogFile);
        }
        catch
        {
            return false;
        }
        finally
        {
            if (hCatInfo != nint.Zero && hCatAdmin != nint.Zero)
            {
                _ = NativeMethods.CryptCATAdminReleaseCatalogContext(hCatAdmin, hCatInfo, 0);
            }
            if (hCatAdmin != nint.Zero)
            {
                _ = NativeMethods.CryptCATAdminReleaseContext(hCatAdmin, 0);
            }
        }
    }

    private static bool VerifyAuthenticodeOffline(string filePath)
    {
        nint fileInfoPtr = nint.Zero;
        var guid = NativeMethods.WintrustActionGenericVerifyV2;
        var data = new NativeMethods.WinTrustData
        {
            StructSize = (uint)Marshal.SizeOf<NativeMethods.WinTrustData>(),
            UIChoice = 2,          // WTD_UI_NONE
            RevocationChecks = 0,  // WTD_REVOKE_NONE
            UnionChoice = 1,       // WTD_CHOICE_FILE
            StateAction = 1,       // WTD_STATEACTION_VERIFY
            ProvFlags = 0x1000     // WTD_CACHE_ONLY_URL_RETRIEVAL
        };

        try
        {
            var fileInfo = new NativeMethods.WinTrustFileInfo
            {
                StructSize = (uint)Marshal.SizeOf<NativeMethods.WinTrustFileInfo>(),
                FilePath = filePath
            };
            fileInfoPtr = Marshal.AllocHGlobal(Marshal.SizeOf<NativeMethods.WinTrustFileInfo>());
            Marshal.StructureToPtr(fileInfo, fileInfoPtr, false);
            data.FileInfoPtr = fileInfoPtr;

            var result = NativeMethods.WinVerifyTrust(nint.Zero, ref guid, ref data);
            return result == 0;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (data.StateData != nint.Zero)
            {
                data.StateAction = 2; // WTD_STATEACTION_CLOSE
                _ = NativeMethods.WinVerifyTrust(nint.Zero, ref guid, ref data);
            }
            if (fileInfoPtr != nint.Zero)
            {
                Marshal.FreeHGlobal(fileInfoPtr);
            }
        }
    }

    private static ThreatSeverity ScoreToSeverity(int score) => score switch
    {
        >= 70 => ThreatSeverity.HighRisk,
        >= 40 => ThreatSeverity.MediumSuspicious,
        >= 20 => ThreatSeverity.LowWarning,
        _ => ThreatSeverity.Safe
    };

    private static bool IsHighRiskTempOrPublicLocation(string path)
    {
        var lower = path.ToLowerInvariant();
        return lower.Contains(@"\appdata\local\temp\")
            || lower.StartsWith(Path.GetTempPath().ToLowerInvariant(), StringComparison.Ordinal)
            || lower.Contains(@"\users\public\")
            || lower.Contains(@"\windows\temp\")
            || (lower.Contains(@"\programdata\")
                && !lower.Contains(@"\programdata\microsoft\")
                && !lower.Contains(@"\programdata\kaspersky"));
    }

    private static bool IsUntrustedAppDataLocation(string path)
    {
        var lower = path.ToLowerInvariant();
        if (!lower.Contains(@"\appdata\"))
        {
            return false;
        }

        return !SafeAppDataVendors.Any(safe => lower.Contains(safe, StringComparison.Ordinal));
    }

    private static bool IsSubPathOf(string path, string rootDir)
    {
        var p = path.TrimEnd('\\', '/');
        var r = rootDir.TrimEnd('\\', '/');
        return p.Length > r.Length
            && p.StartsWith(r, StringComparison.OrdinalIgnoreCase)
            && (p[r.Length] == '\\' || p[r.Length] == '/');
    }

    private static string? ExtractExecutablePath(string command)
    {
        var trimmed = command.Trim();
        if (trimmed.StartsWith('"'))
        {
            var end = trimmed.IndexOf('"', 1);
            if (end > 1)
            {
                return trimmed[1..end];
            }
        }

        var exeIdx = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeIdx >= 0)
        {
            return trimmed[..(exeIdx + 4)].Trim('"');
        }

        return File.Exists(trimmed) ? trimmed : null;
    }
}
