using GameFreeze.Core.Models;
using GameFreeze.Core.Native;

namespace GameFreeze.Core.Services;

public sealed class GameFreezeEngine
{
    private const int MaxLogEntries = 80;
    private readonly object _sync = new();
    private readonly IProcessControl _processControl;
    private readonly FrozenStateJournal _journal;
    private readonly Dictionary<int, FrozenEntry> _frozen = new();
    private readonly List<string> _events = [];

    private FreezeConfig _config;
    private bool _manualFreezeOverride;
    private EngineMode _mode = EngineMode.Idle;
    private string? _activeGameName;
    private int? _activeGamePid;
    private bool _isGameForeground;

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
                ? "Manual freeze enabled via toggle/hotkey"
                : "Manual freeze disabled — resuming processes");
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

            var mode = _manualFreezeOverride || persisted.Count > 0
                ? EngineMode.Freezing
                : (!_config.AutoFreezeEnabled ? EngineMode.Disabled : (detectedGame is null ? EngineMode.Idle : (_config.ResumeOnAltTab && !isForeground ? EngineMode.PausedOnAltTab : EngineMode.Freezing)));

            var activeEntries = _frozen.Count > 0 ? _frozen.Values.ToList() : persisted.ToList();
            return new FreezeStatusSnapshot(
                mode,
                detectedGame?.Name,
                detectedGame?.Pid,
                isForeground,
                activeEntries,
                Math.Round(activeEntries.Sum(e => e.FreedMb), 1),
                Math.Round(activeEntries.Sum(e => e.WorkingSetBeforeMb), 1),
                _events.AsReadOnly());
        }
    }

    public FreezeStatusSnapshot ResumeAll(string reason = "Resumed all")
    {
        lock (_sync)
        {
            _manualFreezeOverride = false;
            ResumeEntries(_frozen.Values.ToList());
            _mode = _config.AutoFreezeEnabled ? EngineMode.Idle : EngineMode.Disabled;
            AddEvent(reason);
            return BuildSnapshot();
        }
    }

    private FreezeStatusSnapshot TickInternal()
    {
        var running = _processControl.GetRunningProcesses();
        var foregroundPid = _processControl.GetForegroundProcessId();
        var gameNames = _config.GetNormalizedGameNames();
        var targetNames = _config.GetEffectiveTargetNames();
        var whitelist = _config.GetNormalizedWhitelist();

        var (detectedGame, isForeground) = DetectActiveGame(running, gameNames, foregroundPid);
        _activeGameName = detectedGame?.Name;
        _activeGamePid = detectedGame?.Pid;
        _isGameForeground = isForeground;

        bool shouldFreeze;
        if (_manualFreezeOverride)
        {
            shouldFreeze = true;
            _mode = EngineMode.ManualFreeze;
        }
        else if (!_config.AutoFreezeEnabled)
        {
            shouldFreeze = false;
            _mode = EngineMode.Disabled;
        }
        else if (detectedGame is null)
        {
            shouldFreeze = false;
            _mode = EngineMode.Idle;
        }
        else if (_config.ResumeOnAltTab && !isForeground)
        {
            shouldFreeze = false;
            _mode = EngineMode.PausedOnAltTab;
        }
        else
        {
            shouldFreeze = true;
            _mode = EngineMode.Freezing;
        }

        // Remove entries whose PID exited or was replaced by another process before planning.
        PruneExitedOrReplaced(running);

        var plan = ProcessPlanner.BuildPlan(
            shouldFreeze,
            running,
            _frozen,
            targetNames,
            gameNames,
            whitelist,
            _processControl.CurrentProcessId,
            foregroundPid);

        if (plan.ToResume.Count > 0)
        {
            ResumeEntries(plan.ToResume);
        }

        if (plan.ToSuspend.Count > 0)
        {
            SuspendProcesses(plan.ToSuspend, gameNames, whitelist);
        }

        return BuildSnapshot();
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

        // Pick the heaviest matching game instance if not focused right now.
        var primary = matchingGames.OrderByDescending(g => g.WorkingSetBytes).First();
        return (primary, false);
    }

    private void PruneExitedOrReplaced(IReadOnlyList<ProcessSnapshot> running)
    {
        if (_frozen.Count == 0)
        {
            return;
        }

        var byPid = running.ToDictionary(p => p.Pid);
        var stalePids = new List<int>();
        foreach (var kv in _frozen)
        {
            if (!byPid.TryGetValue(kv.Key, out var live)
                || !string.Equals(live.Name, kv.Value.Name, StringComparison.OrdinalIgnoreCase)
                || (kv.Value.StartTimeUtcTicks != 0 && live.StartTimeUtcTicks != kv.Value.StartTimeUtcTicks))
            {
                stalePids.Add(kv.Key);
            }
        }

        if (stalePids.Count > 0)
        {
            foreach (var pid in stalePids)
            {
                _frozen.Remove(pid);
            }
            _journal.Save(_frozen.Values);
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

            long trimmedBytes = _config.TrimMemoryOnFreeze ? _processControl.TrimWorkingSet(proc.Pid) : 0;
            var beforeMb = Math.Round(proc.WorkingSetBytes / (1024.0 * 1024.0), 1);
            var freedMb = Math.Round(trimmedBytes / (1024.0 * 1024.0), 1);

            _frozen[proc.Pid] = new FrozenEntry(proc.Pid, proc.Name, proc.StartTimeUtcTicks, beforeMb, freedMb);
            count++;
        }

        if (count > 0)
        {
            _journal.Save(_frozen.Values);
            AddEvent($"Frozen {count} process(es)");
        }
    }

    private void ResumeEntries(IReadOnlyList<FrozenEntry> entries)
    {
        var count = 0;
        var running = _processControl.GetRunningProcesses().ToDictionary(p => p.Pid);

        foreach (var entry in entries)
        {
            if (running.TryGetValue(entry.Pid, out var live)
                && string.Equals(live.Name, entry.Name, StringComparison.OrdinalIgnoreCase)
                && (entry.StartTimeUtcTicks == 0 || live.StartTimeUtcTicks == entry.StartTimeUtcTicks))
            {
                if (_processControl.ResumeProcess(entry.Pid))
                {
                    count++;
                }
            }

            _frozen.Remove(entry.Pid);
        }

        _journal.Save(_frozen.Values);
        if (count > 0)
        {
            AddEvent($"Resumed {count} process(es)");
        }
    }

    private FreezeStatusSnapshot BuildSnapshot()
    {
        var entries = _frozen.Values.OrderByDescending(e => e.WorkingSetBeforeMb).ToList();
        var totalFreed = Math.Round(entries.Sum(e => e.FreedMb), 1);
        var totalWs = Math.Round(entries.Sum(e => e.WorkingSetBeforeMb), 1);
        return new FreezeStatusSnapshot(
            _mode,
            _activeGameName,
            _activeGamePid,
            _isGameForeground,
            entries,
            totalFreed,
            totalWs,
            _events.AsReadOnly());
    }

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
