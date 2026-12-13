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
            return JsonSerializer.Deserialize<FreezeConfig>(json, JsonOpts) ?? FreezeConfig.CreateDefault();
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
}
