using GameFreeze.Core.Models;
using GameFreeze.Core.Services;

namespace GameFreeze.Tests;

public class ProtectedProcessesTests
{
    [Theory]
    [InlineData(0, "idle")]
    [InlineData(4, "system")]
    [InlineData(100, "csrss.exe")]
    [InlineData(101, "explorer")]
    [InlineData(102, "dwm")]
    [InlineData(103, "audiodg")]
    [InlineData(104, "winws.exe")]
    [InlineData(105, "TgWsProxy_windows.exe")]
    [InlineData(106, "EasyAntiCheat_EOS.exe")]
    [InlineData(107, "vgk")]
    [InlineData(108, @"C:\Program Files\GameFreeze\GameFreeze.exe")]
    [InlineData(109, "steam")]
    public void SacredAndSystemProcessesAreAlwaysProtected(int pid, string name)
    {
        Assert.True(ProtectedProcesses.IsProtected(pid, name, selfPid: 9999));
    }

    [Fact]
    public void CatalogIncludesAtLeast200UniquePopularGamesAndNoneCollideWithSacredProcesses()
    {
        var games = PresetCatalog.PopularGames;
        Assert.True(games.Count >= 200, $"Expected >= 200 games, got {games.Count}");
        Assert.Equal(games.Count, games.Select(g => g.ProcessName).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        foreach (var game in games)
        {
            Assert.False(
                ProtectedProcesses.IsProtected(5000, game.ProcessName, selfPid: 9999),
                $"Game '{game.ProcessName}' collides with ProtectedProcesses");
        }
    }

    [Fact]
    public void CurrentProcessPidIsAlwaysProtected()
    {
        Assert.True(ProtectedProcesses.IsProtected(4242, "customapp", selfPid: 4242));
    }

    [Fact]
    public void ActiveGameAndWhitelistAreProtectedRegardlessOfCaseOrExeSuffix()
    {
        var games = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "robloxplayerbeta" };
        var whitelist = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "discord" };

        Assert.True(ProtectedProcesses.IsProtected(5000, "RobloxPlayerBeta.exe", 9999, games, whitelist));
        Assert.True(ProtectedProcesses.IsProtected(5001, "Discord.exe", 9999, games, whitelist));
        Assert.False(ProtectedProcesses.IsProtected(5002, "chrome.exe", 9999, games, whitelist));
    }

    [Theory]
    [InlineData(@"C:\Program Files\Google\Chrome\Application\chrome.exe", "chrome")]
    [InlineData("  MSEDGE.EXE ", "msedge")]
    [InlineData("\"Discord\"", "discord")]
    public void NormalizeProcessNameStripsPathQuotesAndExtension(string raw, string expected)
    {
        Assert.Equal(expected, PresetCatalog.NormalizeProcessName(raw));
    }
}
