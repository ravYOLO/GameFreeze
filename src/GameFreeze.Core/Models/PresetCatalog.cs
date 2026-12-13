namespace GameFreeze.Core.Models;

public sealed record PresetGroup(
    string Id,
    string NameEn,
    string NameRu,
    string DescriptionEn,
    string DescriptionRu,
    bool EnabledByDefault,
    IReadOnlyList<string> Processes);

public static class PresetCatalog
{
    public static IReadOnlyList<PresetGroup> BackgroundPresets { get; } =
    [
        new PresetGroup(
            Id: "browsers",
            NameEn: "Browsers (tabs & renderers)",
            NameRu: "Браузеры (вкладки и фоновые процессы)",
            DescriptionEn: "Chrome, Edge, Firefox, Opera / GX, Yandex Browser, Brave, Vivaldi, Zen",
            DescriptionRu: "Chrome, Edge, Firefox, Opera / GX, Яндекс Браузер, Brave, Vivaldi, Zen",
            EnabledByDefault: true,
            Processes: ["chrome", "msedge", "firefox", "opera", "opera_gx", "browser", "brave", "vivaldi", "waterfox", "zen"]),

        new PresetGroup(
            Id: "launchers",
            NameEn: "Launcher Web Helpers & Updaters",
            NameRu: "Лаунчеры и фоновые веб-помощники",
            DescriptionEn: "Steam WebHelper, Epic WebHelper, EA Desktop, Battle.net, Ubisoft Connect",
            DescriptionRu: "Steam WebHelper, Epic WebHelper, EA Desktop, Battle.net, Ubisoft Connect",
            EnabledByDefault: true,
            Processes: ["steamwebhelper", "epicwebhelper", "eadesktop", "eabackgroundservice", "battle.net", "upc", "ubisoftconnect"]),

        new PresetGroup(
            Id: "wallpapers",
            NameEn: "Live Wallpapers",
            NameRu: "Живые обои",
            DescriptionEn: "Wallpaper Engine (32/64-bit), Lively Wallpaper",
            DescriptionRu: "Wallpaper Engine (32/64-bit), Lively Wallpaper",
            EnabledByDefault: true,
            Processes: ["wallpaper32", "wallpaper64", "ui32", "lively"]),

        new PresetGroup(
            Id: "clips",
            NameEn: "Overlay & Clip Recorders",
            NameRu: "Оверлеи и запись клипов",
            DescriptionEn: "Medal, Overwolf (enable only if you do not record clips)",
            DescriptionRu: "Medal, Overwolf (включайте только если не пишете откаты)",
            EnabledByDefault: false,
            Processes: ["medal", "medalencoder", "overwolf", "overwolfbrowser"]),

        new PresetGroup(
            Id: "heavy_apps",
            NameEn: "Messengers, Music & Downloads (Optional)",
            NameRu: "Мессенджеры, музыка и торренты (опционально)",
            DescriptionEn: "Discord, Telegram, Spotify, qBittorrent (OFF by default to keep voice chat/downloads running)",
            DescriptionRu: "Discord, Telegram, Spotify, qBittorrent (выключено по умолчанию, чтобы не прерывать звонки и загрузки)",
            EnabledByDefault: false,
            Processes: ["discord", "telegram", "spotify", "qbittorrent", "obs64"])
    ];

    public static IReadOnlyList<string> DefaultGameProcesses { get; } =
    [
        "RobloxPlayerBeta",
        "cs2",
        "VALORANT-Win64-Shipping",
        "FortniteClient-Win64-Shipping",
        "javaw",
        "Minecraft.Windows",
        "dota2",
        "GTA5",
        "eldenring",
        "Cyberpunk2077",
        "r5apex",
        "RustClient",
        "Overwatch",
        "GenshinImpact",
        "EscapeFromTarkov",
        "TslGame",
        "helldivers2",
        "project8"
    ];

    public static string NormalizeProcessName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var trimmed = raw.Trim().Trim('"');
        var fileName = Path.GetFileName(trimmed);
        if (fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            fileName = fileName[..^4];
        }

        return fileName.Trim().ToLowerInvariant();
    }
}
