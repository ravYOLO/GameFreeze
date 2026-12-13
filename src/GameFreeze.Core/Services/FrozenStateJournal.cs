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

    public IReadOnlyList<FrozenEntry> Load()
    {
        try
        {
            if (!File.Exists(_journalPath))
            {
                return [];
            }

            var json = File.ReadAllText(_journalPath);
            return JsonSerializer.Deserialize<List<FrozenEntry>>(json, JsonOpts) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public void Save(IEnumerable<FrozenEntry> entries)
    {
        var list = entries.ToList();
        if (list.Count == 0)
        {
            Clear();
            return;
        }

        var dir = Path.GetDirectoryName(_journalPath)!;
        Directory.CreateDirectory(dir);
        var tmp = _journalPath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(list, JsonOpts));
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
        var stale = Load();
        if (stale.Count == 0)
        {
            return 0;
        }

        var resumed = 0;
        var running = processControl.GetRunningProcesses().ToDictionary(p => p.Pid);

        foreach (var entry in stale)
        {
            if (!running.TryGetValue(entry.Pid, out var live))
            {
                continue;
            }

            // Guard against Windows PID reuse: verify process name and exact start timestamp match.
            var sameName = string.Equals(live.Name, entry.Name, StringComparison.OrdinalIgnoreCase);
            var sameStartTime = entry.StartTimeUtcTicks == 0 || live.StartTimeUtcTicks == entry.StartTimeUtcTicks;
            if (!sameName || !sameStartTime)
            {
                continue;
            }

            if (processControl.ResumeProcess(entry.Pid))
            {
                resumed++;
                log?.Invoke($"Recovered frozen process from previous session: {entry.Name} (PID {entry.Pid})");
            }
        }

        Clear();
        return resumed;
    }
}
