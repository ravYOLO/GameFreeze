using GameFreeze.Core.Models;
using GameFreeze.Core.Services;

namespace GameFreeze.Tests;

public class ConfigStoreTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "gf_cfg_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void SaveAndLoadRoundTripPreservesCustomProcessesPresetsAndBoostSettings()
    {
        var path = Path.Combine(_tempDir, "config.json");
        var store = new ConfigStore(path);

        var cfg = store.Load();
        cfg.EnabledPresetIds = ["browsers", "soft_comms"];
        cfg.CustomFreezeProcesses.Add("Medal.exe");
        cfg.CustomSoftThrottleProcesses.Add("obs64.exe");
        cfg.WhitelistProcesses.Add(@"C:\Tools\discord.exe");
        cfg.ResumeOnAltTab = false;
        cfg.UseHighPriorityClass = true;
        cfg.SwitchHighPerfPowerPlan = true;
        store.Save(cfg);

        var reloaded = store.Load();
        Assert.False(reloaded.ResumeOnAltTab);
        Assert.True(reloaded.UseHighPriorityClass);
        Assert.True(reloaded.SwitchHighPerfPowerPlan);
        Assert.True(reloaded.GetNormalizedGameNames().Count >= 200);

        var effectiveFreeze = reloaded.GetEffectiveTargetNames();
        var effectiveSoft = reloaded.GetEffectiveSoftThrottleNames();
        Assert.Contains("chrome", effectiveFreeze);
        Assert.Contains("medal", effectiveFreeze);
        Assert.DoesNotContain("wallpaper64", effectiveFreeze);
        Assert.Contains("spotify", effectiveSoft);
        Assert.Contains("obs64", effectiveSoft);
        Assert.Contains("discord", reloaded.GetNormalizedWhitelist());
    }

    [Fact]
    public void LegacyV1ConfigAutomaticallyMerges200PlusGamesAndNewPresets()
    {
        var path = Path.Combine(_tempDir, "legacy_config.json");
        Directory.CreateDirectory(_tempDir);
        File.WriteAllText(path, """
        {
          "AutoFreezeEnabled": true,
          "EnabledPresetIds": ["browsers"],
          "GameProcesses": ["RobloxPlayerBeta", "MyCustomIndieGame"]
        }
        """);

        var store = new ConfigStore(path);
        var migrated = store.Load();

        Assert.Equal(FreezeConfig.CurrentSchemaVersion, migrated.ConfigSchemaVersion);
        Assert.Contains("MyCustomIndieGame", migrated.GameProcesses);
        Assert.True(migrated.GameProcesses.Count >= 200);
        Assert.Contains("browsers", migrated.EnabledPresetIds);
        Assert.Contains("win_bloat", migrated.EnabledPresetIds);
        Assert.Contains("soft_comms", migrated.EnabledPresetIds);
    }
}
