using GameFreeze.Core.Models;
using GameFreeze.Core.Native;

namespace GameFreeze.Core.Services;

public sealed class GameFreezeEngine
{
    private const int MaxLogEntries = 100;
    private readonly object _sync = new();
    private readonly IProcessControl _processControl;
    private readonly FrozenStateJournal _journal;
    private readonly Dictionary<int, FrozenEntry> _frozen = new();
    private readonly Dictionary<int, ThrottledEntry> _throttled = new();
    private readonly List<string> _events = [];

    private FreezeConfig _config;
    private bool _manualFreezeOverride;
    private EngineMode _mode = EngineMode.Idle;
    private string? _activeGameName;
    private int? _activeGamePid;
    private bool _isGameForeground;
    private BoostedGameEntry? _boostedGame;
    private Guid? _previousPowerScheme;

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
                ? "Manual boost enabled (hotkey/button)"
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
                activeFrozen,
                activeThrottled);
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
            return BuildSnapshotFromState();
        }
    }

    public FreezeStatusSnapshot ResumeAll(string reason = "Restored all processes")
    {
        lock (_sync)
        {
            _manualFreezeOverride = false;
            var running = _processControl.GetRunningProcesses().ToDictionary(p => p.Pid);
            ResumeEntries(_frozen.Values.ToList(), running);
            RestoreThrottled(_throttled.Values.ToList(), running);
            RestoreBoostedGame(running);
            RestorePowerPlan();
            SaveJournal();

            _mode = _config.AutoFreezeEnabled ? EngineMode.Idle : EngineMode.Disabled;
            AddEvent(reason);
            return BuildSnapshotFromState();
        }
    }

    private FreezeStatusSnapshot TickInternal()
    {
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

        ApplyGameBoostAndPowerPlan(shouldBoost, detectedGame, runningByPid);
        SaveJournal();
        return BuildSnapshotFromState();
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
        foreach (var proc in candidates)
        {
            if (ProtectedProcesses.IsProtected(proc.Pid, proc.Name, _processControl.CurrentProcessId, gameNames, whitelist))
            {
                continue;
            }

            if (!_processControl.SuspendProcess(proc.Pid))
            {
                continue;
            }

            var trimmedBytes = _config.TrimMemoryOnFreeze ? _processControl.TrimWorkingSet(proc.Pid) : 0;
            _frozen[proc.Pid] = new FrozenEntry(
                proc.Pid,
                proc.Name,
                proc.StartTimeUtcTicks,
                ToMb(proc.WorkingSetBytes),
                ToMb(trimmedBytes));
            count++;
        }

        if (count > 0)
        {
            AddEvent($"Frozen {count} background process(es)");
        }
    }

    private void ApplySoftThrottle(
        IReadOnlyList<ProcessSnapshot> candidates,
        IReadOnlySet<string> gameNames,
        IReadOnlySet<string> whitelist)
    {
        var count = 0;
        foreach (var proc in candidates)
        {
            if (ProtectedProcesses.IsProtected(proc.Pid, proc.Name, _processControl.CurrentProcessId, gameNames, whitelist))
            {
                continue;
            }

            var origPriority = _processControl.TryGetPriorityClass(proc.Pid) ?? WinProcessControl.PriorityNormal;
            var ecoSet = _processControl.SetEcoQoS(proc.Pid, true);
            var prioSet = _processControl.SetPriorityClass(proc.Pid, WinProcessControl.PriorityBelowNormal);
            if (!ecoSet && !prioSet)
            {
                continue;
            }

            var trimmed = _config.TrimMemoryOnFreeze ? _processControl.TrimWorkingSet(proc.Pid) : 0;
            _throttled[proc.Pid] = new ThrottledEntry(
                proc.Pid,
                proc.Name,
                proc.StartTimeUtcTicks,
                origPriority,
                ToMb(proc.WorkingSetBytes),
                ToMb(trimmed));
            count++;
        }

        if (count > 0)
        {
            AddEvent($"Applied EcoQoS + BelowNormal to {count} process(es)");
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

    private void ResumeEntries(IReadOnlyList<FrozenEntry> entries, IReadOnlyDictionary<int, ProcessSnapshot> runningByPid)
    {
        var count = 0;
        foreach (var entry in entries)
        {
            if (FrozenStateJournal.MatchesLiveProcess(runningByPid, entry.Pid, entry.Name, entry.StartTimeUtcTicks)
                && _processControl.ResumeProcess(entry.Pid))
            {
                count++;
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
            AddEvent($"Restored {count} EcoQoS-throttled process(es)");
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

    private FreezeStatusSnapshot BuildSnapshotFromState()
    {
        return BuildSnapshot(
            _mode,
            _activeGameName,
            _activeGamePid,
            _isGameForeground,
            _boostedGame is not null,
            _previousPowerScheme.HasValue,
            _frozen.Values.ToList(),
            _throttled.Values.ToList());
    }

    private FreezeStatusSnapshot BuildSnapshot(
        EngineMode mode,
        string? activeGameName,
        int? activeGamePid,
        bool isGameForeground,
        bool isGameBoosted,
        bool isHighPerfPowerActive,
        IReadOnlyList<FrozenEntry> frozen,
        IReadOnlyList<ThrottledEntry> throttled)
    {
        var sortedFrozen = frozen.OrderByDescending(f => f.WorkingSetBeforeMb).ToList();
        var sortedThrottled = throttled.OrderByDescending(t => t.WorkingSetBeforeMb).ToList();
        var totalFreed = Math.Round(sortedFrozen.Sum(f => f.FreedMb) + sortedThrottled.Sum(t => t.FreedMb), 1);
        var totalWs = Math.Round(sortedFrozen.Sum(f => f.WorkingSetBeforeMb), 1);

        return new FreezeStatusSnapshot(
            mode,
            activeGameName,
            activeGamePid,
            isGameForeground,
            isGameBoosted,
            isHighPerfPowerActive,
            sortedFrozen,
            sortedThrottled,
            totalFreed,
            totalWs,
            _events.AsReadOnly());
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
