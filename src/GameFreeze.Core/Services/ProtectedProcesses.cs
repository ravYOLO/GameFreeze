using GameFreeze.Core.Models;

namespace GameFreeze.Core.Services;

public static class ProtectedProcesses
{
    // Critical Windows processes, shells, audio, network bypasses, and anti-cheats that must NEVER be suspended/throttled.
    private static readonly HashSet<string> SacredNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "system", "idle", "registry", "memory compression",
        "smss", "csrss", "wininit", "services", "lsass", "lsm", "winlogon",
        "svchost", "dwm", "explorer", "fontdrvhost", "sihost", "taskhostw",
        "ctfmon", "conhost", "openconsole", "windowsterminal",
        "runtimebroker", "searchhost", "searchindexer", "startmenuexperiencehost",
        "shellexperiencehost", "textinputhost", "applicationframehost",
        "audiodg", "spoolsv", "wudfhost", "dashost", "dllhost", "msdtc",
        "securityhealthservice", "msmpeng", "nissrv", "smartscreen",
        "winws", "winws2", "goodbyedpi", "tgwsproxy_windows", "amneziavpn", "radminvpn",
        "avp", "avpui", "easyanticheat", "easyanticheat_eos", "beservice", "vgk", "vgc", "riotclientservices",
        "robloxcrashhandler", "robloxplayerinstaller",
        "steam", "steamservice", "epicgameslauncher", "eadesktop",
        "gamefreeze", "dotnet", "devenv"
    };

    private static readonly string[] ProtectedPrefixes =
    [
        "easyanticheat",
        "battleye",
        "nprotect",
        "gameguard"
    ];

    public static bool IsProtected(
        int pid,
        string? rawName,
        int selfPid,
        IReadOnlySet<string>? activeGameNames = null,
        IReadOnlySet<string>? whitelistNames = null)
    {
        if (pid <= 4 || pid == selfPid)
        {
            return true;
        }

        var norm = PresetCatalog.NormalizeProcessName(rawName);
        if (norm.Length == 0 || SacredNames.Contains(norm))
        {
            return true;
        }

        foreach (var prefix in ProtectedPrefixes)
        {
            if (norm.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        if (activeGameNames is not null && activeGameNames.Contains(norm))
        {
            return true;
        }

        if (whitelistNames is not null && whitelistNames.Contains(norm))
        {
            return true;
        }

        return false;
    }
}
