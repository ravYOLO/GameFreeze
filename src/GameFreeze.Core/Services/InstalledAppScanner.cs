using System.Collections.Concurrent;
using System.Diagnostics;
using GameFreeze.Core.Models;
using GameFreeze.Core.Native;
using Microsoft.Win32;

namespace GameFreeze.Core.Services;

public sealed class InstalledAppScanner
{
    private sealed class MutableAppEntry
    {
        public required string Name { get; set; }
        public string Publisher { get; set; } = string.Empty;
        public string Version { get; set; } = string.Empty;
        public long EstimatedBytes { get; set; }
        public string InstallLocation { get; set; } = string.Empty;
        public string? ExePath { get; set; }
        public string SourceTag { get; set; } = "Registry";
    }

    private readonly ConcurrentDictionary<string, long> _dirSizeCache = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<InstalledAppInfo> Scan(
        IReadOnlyList<ProcessSnapshot> runningProcesses,
        bool forceRecalculateSizes = false,
        CancellationToken cancellationToken = default)
    {
        if (forceRecalculateSizes)
        {
            _dirSizeCache.Clear();
        }

        var entries = new Dictionary<string, MutableAppEntry>(StringComparer.OrdinalIgnoreCase);

        ReadUninstallRegistry(RegistryHive.LocalMachine, RegistryView.Registry64, entries);
        ReadUninstallRegistry(RegistryHive.LocalMachine, RegistryView.Registry32, entries);
        ReadUninstallRegistry(RegistryHive.CurrentUser, RegistryView.Default, entries);

        ScanWellKnownUserAppFolders(entries);

        // Build fast lookup of live RAM per process name and executable path.
        var runningByProc = runningProcesses
            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => (TotalMb: Math.Round(g.Sum(x => x.WorkingSetBytes) / (1024.0 * 1024.0), 1),
                      Paths: g.Select(x => x.ExecutablePath).Where(p => !string.IsNullOrWhiteSpace(p)).Cast<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList()),
                StringComparer.OrdinalIgnoreCase);

        // Also include standalone running non-OS apps (e.g. portable games/apps from Desktop/Downloads/Roblox)
        var windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        foreach (var proc in runningProcesses)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(proc.ExecutablePath)
                || proc.ExecutablePath.StartsWith(windowsDir, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var procDir = Path.GetDirectoryName(proc.ExecutablePath);
            if (string.IsNullOrWhiteSpace(procDir))
            {
                continue;
            }

            var matched = entries.Values.Any(e =>
                (!string.IsNullOrWhiteSpace(e.InstallLocation)
                 && IsSubPathOf(proc.ExecutablePath, e.InstallLocation))
                || (!string.IsNullOrWhiteSpace(e.ExePath)
                    && string.Equals(e.ExePath, proc.ExecutablePath, StringComparison.OrdinalIgnoreCase))
                || NormalizeKey(e.Name) == NormalizeKey(proc.Name));

            if (!matched && !IsUnsafeGenericFolder(procDir))
            {
                var friendly = PresetCatalog.PopularGames
                    .FirstOrDefault(g => g.ProcessName.Equals(proc.Name, StringComparison.OrdinalIgnoreCase))?.DisplayName
                    ?? Path.GetFileNameWithoutExtension(proc.ExecutablePath);
                var key = NormalizeKey(friendly + "|" + procDir);
                if (!entries.ContainsKey(key))
                {
                    entries[key] = new MutableAppEntry
                    {
                        Name = friendly,
                        Publisher = "Running Portable / Local",
                        InstallLocation = procDir,
                        ExePath = proc.ExecutablePath,
                        SourceTag = "Running"
                    };
                }
            }
        }

        var unsafePrefixes = BuildUnsafeGenericFolders();
        var results = new List<InstalledAppInfo>(entries.Count);

        foreach (var entry in entries.Values)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            long bytes = entry.EstimatedBytes;
            if (!string.IsNullOrWhiteSpace(entry.InstallLocation)
                && Directory.Exists(entry.InstallLocation)
                && !IsUnsafeGenericFolder(entry.InstallLocation, unsafePrefixes))
            {
                var counted = GetDirectorySizeCached(entry.InstallLocation, cancellationToken);
                if (counted > bytes)
                {
                    bytes = counted;
                }
            }
            else if (bytes == 0 && !string.IsNullOrWhiteSpace(entry.ExePath) && File.Exists(entry.ExePath))
            {
                try
                {
                    bytes = new FileInfo(entry.ExePath).Length;
                }
                catch
                {
                    // Ignore locked file.
                }
            }

            var (isRunning, liveRamMb, matchedProc) = MatchRunningApp(entry, runningByProc);
            if (bytes < 64 * 1024 && !isRunning)
            {
                // Skip tiny empty stubs unless currently active.
                continue;
            }

            var sizeMb = Math.Round(bytes / (1024.0 * 1024.0), 1);
            results.Add(new InstalledAppInfo(
                entry.Name,
                string.IsNullOrWhiteSpace(entry.Publisher) ? "—" : entry.Publisher,
                string.IsNullOrWhiteSpace(entry.Version) ? "—" : entry.Version,
                bytes,
                sizeMb,
                entry.InstallLocation,
                entry.ExePath,
                isRunning,
                liveRamMb,
                matchedProc,
                entry.SourceTag));
        }

        return results
            .OrderByDescending(a => a.SizeBytes)
            .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void ReadUninstallRegistry(
        RegistryHive hive,
        RegistryView view,
        Dictionary<string, MutableAppEntry> entries)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            if (uninstall is null)
            {
                return;
            }

            foreach (var subName in uninstall.GetSubKeyNames())
            {
                try
                {
                    using var sub = uninstall.OpenSubKey(subName);
                    if (sub is null)
                    {
                        continue;
                    }

                    var sysComp = sub.GetValue("SystemComponent");
                    if (sysComp is int sc && sc == 1)
                    {
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(sub.GetValue("ParentKeyName") as string))
                    {
                        continue;
                    }

                    var displayName = (sub.GetValue("DisplayName") as string)?.Trim();
                    if (string.IsNullOrWhiteSpace(displayName))
                    {
                        continue;
                    }

                    var installLoc = CleanPath(sub.GetValue("InstallLocation") as string);
                    var displayIcon = CleanExeFromCommand(sub.GetValue("DisplayIcon") as string);
                    var uninstallCmd = CleanExeFromCommand(sub.GetValue("UninstallString") as string);
                    var exePath = displayIcon ?? uninstallCmd;

                    if (string.IsNullOrWhiteSpace(installLoc) && !string.IsNullOrWhiteSpace(exePath))
                    {
                        var dir = Path.GetDirectoryName(exePath);
                        if (!string.IsNullOrWhiteSpace(dir) && !IsUnsafeGenericFolder(dir))
                        {
                            installLoc = dir;
                        }
                    }

                    long estimatedBytes = 0;
                    if (sub.GetValue("EstimatedSize") is int estKb && estKb > 0)
                    {
                        estimatedBytes = estKb * 1024L;
                    }
                    else if (sub.GetValue("EstimatedSize") is long estKbLong && estKbLong > 0)
                    {
                        estimatedBytes = estKbLong * 1024L;
                    }

                    var publisher = (sub.GetValue("Publisher") as string)?.Trim() ?? string.Empty;
                    var version = (sub.GetValue("DisplayVersion") as string)?.Trim() ?? string.Empty;

                    var key = NormalizeKey(displayName);
                    if (entries.TryGetValue(key, out var existing))
                    {
                        if (estimatedBytes > existing.EstimatedBytes)
                        {
                            existing.EstimatedBytes = estimatedBytes;
                        }
                        if (string.IsNullOrWhiteSpace(existing.InstallLocation) && !string.IsNullOrWhiteSpace(installLoc))
                        {
                            existing.InstallLocation = installLoc;
                        }
                        if (string.IsNullOrWhiteSpace(existing.ExePath) && !string.IsNullOrWhiteSpace(exePath))
                        {
                            existing.ExePath = exePath;
                        }
                    }
                    else
                    {
                        entries[key] = new MutableAppEntry
                        {
                            Name = displayName,
                            Publisher = publisher,
                            Version = version,
                            EstimatedBytes = estimatedBytes,
                            InstallLocation = installLoc,
                            ExePath = exePath,
                            SourceTag = hive == RegistryHive.CurrentUser ? "User" : "System"
                        };
                    }
                }
                catch
                {
                    // Skip unreadable key.
                }
            }
        }
        catch
        {
            // Registry view inaccessible.
        }
    }

    private static void ScanWellKnownUserAppFolders(Dictionary<string, MutableAppEntry> entries)
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roots = new[]
        {
            Path.Combine(localAppData, "Programs"),
            Path.Combine(localAppData, "Roblox")
        };

        foreach (var root in roots)
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            if (Path.GetFileName(root).Equals("Roblox", StringComparison.OrdinalIgnoreCase))
            {
                var key = NormalizeKey("Roblox");
                if (!entries.TryGetValue(key, out var existing))
                {
                    entries[key] = new MutableAppEntry
                    {
                        Name = "Roblox",
                        Publisher = "Roblox Corporation",
                        InstallLocation = root,
                        SourceTag = "User"
                    };
                }
                else if (string.IsNullOrWhiteSpace(existing.InstallLocation))
                {
                    existing.InstallLocation = root;
                }
                continue;
            }

            try
            {
                foreach (var dir in Directory.EnumerateDirectories(root))
                {
                    var name = Path.GetFileName(dir);
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        continue;
                    }

                    var key = NormalizeKey(name);
                    if (!entries.ContainsKey(key))
                    {
                        entries[key] = new MutableAppEntry
                        {
                            Name = name,
                            Publisher = "Local App",
                            InstallLocation = dir,
                            SourceTag = "User"
                        };
                    }
                }
            }
            catch
            {
                // Ignore restricted directories.
            }
        }
    }

    private long GetDirectorySizeCached(string dirPath, CancellationToken token)
    {
        var trimmed = dirPath.TrimEnd('\\', '/');
        if (_dirSizeCache.TryGetValue(trimmed, out var cached))
        {
            return cached;
        }

        long total = 0;
        var sw = Stopwatch.StartNew();
        var fileCount = 0;
        try
        {
            var opts = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System
            };

            foreach (var file in new DirectoryInfo(trimmed).EnumerateFiles("*", opts))
            {
                if (token.IsCancellationRequested)
                {
                    break;
                }

                try
                {
                    total += file.Length;
                }
                catch
                {
                    // Skip locked/transient files.
                }

                fileCount++;
                if (fileCount >= 30_000 || sw.ElapsedMilliseconds > 450)
                {
                    break;
                }
            }
        }
        catch
        {
            // Ignore directory traversal errors.
        }

        _dirSizeCache[trimmed] = total;
        return total;
    }

    private static (bool IsRunning, double LiveRamMb, string? MatchedProc) MatchRunningApp(
        MutableAppEntry entry,
        Dictionary<string, (double TotalMb, List<string> Paths)> runningByProc)
    {
        var exeBase = !string.IsNullOrWhiteSpace(entry.ExePath)
            ? PresetCatalog.NormalizeProcessName(Path.GetFileNameWithoutExtension(entry.ExePath))
            : string.Empty;

        if (exeBase.Length > 0 && runningByProc.TryGetValue(exeBase, out var exact))
        {
            return (true, exact.TotalMb, exeBase);
        }

        if (!string.IsNullOrWhiteSpace(entry.InstallLocation))
        {
            foreach (var kv in runningByProc)
            {
                if (kv.Value.Paths.Any(p => IsSubPathOf(p, entry.InstallLocation)))
                {
                    return (true, kv.Value.TotalMb, kv.Key);
                }
            }
        }

        var entryKey = NormalizeKey(entry.Name);
        foreach (var kv in runningByProc)
        {
            if (NormalizeKey(kv.Key) == entryKey)
            {
                return (true, kv.Value.TotalMb, kv.Key);
            }
        }

        return (false, 0, null);
    }

    private static HashSet<string> BuildUnsafeGenericFolders()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string? p)
        {
            if (!string.IsNullOrWhiteSpace(p))
            {
                set.Add(p.Trim().TrimEnd('\\', '/'));
            }
        }

        Add(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.System));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.Desktop));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
        Add(Path.GetTempPath());
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
        return set;
    }

    private static bool IsUnsafeGenericFolder(string dirPath, HashSet<string>? cache = null)
    {
        var norm = dirPath.Trim().Trim('"').TrimEnd('\\', '/');
        if (norm.Length <= 3 || Path.GetDirectoryName(norm) is null)
        {
            return true;
        }

        cache ??= BuildUnsafeGenericFolders();
        return cache.Contains(norm);
    }

    private static bool IsSubPathOf(string filePath, string dirPath)
    {
        var f = filePath.Trim().TrimEnd('\\', '/');
        var d = dirPath.Trim().TrimEnd('\\', '/');
        return f.Length > d.Length
            && f.StartsWith(d, StringComparison.OrdinalIgnoreCase)
            && (f[d.Length] == '\\' || f[d.Length] == '/');
    }

    private static string CleanPath(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        return raw.Trim().Trim('"');
    }

    private static string? CleanExeFromCommand(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        if (trimmed.StartsWith('"'))
        {
            var endQuote = trimmed.IndexOf('"', 1);
            if (endQuote > 1)
            {
                trimmed = trimmed[1..endQuote];
            }
        }
        else
        {
            var exeIdx = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIdx >= 0)
            {
                trimmed = trimmed[..(exeIdx + 4)];
            }
            else
            {
                var commaIdx = trimmed.IndexOf(',');
                if (commaIdx > 0)
                {
                    trimmed = trimmed[..commaIdx];
                }
            }
        }

        return File.Exists(trimmed) ? trimmed : null;
    }

    private static string NormalizeKey(string raw)
    {
        var chars = raw.Where(char.IsLetterOrDigit).ToArray();
        return new string(chars).ToLowerInvariant();
    }
}
