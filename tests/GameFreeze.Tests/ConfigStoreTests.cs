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
    public void SaveAndLoadRoundTripPreservesCustomProcessesAndPresets()
    {
        var path = Path.Combine(_tempDir, "config.json");
        var store = new ConfigStore(path);

        var cfg = store.Load();
        cfg.EnabledPresetIds = ["browsers"];
        cfg.CustomFreezeProcesses.Add("Spotify.exe");
        cfg.WhitelistProcesses.Add(@"C:\Tools\discord.exe");
        cfg.ResumeOnAltTab = false;
        store.Save(cfg);

        var reloaded = store.Load();
        Assert.False(reloaded.ResumeOnAltTab);
        var effective = reloaded.GetEffectiveTargetNames();
        Assert.Contains("chrome", effective);
        Assert.Contains("spotify", effective);
        Assert.DoesNotContain("wallpaper64", effective);
        Assert.Contains("discord", reloaded.GetNormalizedWhitelist());
    }
}
