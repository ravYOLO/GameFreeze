namespace GameFreeze.Core.Models;

public sealed class FreezeConfig
{
    public const int CurrentSchemaVersion = 4;

    public int ConfigSchemaVersion { get; set; } = 0;
    public bool AutoFreezeEnabled { get; set; } = true;
    public bool ResumeOnAltTab { get; set; } = true;
    public bool TrimMemoryOnFreeze { get; set; } = true;
    public bool BoostGamePriority { get; set; } = true;
    public bool UseHighPriorityClass { get; set; } = false;
    public bool EnableSoftThrottle { get; set; } = true;
    public bool EnableIoAndPageThrottle { get; set; } = true;
    public bool EnableTimerResolutionBoost { get; set; } = true;
    public bool SwitchHighPerfPowerPlan { get; set; } = true;
    public bool AutoSecurityMonitorEnabled { get; set; } = true;
    public bool StartMinimizedToTray { get; set; } = false;
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool StartWithWindows { get; set; } = false;
    public string Language { get; set; } = "auto";
    public int PollIntervalMs { get; set; } = 1200;

    public List<string> EnabledPresetIds { get; set; } =
        PresetCatalog.BackgroundPresets
            .Where(p => p.EnabledByDefault)
            .Select(p => p.Id)
            .ToList();

    public List<string> GameProcesses { get; set; } = [.. PresetCatalog.DefaultGameProcesses];
    public List<string> CustomFreezeProcesses { get; set; } = [];
    public List<string> CustomSoftThrottleProcesses { get; set; } = [];
    public List<string> WhitelistProcesses { get; set; } = [];
    public List<string> HiddenFromRadarProcesses { get; set; } = [];
    public List<string> TrustedSecurityPaths { get; set; } = [];

    public static FreezeConfig CreateDefault() => new() { ConfigSchemaVersion = CurrentSchemaVersion };

    public HashSet<string> GetEffectiveTargetNames()
    {
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var enabled = new HashSet<string>(EnabledPresetIds, StringComparer.OrdinalIgnoreCase);

        foreach (var group in PresetCatalog.BackgroundPresets.Where(g => !g.IsSoftThrottleGroup))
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

    public HashSet<string> GetEffectiveSoftThrottleNames()
    {
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!EnableSoftThrottle)
        {
            return targets;
        }

        var enabled = new HashSet<string>(EnabledPresetIds, StringComparer.OrdinalIgnoreCase);
        foreach (var group in PresetCatalog.BackgroundPresets.Where(g => g.IsSoftThrottleGroup))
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

        foreach (var custom in CustomSoftThrottleProcesses)
        {
            AddNormalized(targets, custom);
        }

        return targets;
    }

    public HashSet<string> GetNormalizedGameNames() => BuildNormalizedSet(GameProcesses);
    public HashSet<string> GetNormalizedWhitelist() => BuildNormalizedSet(WhitelistProcesses);
    public HashSet<string> GetNormalizedHiddenRadar() => BuildNormalizedSet(HiddenFromRadarProcesses);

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
