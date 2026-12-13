using GameFreeze.Core.Models;
using GameFreeze.Core.Native;

namespace GameFreeze.Core.Services;

public sealed class GameFreezeEngine
{
    private const int MaxLogEntries = 100;
    private const double HeavyAppThresholdMb = 180.0;
    private const double HeavyAppCpuThresholdPct = 1.5;

    private sealed record TrimmedBaselineEntry(int Pid, long StartTimeUtcTicks, double BaselineWorkingSetMb);

    private readonly object _sync = new();
    private readonly IProcessControl _processControl;
    private readonly FrozenStateJournal _journal;
    private readonly Dictionary<int, FrozenEntry> _frozen = new();
    private readonly Dictionary<int, ThrottledEntry> _throttled = new();
    private readonly Dictionary<int, TrimmedBaselineEntry> _trimmedBaselines = new();
    private readonly HashSet<(int Pid, long StartTimeUtcTicks)> _closedUniquePids = new();
    private readonly Dictionary<int, long> _prevProcCpuTicks = new();
    private readonly List<string> _events = [];

    private FreezeConfig _config;
    private bool _manualFreezeOverride;
    private EngineMode _mode = EngineMode.Idle;
    private string? _activeGameName;
    private int? _activeGamePid;
    private bool _isGameForeground;
    private BoostedGameEntry? _boostedGame;
    private Guid? _previousPowerScheme;
    private bool _timerBoostActive;
    private double _closedSessionMb;
    private DateTime _lastSampleUtc = DateTime.UtcNow;
    private DateTime _lastSelfTrimUtc = DateTime.MinValue;

    public GameFreezeEngine(
        IProcessControl processControl,
        FrozenStateJournal journal,
        FreezeConfig? initialConfig = null)
    {
        _processControl = processControl;
        _journal = journal;
        _config = initialConfig ?? FreezeConfig.CreateDefault();
    }

    public bool IsManualFreezeActive
    {
        get { lock (_sync) return _manualFreezeOverride; }
    }

    public FreezeConfig Config
    {
        get { lock (_sync) return _config; }
    }

    public void UpdateConfig(FreezeConfig config)
    {
        lock (_sync)
        {
            _config = config;
        }
    }

    public int RecoverOrphansOnStartup()
    {
        lock (_sync)
        {
            return _journal.RecoverOrphans(_processControl, AddEvent);
        }
    }

    public FreezeStatusSnapshot ToggleManualFreeze()
    {
        lock (_sync)
        {
            _manualFreezeOverride = !_manualFreezeOverride;
            AddEvent(_manualFreezeOverride
                ? "Manual boost enabled (button/hotkey)"
                : "Manual boost disabled — restoring all processes");
            return TickInternal();
        }
    }

    public FreezeStatusSnapshot Tick()
    {
        lock (_sync)
        {
            return TickInternal();
        }
    }

    public FreezeStatusSnapshot InspectStatus()
    {
        lock (_sync)
        {
            var running = _processControl.GetRunningProcesses();
            var runningByPid = running.ToDictionary(p => p.Pid);
            var foregroundPid = _processControl.GetForegroundProcessId();
            var (detectedGame, isForeground) = DetectActiveGame(running, _config.GetNormalizedGameNames(), foregroundPid);
            var persisted = _journal.Load();

            var activeFrozen = _frozen.Count > 0 ? _frozen.Values.ToList() : persisted.Frozen;
            var activeThrottled = _throttled.Count > 0 ? _throttled.Values.ToList() : persisted.Throttled;
            var mode = _manualFreezeOverride || activeFrozen.Count > 0 || activeThrottled.Count > 0
                ? EngineMode.Freezing
                : (!_config.AutoFreezeEnabled ? EngineMode.Disabled : (detectedGame is null ? EngineMode.Idle : (_config.ResumeOnAltTab && !isForeground ? EngineMode.PausedOnAltTab : EngineMode.Freezing)));

            return BuildSnapshot(
                mode,
                detectedGame?.Name,
                detectedGame?.Pid,
                isForeground,
                _boostedGame is not null || persisted.BoostedGame is not null,
                _previousPowerScheme.HasValue || !string.IsNullOrWhiteSpace(persisted.PreviousPowerSchemeGuid),
                _timerBoostActive,
                activeFrozen,
                activeThrottled,
                running,
                runningByPid,
                0);
        }
    }

    public FreezeStatusSnapshot CleanAllBackgroundRamNow()
    {
        lock (_sync)
        {
            var running = _processControl.GetRunningProcesses().ToList();
            var gameNames = _config.GetNormalizedGameNames();
            var whitelist = _config.GetNormalizedWhitelist();
            long totalBytes = 0;
            var trimmedApps = 0;

            foreach (var proc in running)
            {
                if (ProtectedProcesses.IsProtected(proc.Pid, proc.Name, _processControl.CurrentProcessId, gameNames, whitelist))
                {
                    continue;
                }

                if (proc.WorkingSetBytes < 12 * 1024 * 1024)
                {
                    continue;
                }

                var reclaimed = _processControl.TrimWorkingSet(proc.Pid);
                if (reclaimed > 0)
                {
                    RecordTrimBaseline(proc, reclaimed);
                    totalBytes += reclaimed;
                    trimmedApps++;
                }
            }

            // Also trim GameFreeze's own working set so the app itself stays slim.
            _ = _processControl.TrimWorkingSet(_processControl.CurrentProcessId);

            var mb = ToMb(totalBytes);
            AddEvent($"RAM Clean: trimmed {mb:0.#} MB across {trimmedApps} process(es)");
            return BuildSnapshotFromCurrentRunning();
        }
    }

    public FreezeStatusSnapshot CloseSafeBloatNow()
    {
        lock (_sync)
        {
            var running = _processControl.GetRunningProcesses().ToList();
            var gameNames = _config.GetNormalizedGameNames();
            var whitelist = _config.GetNormalizedWhitelist();
            long freedBytes = 0;
            var closedCount = 0;

            foreach (var proc in running)
            {
                var bloat = PresetCatalog.FindBloatInfo(proc.Name);
                if (bloat is null || !bloat.SafeToCloseAutomatically)
                {
                    continue;
                }

                if (ProtectedProcesses.IsProtected(proc.Pid, proc.Name, _processControl.CurrentProcessId, gameNames, whitelist))
                {
                    continue;
                }

                if (_frozen.ContainsKey(proc.Pid))
                {
                    _ = _processControl.ResumeProcess(proc.Pid);
                    _frozen.Remove(proc.Pid);
                }
                _throttled.Remove(proc.Pid);

                if (_processControl.CloseOrKillProcess(proc.Pid))
                {
                    if (TryRecordClosedProcess(proc))
                    {
                        freedBytes += proc.WorkingSetBytes;
                    }
                    closedCount++;
                }
            }

            var mb = ToMb(freedBytes);
            SaveJournal();
            AddEvent(closedCount > 0
                ? $"Closed {closedCount} useless bloat process(es) (+{mb:0.#} MB)"
                : "No auto-closable bloat running right now");
            return BuildSnapshotFromCurrentRunning();
        }
    }

    public FreezeStatusSnapshot TrimAppByName(string appName)
    {
        lock (_sync)
        {
            var norm = PresetCatalog.NormalizeProcessName(appName);
            var running = _processControl.GetRunningProcesses().Where(p => p.Name == norm).ToList();
            long total = 0;
            foreach (var p in running)
            {
                var reclaimed = _processControl.TrimWorkingSet(p.Pid);
                if (reclaimed > 0)
                {
                    RecordTrimBaseline(p, reclaimed);
                    total += reclaimed;
                }
            }

            var mb = ToMb(total);
            AddEvent($"Trimmed {norm}: {mb:0.#} MB");
            return BuildSnapshotFromCurrentRunning();
        }
    }

    public FreezeStatusSnapshot CloseAppByName(string appName)
    {
        lock (_sync)
        {
            var norm = PresetCatalog.NormalizeProcessName(appName);
            var gameNames = _config.GetNormalizedGameNames();
            var whitelist = _config.GetNormalizedWhitelist();
            var targets = _processControl.GetRunningProcesses().Where(p => p.Name == norm).ToList();
            long freedBytes = 0;
            var closed = 0;

            foreach (var proc in targets)
            {
                if (ProtectedProcesses.IsProtected(proc.Pid, proc.Name, _processControl.CurrentProcessId, gameNames, whitelist))
                {
                    continue;
                }

                if (_frozen.ContainsKey(proc.Pid))
                {
                    _ = _processControl.ResumeProcess(proc.Pid);
                    _frozen.Remove(proc.Pid);
                }
                _throttled.Remove(proc.Pid);

                if (_processControl.CloseOrKillProcess(proc.Pid))
                {
                    if (TryRecordClosedProcess(proc))
                    {
                        freedBytes += proc.WorkingSetBytes;
                    }
                    closed++;
                }
            }

            var mb = ToMb(freedBytes);
            SaveJournal();
            if (closed > 0)
            {
                AddEvent($"Closed {norm} ({closed}x, +{mb:0.#} MB)");
            }
            return BuildSnapshotFromCurrentRunning();
        }
    }

    public FreezeStatusSnapshot FreezeAppNowByName(string appName)
    {
        lock (_sync)
        {
            var norm = PresetCatalog.NormalizeProcessName(appName);
            var gameNames = _config.GetNormalizedGameNames();
            var whitelist = _config.GetNormalizedWhitelist();
            var matches = _processControl.GetRunningProcesses()
                .Where(p => p.Name == norm && !_frozen.ContainsKey(p.Pid))
                .ToList();

            if (matches.Count > 0)
            {
                if (!_config.CustomFreezeProcesses.Any(x => PresetCatalog.NormalizeProcessName(x) == norm)
                    && !_config.GetEffectiveTargetNames().Contains(norm))
                {
                    _config.CustomFreezeProcesses.Add(norm);
                }
                SuspendProcesses(matches, gameNames, whitelist);
                SaveJournal();
            }

            return BuildSnapshotFromCurrentRunning();
        }
    }

    public FreezeStatusSnapshot ResumeSingleProcess(int pid)
    {
        lock (_sync)
        {
            var running = _processControl.GetRunningProcesses().ToDictionary(p => p.Pid);
            if (_frozen.TryGetValue(pid, out var frozen))
            {
                ResumeEntries([frozen], running);
            }

            if (_throttled.TryGetValue(pid, out var throttled))
            {
                RestoreThrottled([throttled], running);
            }

            SaveJournal();
            return BuildSnapshot(
                _mode,
                _activeGameName,
                _activeGamePid,
                _isGameForeground,
                _boostedGame is not null,
                _previousPowerScheme.HasValue,
                _timerBoostActive,
                _frozen.Values.ToList(),
                _throttled.Values.ToList(),
                running.Values.ToList(),
                running,
                0);
        }
    }

    public FreezeStatusSnapshot ResumeAll(string reason = "Restored all processes")
    {
        lock (_sync)
        {
            _manualFreezeOverride = false;
            var running = _processControl.GetRunningProcesses();
            var runningByPid = running.ToDictionary(p => p.Pid);
            ResumeEntries(_frozen.Values.ToList(), runningByPid);
            RestoreThrottled(_throttled.Values.ToList(), runningByPid);
            RestoreBoostedGame(runningByPid);
            RestorePowerPlan();
            SetTimerBoost(false);
            SaveJournal();

            _mode = _config.AutoFreezeEnabled ? EngineMode.Idle : EngineMode.Disabled;
            AddEvent(reason);
            return BuildSnapshot(
                _mode,
                _activeGameName,
                _activeGamePid,
                _isGameForeground,
                false,
                false,
                false,
                [],
                [],
                running,
                runningByPid,
                0);
        }
    }

    private FreezeStatusSnapshot TickInternal()
    {
        var nowUtc = DateTime.UtcNow;
        var elapsedSec = Math.Max(0.25, (nowUtc - _lastSampleUtc).TotalSeconds);
        _lastSampleUtc = nowUtc;

        var running = _processControl.GetRunningProcesses();
        var runningByPid = running.ToDictionary(p => p.Pid);
        var foregroundPid = _processControl.GetForegroundProcessId();
        var gameNames = _config.GetNormalizedGameNames();
        var freezeTargets = _config.GetEffectiveTargetNames();
        var softTargets = _config.GetEffectiveSoftThrottleNames();
        var whitelist = _config.GetNormalizedWhitelist();

        var (detectedGame, isForeground) = DetectActiveGame(running, gameNames, foregroundPid);
        _activeGameName = detectedGame?.Name;
        _activeGamePid = detectedGame?.Pid;
        _isGameForeground = isForeground;

        bool shouldBoost;
        if (_manualFreezeOverride)
        {
            shouldBoost = true;
            _mode = EngineMode.ManualFreeze;
        }
        else if (!_config.AutoFreezeEnabled)
        {
            shouldBoost = false;
            _mode = EngineMode.Disabled;
        }
        else if (detectedGame is null)
        {
            shouldBoost = false;
            _mode = EngineMode.Idle;
        }
        else if (_config.ResumeOnAltTab && !isForeground)
        {
            shouldBoost = false;
            _mode = EngineMode.PausedOnAltTab;
        }
        else
        {
            shouldBoost = true;
            _mode = EngineMode.Freezing;
        }

        PruneStaleTrackedEntries(runningByPid);

        var plan = ProcessPlanner.BuildPlan(
            shouldBoost,
            running,
            _frozen,
            _throttled,
            freezeTargets,
            softTargets,
            gameNames,
            whitelist,
            _processControl.CurrentProcessId,
            foregroundPid);

        if (plan.ToResume.Count > 0)
        {
            ResumeEntries(plan.ToResume, runningByPid);
        }

        if (plan.ToUnthrottle.Count > 0)
        {
            RestoreThrottled(plan.ToUnthrottle, runningByPid);
        }

        if (plan.ToSuspend.Count > 0)
        {
            SuspendProcesses(plan.ToSuspend, gameNames, whitelist);
        }

        if (plan.ToSoftThrottle.Count > 0)
        {
            ApplySoftThrottle(plan.ToSoftThrottle, gameNames, whitelist);
        }

        if (plan.ToSuspend.Count > 0 || plan.ToSoftThrottle.Count > 0)
        {
            // Refresh live working sets immediately after EmptyWorkingSet so LiveSavedMb reflects real current savings.
            running = _processControl.GetRunningProcesses();
            runningByPid = running.ToDictionary(p => p.Pid);
        }

        ApplyGameBoostAndPowerPlan(shouldBoost, detectedGame, runningByPid);
        SetTimerBoost(shouldBoost && _config.EnableTimerResolutionBoost);

        // Trim GameFreeze's own working set periodically so it stays lightweight (~40-60 MB).
        if ((nowUtc - _lastSelfTrimUtc).TotalSeconds >= 12)
        {
            _lastSelfTrimUtc = nowUtc;
            _ = _processControl.TrimWorkingSet(_processControl.CurrentProcessId);
        }

        SaveJournal();
        return BuildSnapshot(
            _mode,
            _activeGameName,
            _activeGamePid,
            _isGameForeground,
            _boostedGame is not null,
            _previousPowerScheme.HasValue,
            _timerBoostActive,
            _frozen.Values.ToList(),
            _throttled.Values.ToList(),
            running,
            runningByPid,
            elapsedSec);
    }

    private FreezeStatusSnapshot BuildSnapshotFromCurrentRunning()
    {
        var running = _processControl.GetRunningProcesses();
        var runningByPid = running.ToDictionary(p => p.Pid);
        return BuildSnapshot(
            _mode,
            _activeGameName,
            _activeGamePid,
            _isGameForeground,
            _boostedGame is not null,
            _previousPowerScheme.HasValue,
            _timerBoostActive,
            _frozen.Values.ToList(),
            _throttled.Values.ToList(),
            running,
            runningByPid,
            0);
    }

    private static (ProcessSnapshot? Game, bool IsForeground) DetectActiveGame(
        IReadOnlyList<ProcessSnapshot> running,
        IReadOnlySet<string> gameNames,
        int? foregroundPid)
    {
        if (gameNames.Count == 0)
        {
            return (null, false);
        }

        var matchingGames = running.Where(p => gameNames.Contains(p.Name)).ToList();
        if (matchingGames.Count == 0)
        {
            return (null, false);
        }

        if (foregroundPid.HasValue)
        {
            var fgGame = matchingGames.FirstOrDefault(g => g.Pid == foregroundPid.Value);
            if (fgGame is not null)
            {
                return (fgGame, true);
            }
        }

        var primary = matchingGames.OrderByDescending(g => g.WorkingSetBytes).First();
        return (primary, false);
    }

    private void PruneStaleTrackedEntries(IReadOnlyDictionary<int, ProcessSnapshot> runningByPid)
    {
        foreach (var kv in _frozen.ToList())
        {
            if (!FrozenStateJournal.MatchesLiveProcess(runningByPid, kv.Key, kv.Value.Name, kv.Value.StartTimeUtcTicks))
            {
                _frozen.Remove(kv.Key);
            }
        }

        foreach (var kv in _throttled.ToList())
        {
            if (!FrozenStateJournal.MatchesLiveProcess(runningByPid, kv.Key, kv.Value.Name, kv.Value.StartTimeUtcTicks))
            {
                _throttled.Remove(kv.Key);
            }
        }

        foreach (var kv in _trimmedBaselines.ToList())
        {
            if (!runningByPid.TryGetValue(kv.Key, out var live) || live.StartTimeUtcTicks != kv.Value.StartTimeUtcTicks)
            {
                _trimmedBaselines.Remove(kv.Key);
            }
        }

        if (_boostedGame is { } g && !FrozenStateJournal.MatchesLiveProcess(runningByPid, g.Pid, g.Name, g.StartTimeUtcTicks))
        {
            _boostedGame = null;
        }
    }

    private void SuspendProcesses(
        IReadOnlyList<ProcessSnapshot> candidates,
        IReadOnlySet<string> gameNames,
        IReadOnlySet<string> whitelist)
    {
        var count = 0;
        double batchFreed = 0;
        foreach (var proc in candidates)
        {
            if (ProtectedProcesses.IsProtected(proc.Pid, proc.Name, _processControl.CurrentProcessId, gameNames, whitelist))
            {
                continue;
            }

            if (_config.EnableIoAndPageThrottle)
            {
                _ = _processControl.SetIoAndPagePriority(proc.Pid, veryLow: true);
            }

            if (!_processControl.SuspendProcess(proc.Pid))
            {
                continue;
            }

            var trimmedBytes = _config.TrimMemoryOnFreeze ? _processControl.TrimWorkingSet(proc.Pid) : 0;
            var freedMb = ToMb(trimmedBytes);
            batchFreed += freedMb;
            _trimmedBaselines.Remove(proc.Pid);
            _frozen[proc.Pid] = new FrozenEntry(proc.Pid, proc.Name, proc.StartTimeUtcTicks, ToMb(proc.WorkingSetBytes), freedMb);
            count++;
        }

        if (count > 0)
        {
            AddEvent($"Frozen {count} process(es) ({batchFreed:0.#} MB trimmed)");
        }
    }

    private void ApplySoftThrottle(
        IReadOnlyList<ProcessSnapshot> candidates,
        IReadOnlySet<string> gameNames,
        IReadOnlySet<string> whitelist)
    {
        var count = 0;
        double batchFreed = 0;
        foreach (var proc in candidates)
        {
            if (ProtectedProcesses.IsProtected(proc.Pid, proc.Name, _processControl.CurrentProcessId, gameNames, whitelist))
            {
                continue;
            }

            var origPriority = _processControl.TryGetPriorityClass(proc.Pid) ?? WinProcessControl.PriorityNormal;
            var ecoSet = _processControl.SetEcoQoS(proc.Pid, true);
            var prioSet = _processControl.SetPriorityClass(proc.Pid, WinProcessControl.PriorityBelowNormal);
            if (_config.EnableIoAndPageThrottle)
            {
                _ = _processControl.SetIoAndPagePriority(proc.Pid, veryLow: true);
            }
            if (!ecoSet && !prioSet)
            {
                continue;
            }

            var trimmed = _config.TrimMemoryOnFreeze ? _processControl.TrimWorkingSet(proc.Pid) : 0;
            var freedMb = ToMb(trimmed);
            batchFreed += freedMb;
            _trimmedBaselines.Remove(proc.Pid);
            _throttled[proc.Pid] = new ThrottledEntry(proc.Pid, proc.Name, proc.StartTimeUtcTicks, origPriority, ToMb(proc.WorkingSetBytes), freedMb);
            count++;
        }

        if (count > 0)
        {
            AddEvent($"Applied EcoQoS + Low I/O to {count} process(es) ({batchFreed:0.#} MB trimmed)");
        }
    }

    private void ApplyGameBoostAndPowerPlan(
        bool shouldBoost,
        ProcessSnapshot? detectedGame,
        IReadOnlyDictionary<int, ProcessSnapshot> runningByPid)
    {
        if (shouldBoost && _config.BoostGamePriority && detectedGame is not null)
        {
            var desiredPriority = _config.UseHighPriorityClass
                ? WinProcessControl.PriorityHigh
                : WinProcessControl.PriorityAboveNormal;

            if (_boostedGame is not null && _boostedGame.Pid != detectedGame.Pid)
            {
                RestoreBoostedGame(runningByPid);
            }

            if (_boostedGame is null)
            {
                var orig = _processControl.TryGetPriorityClass(detectedGame.Pid) ?? WinProcessControl.PriorityNormal;
                if (orig != desiredPriority && _processControl.SetPriorityClass(detectedGame.Pid, desiredPriority))
                {
                    _boostedGame = new BoostedGameEntry(detectedGame.Pid, detectedGame.Name, detectedGame.StartTimeUtcTicks, orig);
                    AddEvent($"Boosted {detectedGame.Name} CPU priority");
                }
            }
        }
        else if (_boostedGame is not null)
        {
            RestoreBoostedGame(runningByPid);
        }

        if (shouldBoost && _config.SwitchHighPerfPowerPlan)
        {
            if (!_previousPowerScheme.HasValue)
            {
                var current = _processControl.GetActivePowerScheme();
                var highPerf = _processControl.FindHighPerformanceScheme();
                if (current.HasValue && highPerf.HasValue && current.Value != highPerf.Value
                    && _processControl.SetActivePowerScheme(highPerf.Value))
                {
                    _previousPowerScheme = current.Value;
                    AddEvent("Switched Windows power plan to High/Ultimate Performance");
                }
            }
        }
        else if (_previousPowerScheme.HasValue)
        {
            RestorePowerPlan();
        }
    }

    private void SetTimerBoost(bool enable)
    {
        if (enable && !_timerBoostActive)
        {
            if (_processControl.SetTimerResolution1Ms(true))
            {
                _timerBoostActive = true;
                AddEvent("Enabled 1ms Windows timer resolution for game");
            }
        }
        else if (!enable && _timerBoostActive)
        {
            _ = _processControl.SetTimerResolution1Ms(false);
            _timerBoostActive = false;
        }
    }

    private void ResumeEntries(IReadOnlyList<FrozenEntry> entries, IReadOnlyDictionary<int, ProcessSnapshot> runningByPid)
    {
        var count = 0;
        foreach (var entry in entries)
        {
            if (FrozenStateJournal.MatchesLiveProcess(runningByPid, entry.Pid, entry.Name, entry.StartTimeUtcTicks))
            {
                _ = _processControl.SetIoAndPagePriority(entry.Pid, veryLow: false);
                if (_processControl.ResumeProcess(entry.Pid))
                {
                    count++;
                }
            }
            _frozen.Remove(entry.Pid);
        }

        if (count > 0)
        {
            AddEvent($"Resumed {count} frozen process(es)");
        }
    }

    private void RestoreThrottled(IReadOnlyList<ThrottledEntry> entries, IReadOnlyDictionary<int, ProcessSnapshot> runningByPid)
    {
        var count = 0;
        foreach (var entry in entries)
        {
            if (FrozenStateJournal.MatchesLiveProcess(runningByPid, entry.Pid, entry.Name, entry.StartTimeUtcTicks))
            {
                _ = _processControl.SetEcoQoS(entry.Pid, false);
                _ = _processControl.SetIoAndPagePriority(entry.Pid, veryLow: false);
                var orig = entry.OriginalPriorityClass > 0 ? entry.OriginalPriorityClass : WinProcessControl.PriorityNormal;
                if (_processControl.SetPriorityClass(entry.Pid, orig))
                {
                    count++;
                }
            }
            _throttled.Remove(entry.Pid);
        }

        if (count > 0)
        {
            AddEvent($"Restored {count} EcoQoS process(es)");
        }
    }

    private void RestoreBoostedGame(IReadOnlyDictionary<int, ProcessSnapshot> runningByPid)
    {
        if (_boostedGame is not { } g)
        {
            return;
        }

        if (FrozenStateJournal.MatchesLiveProcess(runningByPid, g.Pid, g.Name, g.StartTimeUtcTicks))
        {
            var orig = g.OriginalPriorityClass > 0 ? g.OriginalPriorityClass : WinProcessControl.PriorityNormal;
            if (_processControl.SetPriorityClass(g.Pid, orig))
            {
                AddEvent($"Restored {g.Name} priority");
            }
        }

        _boostedGame = null;
    }

    private void RestorePowerPlan()
    {
        if (!_previousPowerScheme.HasValue)
        {
            return;
        }

        if (_processControl.SetActivePowerScheme(_previousPowerScheme.Value))
        {
            AddEvent("Restored previous Windows power plan");
        }
        _previousPowerScheme = null;
    }

    private void SaveJournal()
    {
        _journal.Save(new JournalState(
            _frozen.Values.ToList(),
            _throttled.Values.ToList(),
            _boostedGame,
            _previousPowerScheme?.ToString("D")));
    }

    private FreezeStatusSnapshot BuildSnapshot(
        EngineMode mode,
        string? activeGameName,
        int? activeGamePid,
        bool isGameForeground,
        bool isGameBoosted,
        bool isHighPerfPowerActive,
        bool isTimerBoostActive,
        IReadOnlyList<FrozenEntry> frozen,
        IReadOnlyList<ThrottledEntry> throttled,
        IReadOnlyList<ProcessSnapshot> running,
        IReadOnlyDictionary<int, ProcessSnapshot> runningByPid,
        double elapsedSec)
    {
        // Calculate real, non-inflating live savings per unique PID (Baseline - CurrentLiveWorkingSet).
        // Nothing is ever added repeatedly across Alt+Tab cycles or repeated RAM Clean clicks.
        double liveSaved = 0;
        var countedPids = new HashSet<int>();
        foreach (var f in frozen)
        {
            if (runningByPid.TryGetValue(f.Pid, out var live) && countedPids.Add(f.Pid))
            {
                liveSaved += Math.Max(0, f.WorkingSetBeforeMb - ToMb(live.WorkingSetBytes));
            }
        }
        foreach (var t in throttled)
        {
            if (runningByPid.TryGetValue(t.Pid, out var live) && countedPids.Add(t.Pid))
            {
                liveSaved += Math.Max(0, t.WorkingSetBeforeMb - ToMb(live.WorkingSetBytes));
            }
        }
        foreach (var kv in _trimmedBaselines.ToList())
        {
            var entry = kv.Value;
            if (!runningByPid.TryGetValue(entry.Pid, out var live)
                || live.StartTimeUtcTicks != entry.StartTimeUtcTicks
                || !countedPids.Add(entry.Pid))
            {
                if (!countedPids.Contains(entry.Pid))
                {
                    _trimmedBaselines.Remove(entry.Pid);
                }
                continue;
            }

            var delta = entry.BaselineWorkingSetMb - ToMb(live.WorkingSetBytes);
            if (delta <= 0.1)
            {
                _trimmedBaselines.Remove(entry.Pid);
            }
            else
            {
                liveSaved += delta;
            }
        }

        var mem = _processControl.GetSystemMemory();
        var cpuPct = _processControl.SampleSystemCpuPercent();
        var selfWs = runningByPid.TryGetValue(_processControl.CurrentProcessId, out var selfProc)
            ? ToMb(selfProc.WorkingSetBytes)
            : 0;

        var telemetry = new SystemTelemetrySnapshot(mem.TotalRamGb, mem.AvailableRamGb, mem.UsedRamPercent, cpuPct, selfWs);
        var topApps = BuildTopResourceApps(running, elapsedSec, frozen, throttled);
        var liveRounded = Math.Round(liveSaved, 1);
        var closedRounded = Math.Round(_closedSessionMb, 1);
        var totalFreedNow = Math.Round(liveRounded + closedRounded, 1);

        return new FreezeStatusSnapshot(
            mode,
            activeGameName,
            activeGamePid,
            isGameForeground,
            isGameBoosted,
            isHighPerfPowerActive,
            isTimerBoostActive,
            frozen.OrderByDescending(f => f.WorkingSetBeforeMb).ToList(),
            throttled.OrderByDescending(t => t.WorkingSetBeforeMb).ToList(),
            liveRounded,
            totalFreedNow,
            Math.Round(frozen.Sum(f => f.WorkingSetBeforeMb), 1),
            telemetry,
            topApps,
            _events.AsReadOnly(),
            closedRounded);
    }

    private void RecordTrimBaseline(ProcessSnapshot proc, long reclaimedBytes)
    {
        if (reclaimedBytes <= 0)
        {
            return;
        }

        var beforeMb = ToMb(proc.WorkingSetBytes);
        if (_trimmedBaselines.TryGetValue(proc.Pid, out var existing)
            && existing.StartTimeUtcTicks == proc.StartTimeUtcTicks)
        {
            // Keep the baseline capped to actual observed process footprint — never accumulate prior trims.
            if (beforeMb > existing.BaselineWorkingSetMb)
            {
                _trimmedBaselines[proc.Pid] = existing with { BaselineWorkingSetMb = beforeMb };
            }
            return;
        }

        _trimmedBaselines[proc.Pid] = new TrimmedBaselineEntry(proc.Pid, proc.StartTimeUtcTicks, beforeMb);
    }

    private bool TryRecordClosedProcess(ProcessSnapshot proc)
    {
        _trimmedBaselines.Remove(proc.Pid);
        if (_closedUniquePids.Add((proc.Pid, proc.StartTimeUtcTicks)))
        {
            _closedSessionMb = Math.Round(_closedSessionMb + ToMb(proc.WorkingSetBytes), 1);
            return true;
        }
        return false;
    }

    public bool RecordExternalProcessTerminated(int pid, string name, long startTicks, long workingSetBytes)
    {
        lock (_sync)
        {
            _trimmedBaselines.Remove(pid);
            _frozen.Remove(pid);
            _throttled.Remove(pid);
            var added = _closedUniquePids.Add((pid, startTicks));
            if (added)
            {
                _closedSessionMb = Math.Round(_closedSessionMb + ToMb(workingSetBytes), 1);
            }
            AddEvent($"Security Shield terminated suspicious process: {name} (PID {pid})");
            return added;
        }
    }

    private IReadOnlyList<GroupedAppMetric> BuildTopResourceApps(
        IReadOnlyList<ProcessSnapshot> running,
        double elapsedSec,
        IReadOnlyList<FrozenEntry> frozen,
        IReadOnlyList<ThrottledEntry> throttled)
    {
        var procCount = Math.Max(1, Environment.ProcessorCount);
        var perPidCpu = new Dictionary<int, double>(running.Count);
        foreach (var p in running)
        {
            double pct = 0;
            if (elapsedSec > 0 && p.TotalCpuTicks > 0 && _prevProcCpuTicks.TryGetValue(p.Pid, out var prev))
            {
                var deltaSec = (p.TotalCpuTicks - prev) / 10_000_000.0;
                if (deltaSec > 0)
                {
                    pct = Math.Clamp(deltaSec / (elapsedSec * procCount) * 100.0, 0, 100);
                }
            }
            if (p.TotalCpuTicks > 0)
            {
                _prevProcCpuTicks[p.Pid] = p.TotalCpuTicks;
            }
            perPidCpu[p.Pid] = pct;
        }

        // Remove exited PIDs from CPU history cache cleanly.
        if (_prevProcCpuTicks.Count > running.Count + 64)
        {
            var activeSet = running.Select(r => r.Pid).ToHashSet();
            foreach (var stalePid in _prevProcCpuTicks.Keys.Where(k => !activeSet.Contains(k)).ToList())
            {
                _prevProcCpuTicks.Remove(stalePid);
            }
        }

        var frozenSet = frozen.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var throttledSet = throttled.Select(t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var gameNames = _config.GetNormalizedGameNames();
        var whitelist = _config.GetNormalizedWhitelist();
        var hidden = _config.GetNormalizedHiddenRadar();
        var isRu = _config.Language.Equals("ru", StringComparison.OrdinalIgnoreCase)
            || (_config.Language == "auto" && System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru");

        var list = new List<GroupedAppMetric>();
        foreach (var grp in running.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
        {
            var name = grp.Key;
            if (hidden.Contains(name))
            {
                continue;
            }

            var instances = grp.ToList();
            var ramMb = Math.Round(instances.Sum(i => i.WorkingSetBytes) / (1024.0 * 1024.0), 1);
            var cpuPct = Math.Round(instances.Sum(i => perPidCpu.GetValueOrDefault(i.Pid)), 1);
            var bloat = PresetCatalog.FindBloatInfo(name);

            if (bloat is null && ramMb < 35.0 && cpuPct < 0.5 && !frozenSet.Contains(name) && !throttledSet.Contains(name))
            {
                continue;
            }

            var isProtected = ProtectedProcesses.IsProtected(instances[0].Pid, name, _processControl.CurrentProcessId, gameNames, whitelist);
            var state = gameNames.Contains(name)
                ? AppControlState.ActiveGame
                : (frozenSet.Contains(name)
                    ? AppControlState.Frozen
                    : (throttledSet.Contains(name)
                        ? AppControlState.SoftEcoQoS
                        : (isProtected ? AppControlState.Protected : AppControlState.Normal)));

            var isHeavy = ramMb >= HeavyAppThresholdMb || cpuPct >= HeavyAppCpuThresholdPct;
            var hint = bloat is not null
                ? (isRu ? bloat.DescriptionRu : bloat.DescriptionEn)
                : (state == AppControlState.Protected
                    ? (isRu ? "Защищённый / системный процесс" : "Protected / OS process")
                    : (isHeavy
                        ? (isRu ? "Потребляет много ресурсов" : "High resource consumer")
                        : (isRu ? "Фоновое приложение" : "Background app")));

            list.Add(new GroupedAppMetric(
                name,
                instances.Count,
                ramMb,
                cpuPct,
                state,
                bloat is not null,
                bloat?.SafeToCloseAutomatically == true && !isProtected,
                isHeavy,
                hint));
        }

        return list
            .OrderByDescending(a => a.IsBloat && a.SafeToAutoClose)
            .ThenByDescending(a => a.IsHeavy)
            .ThenByDescending(a => a.TotalRamMb)
            .Take(25)
            .ToList();
    }

    private static double ToMb(long bytes) => Math.Round(bytes / (1024.0 * 1024.0), 1);

    private void AddEvent(string message)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {message}";
        _events.Insert(0, line);
        if (_events.Count > MaxLogEntries)
        {
            _events.RemoveRange(MaxLogEntries, _events.Count - MaxLogEntries);
        }
    }
}
