namespace GameFreeze.Core.Models;

public sealed class FreezeConfig
{
    public bool AutoFreezeEnabled { get; set; } = true;
    public bool ResumeOnAltTab { get; set; } = true;
    public bool TrimMemoryOnFreeze { get; set; } = true;
    public bool StartMinimizedToTray { get; set; } = false;
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool StartWithWindows { get; set; } = false;
    public string Language { get; set; } = "auto";
    public int PollIntervalMs { get; set; } = 1500;

    public List<string> EnabledPresetIds { get; set; } =
        PresetCatalog.BackgroundPresets
            .Where(p => p.EnabledByDefault)
            .Select(p => p.Id)
            .ToList();

    public List<string> GameProcesses { get; set; } = [.. PresetCatalog.DefaultGameProcesses];
    public List<string> CustomFreezeProcesses { get; set; } = [];
    public List<string> WhitelistProcesses { get; set; } = [];

    public static FreezeConfig CreateDefault() => new();

    public HashSet<string> GetEffectiveTargetNames()
    {
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var enabled = new HashSet<string>(EnabledPresetIds, StringComparer.OrdinalIgnoreCase);

        foreach (var group in PresetCatalog.BackgroundPresets)
        {
            if (!enabled.Contains(group.Id))
            {
                continue;
            }

            foreach (var proc in group.Processes)
            {
                AddNormalized(targets, proc);
            }
        }

        foreach (var custom in CustomFreezeProcesses)
        {
            AddNormalized(targets, custom);
        }

        return targets;
    }

    public HashSet<string> GetNormalizedGameNames() => BuildNormalizedSet(GameProcesses);
    public HashSet<string> GetNormalizedWhitelist() => BuildNormalizedSet(WhitelistProcesses);

    private static HashSet<string> BuildNormalizedSet(IEnumerable<string> items)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            AddNormalized(set, item);
        }

        return set;
    }

    private static void AddNormalized(HashSet<string> set, string raw)
    {
        var norm = PresetCatalog.NormalizeProcessName(raw);
        if (norm.Length > 0)
        {
            set.Add(norm);
        }
    }
}
