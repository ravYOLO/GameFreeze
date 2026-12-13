namespace GameFreeze.Core.Models;

public sealed record PresetGroup(
    string Id,
    string NameEn,
    string NameRu,
    string DescriptionEn,
    string DescriptionRu,
    bool EnabledByDefault,
    bool IsSoftThrottleGroup,
    IReadOnlyList<string> Processes);

public sealed record GameDefinition(
    string ProcessName,
    string DisplayName,
    string Category);

public sealed record BloatDefinition(
    string ProcessName,
    string DescriptionEn,
    string DescriptionRu,
    bool SafeToCloseAutomatically);

public static class PresetCatalog
{
    public static IReadOnlyList<BloatDefinition> KnownBloatware { get; } =
    [
        new("widgetservice", "Windows Widgets background service", "Служба виджетов Windows", true),
        new("widgets", "Windows Widgets UI host", "Виджеты рабочего стола Windows", true),
        new("phoneexperiencehost", "Windows Phone Link background sync", "Фоновая служба «Связь с телефоном»", true),
        new("yourphone", "YourPhone sync process", "Фоновая синхронизация YourPhone", true),
        new("onedrive", "Microsoft OneDrive sync client", "Фоновая синхронизация OneDrive", true),
        new("ms-teams", "Microsoft Teams background host", "Фоновый процесс Microsoft Teams", true),
        new("teams", "Microsoft Teams classic", "Microsoft Teams", true),
        new("googleupdate", "Google updater background task", "Фоновый апдейтер Google", true),
        new("microsoftedgeupdate", "Microsoft Edge updater", "Фоновый апдейтер Edge", true),
        new("googlecrashhandler", "Google crash reporter", "Отчёт об ошибках Google", true),
        new("googlecrashhandler64", "Google crash reporter (64-bit)", "Отчёт об ошибках Google (64-bit)", true),
        new("software_reporter_tool", "Chrome software reporter scanner", "Фоновый сканер Chrome", true),
        new("ccxprocess", "Adobe Creative Cloud helper", "Фоновый помощник Adobe CC", true),
        new("coresync", "Adobe CoreSync background sync", "Фоновая синхронизация Adobe CoreSync", true),
        new("creative cloud", "Adobe Creative Cloud desktop bloat", "Фоновый клиент Adobe Creative Cloud", true),
        new("adobeupdateservice", "Adobe Updater background service", "Апдейтер Adobe", true),
        new("compattelrunner", "Windows Telemetry Compatibility Runner", "Телеметрия совместимости Windows", true),
        new("copilot", "Windows Copilot web host", "Фоновый хост Copilot", true),
        new("gamebarpresencewriter", "Xbox Game Bar presence writer", "Фоновый процесс Xbox Game Bar", true),
        new("msedgewebview2", "Embedded Edge WebView2 (better to freeze)", "Встроенный WebView2 (лучше усыпить/сжать RAM)", false),
        new("wallpaper32", "Wallpaper Engine (32-bit)", "Живые обои Wallpaper Engine (32-bit)", false),
        new("wallpaper64", "Wallpaper Engine (64-bit)", "Живые обои Wallpaper Engine (64-bit)", false),
        new("lively", "Lively Wallpaper", "Живые обои Lively", false),
        new("nvidia overlay", "NVIDIA App / GeForce Overlay", "Оверлей NVIDIA (если не пишете откаты)", false)
    ];

    private static readonly Dictionary<string, BloatDefinition> BloatByName =
        KnownBloatware.ToDictionary(b => NormalizeProcessName(b.ProcessName), StringComparer.OrdinalIgnoreCase);

    public static BloatDefinition? FindBloatInfo(string normalizedProcessName) =>
        BloatByName.GetValueOrDefault(NormalizeProcessName(normalizedProcessName));

    public static IReadOnlyList<PresetGroup> BackgroundPresets { get; } =
    [
        new PresetGroup(
            Id: "browsers",
            NameEn: "Browsers (tabs, renderers & updaters)",
            NameRu: "Браузеры (вкладки, рендеры и апдейтеры)",
            DescriptionEn: "Chrome, Edge, Firefox, Opera / GX, Yandex, Brave, Vivaldi, Zen, WebView2",
            DescriptionRu: "Chrome, Edge, Firefox, Opera / GX, Яндекс Браузер, Brave, Vivaldi, Zen, WebView2",
            EnabledByDefault: true,
            IsSoftThrottleGroup: false,
            Processes:
            [
                "chrome", "msedge", "msedgewebview2", "firefox", "opera", "opera_gx",
                "browser", "brave", "vivaldi", "waterfox", "zen", "arc",
                "googleupdate", "microsoftedgeupdate"
            ]),

        new PresetGroup(
            Id: "launchers",
            NameEn: "Launcher Web Helpers & Store Bloat",
            NameRu: "Фоновые веб-помощники лаунчеров",
            DescriptionEn: "Steam WebHelper, Epic WebHelper, EA/Origin helpers, Battle.net Agent",
            DescriptionRu: "Steam WebHelper, Epic WebHelper, помощники EA/Origin, Battle.net Agent",
            EnabledByDefault: true,
            IsSoftThrottleGroup: false,
            Processes:
            [
                "steamwebhelper", "epicwebhelper", "originwebhelperservice",
                "eabackgroundservice", "agent", "ubisoftconnect"
            ]),

        new PresetGroup(
            Id: "wallpapers",
            NameEn: "Live Wallpapers (cuts GPU usage)",
            NameRu: "Живые обои (снимает нагрузку с GPU)",
            DescriptionEn: "Wallpaper Engine (32/64-bit), Lively Wallpaper",
            DescriptionRu: "Wallpaper Engine (32/64-bit), Lively Wallpaper",
            EnabledByDefault: true,
            IsSoftThrottleGroup: false,
            Processes: ["wallpaper32", "wallpaper64", "ui32", "lively"]),

        new PresetGroup(
            Id: "win_bloat",
            NameEn: "Windows Background Apps (OneDrive, Widgets, Teams)",
            NameRu: "Фоновый мусор Windows (OneDrive, Виджеты, Teams)",
            DescriptionEn: "OneDrive, MS Teams, Phone Link, Windows Widgets, Copilot, Adobe CC helpers",
            DescriptionRu: "OneDrive, MS Teams, Связь с телефоном, Виджеты, Copilot, фоновые процессы Adobe CC",
            EnabledByDefault: true,
            IsSoftThrottleGroup: false,
            Processes:
            [
                "onedrive", "ms-teams", "teams", "phoneexperiencehost", "yourphone",
                "widgetservice", "widgets", "copilot", "creative cloud", "ccxprocess", "coresync"
            ]),

        new PresetGroup(
            Id: "clips",
            NameEn: "Overlay & Clip Recorders",
            NameRu: "Оверлеи и запись клипов",
            DescriptionEn: "Medal, Overwolf, NVIDIA Overlay (freeze if you do not record clips)",
            DescriptionRu: "Medal, Overwolf, NVIDIA Overlay (включайте, если не записываете откаты)",
            EnabledByDefault: false,
            IsSoftThrottleGroup: false,
            Processes: ["medal", "medalencoder", "overwolf", "overwolfbrowser", "nvidia overlay"]),

        new PresetGroup(
            Id: "soft_comms",
            NameEn: "Voice, Music & Downloads (Soft EcoQoS + I/O Throttle)",
            NameRu: "Связь, музыка и загрузки (мягкий EcoQoS + I/O без обрыва)",
            DescriptionEn: "Discord, Telegram, Spotify, qBittorrent, OBS — kept alive with Efficiency Mode, BelowNormal CPU & low Disk I/O",
            DescriptionRu: "Discord, Telegram, Spotify, qBittorrent, OBS — остаются в сети, но не воруют FPS и SSD (EcoQoS)",
            EnabledByDefault: true,
            IsSoftThrottleGroup: true,
            Processes: ["discord", "telegram", "spotify", "qbittorrent", "obs64", "music presence"])
    ];

    public static IReadOnlyList<GameDefinition> PopularGames { get; } = BuildPopularGames();

    public static IReadOnlyList<string> DefaultGameProcesses { get; } =
        PopularGames.Select(g => g.ProcessName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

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

    private static List<GameDefinition> BuildPopularGames()
    {
        var raw = new List<GameDefinition>
        {
            // FPS & Tactical Shooters
            new("cs2", "Counter-Strike 2", "Shooters / FPS"),
            new("csgo", "Counter-Strike: GO / Legacy", "Shooters / FPS"),
            new("VALORANT-Win64-Shipping", "VALORANT", "Shooters / FPS"),
            new("Overwatch", "Overwatch 2", "Shooters / FPS"),
            new("RainbowSix", "Rainbow Six Siege", "Shooters / FPS"),
            new("RainbowSix_BE", "Rainbow Six Siege (BattlEye)", "Shooters / FPS"),
            new("RainbowSix_Vulkan", "Rainbow Six Siege (Vulkan)", "Shooters / FPS"),
            new("EscapeFromTarkov", "Escape from Tarkov", "Shooters / FPS"),
            new("EscapeFromTarkov_BE", "Escape from Tarkov (BE)", "Shooters / FPS"),
            new("ArenaBreakoutInfinite", "Arena Breakout: Infinite", "Shooters / FPS"),
            new("DeltaForceClient-Win64-Shipping", "Delta Force", "Shooters / FPS"),
            new("BF2042", "Battlefield 2042", "Shooters / FPS"),
            new("bfv", "Battlefield V", "Shooters / FPS"),
            new("bf1", "Battlefield 1", "Shooters / FPS"),
            new("bf4", "Battlefield 4", "Shooters / FPS"),
            new("cod", "Call of Duty HQ", "Shooters / FPS"),
            new("ModernWarfare", "Call of Duty: Modern Warfare", "Shooters / FPS"),
            new("BlackOpsColdWar", "Call of Duty: Black Ops Cold War", "Shooters / FPS"),
            new("Titanfall2", "Titanfall 2", "Shooters / FPS"),
            new("tf_win64", "Team Fortress 2", "Shooters / FPS"),
            new("left4dead2", "Left 4 Dead 2", "Shooters / FPS"),
            new("ReadyOrNot-Win64-Shipping", "Ready or Not", "Shooters / FPS"),
            new("ReadyOrNotSteam-Win64-Shipping", "Ready or Not (Steam)", "Shooters / FPS"),
            new("payday2_win32_release", "PAYDAY 2", "Shooters / FPS"),
            new("Payday3Client-Win64-Shipping", "PAYDAY 3", "Shooters / FPS"),
            new("HellLetLoose-Win64-Shipping", "Hell Let Loose", "Shooters / FPS"),
            new("SquadGame", "Squad", "Shooters / FPS"),
            new("arma3_x64", "Arma 3", "Shooters / FPS"),
            new("ArmaReforgerSteam", "Arma Reforger", "Shooters / FPS"),
            new("InsurgencyClient-Win64-Shipping", "Insurgency: Sandstorm", "Shooters / FPS"),
            new("Discovery", "THE FINALS", "Shooters / FPS"),
            new("DOOMEternalx64vk", "DOOM Eternal", "Shooters / FPS"),
            new("DOOMx64", "DOOM (2016)", "Shooters / FPS"),
            new("MetroExodus", "Metro Exodus", "Shooters / FPS"),
            new("Stalker2-Win64-Shipping", "S.T.A.L.K.E.R. 2", "Shooters / FPS"),
            new("xrEngine", "S.T.A.L.K.E.R. Trilogy", "Shooters / FPS"),
            new("KillingFloor2", "Killing Floor 2", "Shooters / FPS"),
            new("HaloInfinite", "Halo Infinite", "Shooters / FPS"),
            new("ULTRAKILL", "ULTRAKILL", "Shooters / FPS"),
            new("aces", "War Thunder", "Shooters / FPS"),
            new("WorldOfTanks", "World of Tanks / Mir Tankov", "Shooters / FPS"),
            new("WorldOfWarships", "World of Warships", "Shooters / FPS"),

            // Battle Royale & Extraction
            new("FortniteClient-Win64-Shipping", "Fortnite", "Battle Royale"),
            new("r5apex", "Apex Legends", "Battle Royale"),
            new("r5apex_dx12", "Apex Legends (DX12)", "Battle Royale"),
            new("TslGame", "PUBG: Battlegrounds", "Battle Royale"),
            new("Marvel-Win64-Shipping", "Marvel Rivals", "Battle Royale"),
            new("MarvelRivals-Win64-Shipping", "Marvel Rivals (Win64)", "Battle Royale"),
            new("HuntGame", "Hunt: Showdown 1896", "Battle Royale"),
            new("NarakaBladepoint", "NARAKA: BLADEPOINT", "Battle Royale"),
            new("DungeonCrawler", "Dark and Darker", "Battle Royale"),
            new("stalcraft", "STALCRAFT: X", "Battle Royale"),
            new("Bloodhunt-Win64-Shipping", "Vampire: Bloodhunt", "Battle Royale"),
            new("Scavengers-Win64-Shipping", "Scavengers", "Battle Royale"),
            new("SuperPeople", "Super People", "Battle Royale"),
            new("CrabGame", "Crab Game", "Battle Royale"),
            new("FallGuys_client_game", "Fall Guys", "Battle Royale"),
            new("Crossout", "Crossout", "Battle Royale"),

            // Sandbox, Roblox, Minecraft & Survival
            new("RobloxPlayerBeta", "Roblox", "Sandbox & Survival"),
            new("javaw", "Minecraft (Java Edition)", "Sandbox & Survival"),
            new("Minecraft.Windows", "Minecraft (Bedrock)", "Sandbox & Survival"),
            new("RustClient", "Rust", "Sandbox & Survival"),
            new("Terraria", "Terraria", "Sandbox & Survival"),
            new("tModLoader", "tModLoader", "Sandbox & Survival"),
            new("Factorio", "Factorio", "Sandbox & Survival"),
            new("FactoryGame-Win64-Shipping", "Satisfactory", "Sandbox & Survival"),
            new("FactoryGameSteam-Win64-Shipping", "Satisfactory (Steam)", "Sandbox & Survival"),
            new("RimWorldWin64", "RimWorld", "Sandbox & Survival"),
            new("Dwarf Fortress", "Dwarf Fortress", "Sandbox & Survival"),
            new("valheim", "Valheim", "Sandbox & Survival"),
            new("Palworld-Win64-Shipping", "Palworld", "Sandbox & Survival"),
            new("VRising", "V Rising", "Sandbox & Survival"),
            new("Subnautica", "Subnautica", "Sandbox & Survival"),
            new("SubnauticaZero", "Subnautica: Below Zero", "Sandbox & Survival"),
            new("TheForest", "The Forest", "Sandbox & Survival"),
            new("SonsOfTheForest", "Sons Of The Forest", "Sandbox & Survival"),
            new("ShooterGame", "ARK: Survival Evolved", "Sandbox & Survival"),
            new("ArkAscended", "ARK: Survival Ascended", "Sandbox & Survival"),
            new("DayZ_x64", "DayZ", "Sandbox & Survival"),
            new("7DaysToDie", "7 Days to Die", "Sandbox & Survival"),
            new("ProjectZomboid64", "Project Zomboid", "Sandbox & Survival"),
            new("GreenHell", "Green Hell", "Sandbox & Survival"),
            new("Raft", "Raft", "Sandbox & Survival"),
            new("Grounded", "Grounded", "Sandbox & Survival"),
            new("Astro-Win64-Shipping", "ASTRONEER", "Sandbox & Survival"),
            new("NMS", "No Man's Sky", "Sandbox & Survival"),
            new("ScrapMechanic", "Scrap Mechanic", "Sandbox & Survival"),
            new("stormworks64", "Stormworks", "Sandbox & Survival"),
            new("gmod", "Garry's Mod", "Sandbox & Survival"),
            new("hl2", "Half-Life 2 / Source Games", "Sandbox & Survival"),
            new("Unturned", "Unturned", "Sandbox & Survival"),
            new("SpaceEngineers", "Space Engineers", "Sandbox & Survival"),
            new("KSP_x64", "Kerbal Space Program", "Sandbox & Survival"),
            new("KSP2_x64", "Kerbal Space Program 2", "Sandbox & Survival"),
            new("enshrouded", "Enshrouded", "Sandbox & Survival"),
            new("DontStarveTogether", "Don't Starve Together", "Sandbox & Survival"),
            new("Starbound", "Starbound", "Sandbox & Survival"),
            new("Teardown", "Teardown", "Sandbox & Survival"),

            // MOBA, Strategy & Card
            new("dota2", "Dota 2", "MOBA & Strategy"),
            new("League of Legends", "League of Legends", "MOBA & Strategy"),
            new("project8", "Deadlock", "MOBA & Strategy"),
            new("Deadlock", "Deadlock (alt)", "MOBA & Strategy"),
            new("HeroesOfTheStorm_x64", "Heroes of the Storm", "MOBA & Strategy"),
            new("Smite", "SMITE", "MOBA & Strategy"),
            new("Smite2-Win64-Shipping", "SMITE 2", "MOBA & Strategy"),
            new("SC2_x64", "StarCraft II", "MOBA & Strategy"),
            new("Warcraft III", "Warcraft III: Reforged", "MOBA & Strategy"),
            new("hoi4", "Hearts of Iron IV", "MOBA & Strategy"),
            new("eu4", "Europa Universalis IV", "MOBA & Strategy"),
            new("stellaris", "Stellaris", "MOBA & Strategy"),
            new("victoria3", "Victoria 3", "MOBA & Strategy"),
            new("ck3", "Crusader Kings III", "MOBA & Strategy"),
            new("CivilizationVI", "Sid Meier's Civilization VI", "MOBA & Strategy"),
            new("CivilizationVII", "Sid Meier's Civilization VII", "MOBA & Strategy"),
            new("RelicCardinal", "Age of Empires IV", "MOBA & Strategy"),
            new("AoE2DE_s", "Age of Empires II: DE", "MOBA & Strategy"),
            new("Warhammer3", "Total War: WARHAMMER III", "MOBA & Strategy"),
            new("Rome2", "Total War: ROME II", "MOBA & Strategy"),
            new("ManorLords-Win64-Shipping", "Manor Lords", "MOBA & Strategy"),
            new("Frostpunk2-Win64-Shipping", "Frostpunk 2", "MOBA & Strategy"),
            new("Cities2", "Cities: Skylines II", "MOBA & Strategy"),
            new("Cities", "Cities: Skylines", "MOBA & Strategy"),
            new("Hearthstone", "Hearthstone", "MOBA & Strategy"),
            new("MasterDuel", "Yu-Gi-Oh! Master Duel", "MOBA & Strategy"),
            new("MTGA", "Magic: The Gathering Arena", "MOBA & Strategy"),

            // Action RPG, Open World & Soulslike
            new("GTA5", "Grand Theft Auto V", "RPG & Open World"),
            new("GTA5_Enhanced", "GTA V Enhanced", "RPG & Open World"),
            new("RDR2", "Red Dead Redemption 2", "RPG & Open World"),
            new("Cyberpunk2077", "Cyberpunk 2077", "RPG & Open World"),
            new("witcher3", "The Witcher 3", "RPG & Open World"),
            new("eldenring", "Elden Ring", "RPG & Open World"),
            new("nightreign", "Elden Ring Nightreign", "RPG & Open World"),
            new("DarkSoulsIII", "Dark Souls III", "RPG & Open World"),
            new("DarkSoulsII", "Dark Souls II", "RPG & Open World"),
            new("sekiro", "Sekiro: Shadows Die Twice", "RPG & Open World"),
            new("armoredcore6", "Armored Core VI", "RPG & Open World"),
            new("b1-Win64-Shipping", "Black Myth: Wukong", "RPG & Open World"),
            new("LOP-Win64-Shipping", "Lies of P", "RPG & Open World"),
            new("bg3", "Baldur's Gate 3 (Vulkan)", "RPG & Open World"),
            new("bg3_dx11", "Baldur's Gate 3 (DX11)", "RPG & Open World"),
            new("SkyrimSE", "Skyrim Special Edition", "RPG & Open World"),
            new("Fallout4", "Fallout 4", "RPG & Open World"),
            new("Fallout76", "Fallout 76", "RPG & Open World"),
            new("Starfield", "Starfield", "RPG & Open World"),
            new("HogwartsLegacy", "Hogwarts Legacy", "RPG & Open World"),
            new("JediSurvivor", "Star Wars Jedi: Survivor", "RPG & Open World"),
            new("GoW", "God of War", "RPG & Open World"),
            new("GoWR", "God of War Ragnarök", "RPG & Open World"),
            new("Spider-Man", "Marvel's Spider-Man", "RPG & Open World"),
            new("Spider-Man2", "Marvel's Spider-Man 2", "RPG & Open World"),
            new("GhostOfTsushima", "Ghost of Tsushima", "RPG & Open World"),
            new("HorizonZeroDawn", "Horizon Zero Dawn", "RPG & Open World"),
            new("HorizonForbiddenWest", "Horizon Forbidden West", "RPG & Open World"),
            new("tlou-i", "The Last of Us Part I", "RPG & Open World"),
            new("DaysGone", "Days Gone", "RPG & Open World"),
            new("Control_DX12", "Control", "RPG & Open World"),
            new("AlanWake2", "Alan Wake 2", "RPG & Open World"),
            new("Remnant2-Win64-Shipping", "Remnant II", "RPG & Open World"),
            new("MonsterHunterWorld", "Monster Hunter: World", "RPG & Open World"),
            new("MonsterHunterRise", "Monster Hunter Rise", "RPG & Open World"),
            new("MonsterHunterWilds", "Monster Hunter Wilds", "RPG & Open World"),
            new("DD2", "Dragon's Dogma 2", "RPG & Open World"),
            new("Diablo IV", "Diablo IV", "RPG & Open World"),
            new("PathOfExile", "Path of Exile", "RPG & Open World"),
            new("PathOfExileSteam", "Path of Exile (Steam)", "RPG & Open World"),
            new("PathOfExile2", "Path of Exile 2", "RPG & Open World"),
            new("PathOfExile2Steam", "Path of Exile 2 (Steam)", "RPG & Open World"),
            new("Last Epoch", "Last Epoch", "RPG & Open World"),
            new("Grim Dawn", "Grim Dawn", "RPG & Open World"),
            new("Borderlands3", "Borderlands 3", "RPG & Open World"),
            new("Warframe.x64", "Warframe", "RPG & Open World"),
            new("destiny2", "Destiny 2", "RPG & Open World"),
            new("helldivers2", "HELLDIVERS 2", "RPG & Open World"),
            new("Warhammer 40000 Space Marine 2 - Retail", "Space Marine 2", "RPG & Open World"),
            new("OblivionRemastered-Win64-Shipping", "Oblivion Remastered", "RPG & Open World"),
            new("KCD", "Kingdom Come: Deliverance", "RPG & Open World"),
            new("KingdomCome", "Kingdom Come: Deliverance II", "RPG & Open World"),

            // Anime, Gacha, MMO & Fighting
            new("GenshinImpact", "Genshin Impact", "Anime, MMO & Fighting"),
            new("YuanShen", "Genshin Impact (CN)", "Anime, MMO & Fighting"),
            new("StarRail", "Honkai: Star Rail", "Anime, MMO & Fighting"),
            new("ZenlessZoneZero", "Zenless Zone Zero", "Anime, MMO & Fighting"),
            new("Client-Win64-Shipping", "Wuthering Waves / UE4 Client", "Anime, MMO & Fighting"),
            new("ffxiv_dx11", "Final Fantasy XIV", "Anime, MMO & Fighting"),
            new("Wow", "World of Warcraft", "Anime, MMO & Fighting"),
            new("WowClassic", "World of Warcraft Classic", "Anime, MMO & Fighting"),
            new("eso64", "The Elder Scrolls Online", "Anime, MMO & Fighting"),
            new("Gw2-64", "Guild Wars 2", "Anime, MMO & Fighting"),
            new("BlackDesert64", "Black Desert Online", "Anime, MMO & Fighting"),
            new("LOSTARK", "Lost Ark", "Anime, MMO & Fighting"),
            new("Albion-Online", "Albion Online", "Anime, MMO & Fighting"),
            new("MapleStory", "MapleStory", "Anime, MMO & Fighting"),
            new("OnceHuman", "Once Human", "Anime, MMO & Fighting"),
            new("ThroneAndLiberty", "THRONE AND LIBERTY", "Anime, MMO & Fighting"),
            new("Polaris-Win64-Shipping", "TEKKEN 8", "Anime, MMO & Fighting"),
            new("StreetFighter6", "Street Fighter 6", "Anime, MMO & Fighting"),
            new("GGST-Win64-Shipping", "Guilty Gear -Strive-", "Anime, MMO & Fighting"),
            new("MK12", "Mortal Kombat 1", "Anime, MMO & Fighting"),
            new("SparkingZERO-Win64-Shipping", "DRAGON BALL: Sparking! ZERO", "Anime, MMO & Fighting"),
            new("Persona3Reload", "Persona 3 Reload", "Anime, MMO & Fighting"),

            // Co-op, Horror, Indie & Sports / Racing
            new("Lethal Company", "Lethal Company", "Indie, Co-op & Sim"),
            new("REPO", "R.E.P.O.", "Indie, Co-op & Sim"),
            new("Content Warning", "Content Warning", "Indie, Co-op & Sim"),
            new("Phasmophobia", "Phasmophobia", "Indie, Co-op & Sim"),
            new("Among Us", "Among Us", "Indie, Co-op & Sim"),
            new("RocketLeague", "Rocket League", "Indie, Co-op & Sim"),
            new("ItTakesTwo", "It Takes Two", "Indie, Co-op & Sim"),
            new("SplitFiction", "Split Fiction", "Indie, Co-op & Sim"),
            new("FSD-Win64-Shipping", "Deep Rock Galactic", "Indie, Co-op & Sim"),
            new("SoTGame", "Sea of Thieves", "Indie, Co-op & Sim"),
            new("DeadByDaylight-Win64-Shipping", "Dead by Daylight", "Indie, Co-op & Sim"),
            new("DeadByDaylight-EGS-Shipping", "Dead by Daylight (Epic)", "Indie, Co-op & Sim"),
            new("Cuphead", "Cuphead", "Indie, Co-op & Sim"),
            new("hollow_knight", "Hollow Knight", "Indie, Co-op & Sim"),
            new("Hades", "Hades", "Indie, Co-op & Sim"),
            new("Hades2", "Hades II", "Indie, Co-op & Sim"),
            new("deadcells", "Dead Cells", "Indie, Co-op & Sim"),
            new("Celeste", "Celeste", "Indie, Co-op & Sim"),
            new("Stardew Valley", "Stardew Valley", "Indie, Co-op & Sim"),
            new("VampireSurvivors", "Vampire Survivors", "Indie, Co-op & Sim"),
            new("Brotato", "Brotato", "Indie, Co-op & Sim"),
            new("Balatro", "Balatro", "Indie, Co-op & Sim"),
            new("SlayTheSpire", "Slay the Spire", "Indie, Co-op & Sim"),
            new("Risk of Rain 2", "Risk of Rain 2", "Indie, Co-op & Sim"),
            new("ForzaHorizon5", "Forza Horizon 5", "Indie, Co-op & Sim"),
            new("ForzaHorizon4", "Forza Horizon 4", "Indie, Co-op & Sim"),
            new("F1_24", "F1 24", "Indie, Co-op & Sim"),
            new("acs", "Assetto Corsa", "Indie, Co-op & Sim"),
            new("AC2-Win64-Shipping", "Assetto Corsa Competizione", "Indie, Co-op & Sim"),
            new("BeamNG.drive.x64", "BeamNG.drive", "Indie, Co-op & Sim"),
            new("eurotrucks2", "Euro Truck Simulator 2", "Indie, Co-op & Sim"),
            new("amtrucks", "American Truck Simulator", "Indie, Co-op & Sim"),
            new("FlightSimulator", "Microsoft Flight Simulator", "Indie, Co-op & Sim"),
            new("FC25", "EA SPORTS FC 25", "Indie, Co-op & Sim"),
            new("FC24", "EA SPORTS FC 24", "Indie, Co-op & Sim"),
            new("NBA2K25", "NBA 2K25", "Indie, Co-op & Sim"),
            new("osu!", "osu!", "Indie, Co-op & Sim"),
            new("GeometryDash", "Geometry Dash", "Indie, Co-op & Sim"),
            new("BloonsTD6", "Bloons TD 6", "Indie, Co-op & Sim"),
            new("Buckshot Roulette", "Buckshot Roulette", "Indie, Co-op & Sim"),
            new("Schedule I", "Schedule I", "Indie, Co-op & Sim")
        };

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unique = new List<GameDefinition>(raw.Count);
        foreach (var item in raw)
        {
            var norm = NormalizeProcessName(item.ProcessName);
            if (norm.Length > 0 && seen.Add(norm))
            {
                unique.Add(item with { ProcessName = norm });
            }
        }

        return unique;
    }
}
