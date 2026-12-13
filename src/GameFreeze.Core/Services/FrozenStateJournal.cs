using System.Text.Json;
using GameFreeze.Core.Models;
using GameFreeze.Core.Native;

namespace GameFreeze.Core.Services;

public sealed class FrozenStateJournal
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private readonly string _journalPath;

    public FrozenStateJournal(string? customPath = null)
    {
        _journalPath = customPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GameFreeze",
            "frozen-state.json");
    }

    public string JournalPath => _journalPath;

    public JournalState Load()
    {
        try
        {
            if (!File.Exists(_journalPath))
            {
                return EmptyState();
            }

            var json = File.ReadAllText(_journalPath);
            if (json.TrimStart().StartsWith('['))
            {
                var legacy = JsonSerializer.Deserialize<List<FrozenEntry>>(json, JsonOpts) ?? [];
                return new JournalState(legacy, [], null, null);
            }

            return JsonSerializer.Deserialize<JournalState>(json, JsonOpts) ?? EmptyState();
        }
        catch
        {
            return EmptyState();
        }
    }

    public void Save(JournalState state)
    {
        if (state.Frozen.Count == 0
            && state.Throttled.Count == 0
            && state.BoostedGame is null
            && string.IsNullOrWhiteSpace(state.PreviousPowerSchemeGuid))
        {
            Clear();
            return;
        }

        var dir = Path.GetDirectoryName(_journalPath)!;
        Directory.CreateDirectory(dir);
        var tmp = _journalPath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(state, JsonOpts));
        File.Move(tmp, _journalPath, overwrite: true);
    }

    public void Clear()
    {
        try
        {
            if (File.Exists(_journalPath))
            {
                File.Delete(_journalPath);
            }
        }
        catch
        {
            // Best-effort cleanup.
        }
    }

    public int RecoverOrphans(IProcessControl processControl, Action<string>? log = null)
    {
        var state = Load();
        if (state.Frozen.Count == 0
            && state.Throttled.Count == 0
            && state.BoostedGame is null
            && string.IsNullOrWhiteSpace(state.PreviousPowerSchemeGuid))
        {
            return 0;
        }

        var recovered = 0;
        var running = processControl.GetRunningProcesses().ToDictionary(p => p.Pid);

        foreach (var entry in state.Frozen)
        {
            if (MatchesLiveProcess(running, entry.Pid, entry.Name, entry.StartTimeUtcTicks))
            {
                _ = processControl.SetIoAndPagePriority(entry.Pid, false);
                if (processControl.ResumeProcess(entry.Pid))
                {
                    recovered++;
                    log?.Invoke($"Recovered frozen process: {entry.Name} (PID {entry.Pid})");
                }
            }
        }

        foreach (var entry in state.Throttled)
        {
            if (!MatchesLiveProcess(running, entry.Pid, entry.Name, entry.StartTimeUtcTicks))
            {
                continue;
            }

            _ = processControl.SetEcoQoS(entry.Pid, false);
            _ = processControl.SetIoAndPagePriority(entry.Pid, false);
            var origPriority = entry.OriginalPriorityClass > 0 ? entry.OriginalPriorityClass : WinProcessControl.PriorityNormal;
            if (processControl.SetPriorityClass(entry.Pid, origPriority))
            {
                recovered++;
                log?.Invoke($"Restored priority/EcoQoS for: {entry.Name} (PID {entry.Pid})");
            }
        }

        if (state.BoostedGame is { } boosted
            && MatchesLiveProcess(running, boosted.Pid, boosted.Name, boosted.StartTimeUtcTicks))
        {
            var origPriority = boosted.OriginalPriorityClass > 0 ? boosted.OriginalPriorityClass : WinProcessControl.PriorityNormal;
            if (processControl.SetPriorityClass(boosted.Pid, origPriority))
            {
                recovered++;
            }
        }

        if (!string.IsNullOrWhiteSpace(state.PreviousPowerSchemeGuid)
            && Guid.TryParse(state.PreviousPowerSchemeGuid, out var prevGuid))
        {
            _ = processControl.SetActivePowerScheme(prevGuid);
            log?.Invoke("Restored previous Windows power plan");
        }

        Clear();
        return recovered;
    }

    public static bool MatchesLiveProcess(
        IReadOnlyDictionary<int, ProcessSnapshot> running,
        int pid,
        string name,
        long startTimeUtcTicks)
    {
        if (!running.TryGetValue(pid, out var live))
        {
            return false;
        }

        var sameName = string.Equals(live.Name, name, StringComparison.OrdinalIgnoreCase);
        var sameStartTime = startTimeUtcTicks == 0 || live.StartTimeUtcTicks == startTimeUtcTicks;
        return sameName && sameStartTime;
    }

    private static JournalState EmptyState() => new([], [], null, null);
}
