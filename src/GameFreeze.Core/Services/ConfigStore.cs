using System.Text.Json;
using GameFreeze.Core.Models;

namespace GameFreeze.Core.Services;

public sealed class ConfigStore
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private readonly string _configPath;

    public ConfigStore(string? customPath = null)
    {
        _configPath = customPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GameFreeze",
            "config.json");
    }

    public string ConfigPath => _configPath;

    public FreezeConfig Load()
    {
        try
        {
            if (!File.Exists(_configPath))
            {
                var def = FreezeConfig.CreateDefault();
                Save(def);
                return def;
            }

            var json = File.ReadAllText(_configPath);
            var cfg = JsonSerializer.Deserialize<FreezeConfig>(json, JsonOpts) ?? FreezeConfig.CreateDefault();
            if (MigrateIfNeeded(cfg))
            {
                Save(cfg);
            }
            return cfg;
        }
        catch
        {
            return FreezeConfig.CreateDefault();
        }
    }

    public void Save(FreezeConfig config)
    {
        var dir = Path.GetDirectoryName(_configPath)!;
        Directory.CreateDirectory(dir);
        var tmp = _configPath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(config, JsonOpts));
        File.Move(tmp, _configPath, overwrite: true);
    }

    private static bool MigrateIfNeeded(FreezeConfig cfg)
    {
        if (cfg.ConfigSchemaVersion >= FreezeConfig.CurrentSchemaVersion)
        {
            return false;
        }

        var existingGames = new HashSet<string>(
            cfg.GameProcesses.Select(PresetCatalog.NormalizeProcessName),
            StringComparer.OrdinalIgnoreCase);
        foreach (var game in PresetCatalog.DefaultGameProcesses)
        {
            var norm = PresetCatalog.NormalizeProcessName(game);
            if (norm.Length > 0 && existingGames.Add(norm))
            {
                cfg.GameProcesses.Add(game);
            }
        }

        var enabledPresets = new HashSet<string>(cfg.EnabledPresetIds, StringComparer.OrdinalIgnoreCase);
        foreach (var preset in PresetCatalog.BackgroundPresets.Where(p => p.EnabledByDefault))
        {
            if (enabledPresets.Add(preset.Id))
            {
                cfg.EnabledPresetIds.Add(preset.Id);
            }
        }

        cfg.CustomSoftThrottleProcesses ??= [];
        cfg.HiddenFromRadarProcesses ??= [];
        cfg.TrustedSecurityPaths ??= [];
        if (cfg.ConfigSchemaVersion < 4)
        {
            cfg.AutoSecurityMonitorEnabled = true;
        }
        cfg.ConfigSchemaVersion = FreezeConfig.CurrentSchemaVersion;
        return true;
    }
}
