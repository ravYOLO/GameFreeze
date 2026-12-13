using System.Globalization;
using GameFreeze.Core.Models;

namespace GameFreeze.App.Localization;

public sealed class UiStrings
{
    public bool IsRu { get; }

    public UiStrings(string languagePreference)
    {
        IsRu = languagePreference switch
        {
            "ru" => true,
            "en" => false,
            _ => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ru", StringComparison.OrdinalIgnoreCase)
        };
    }

    // Navigation
    public string NavDashboard => IsRu ? "Главная" : "Dashboard";
    public string NavRadar => IsRu ? "Пожиратели и хлам" : "Hogs & Bloat";
    public string NavPresets => IsRu ? "Фон и пресеты" : "Background Apps";
    public string NavGames => IsRu ? "Игры (200+)" : "Games (200+)";
    public string NavBoost => IsRu ? "Оптимизация FPS" : "FPS Boost";
    public string NavActivity => IsRu ? "Процессы и лог" : "Processes & Log";

    public string Subtitle => IsRu
        ? "Умный бустер: сжимает и усыпляет фон, убирает хлам, снижает нагрузку на диск/CPU и ускоряет игру"
        : "Smart game booster: frees RAM, closes bloat, throttles disk/CPU usage, and speeds up your active game";

    // Hero & Metrics
    public string ActiveGameLabel => IsRu ? "Активная игра" : "Active Game";
    public string NoGameDetected => IsRu ? "Ожидание запуска игры..." : "Waiting for a game...";
    public string ForegroundBadge => IsRu ? "В фокусе • Буст активен" : "Focused • Boost Active";
    public string BackgroundBadge => IsRu ? "Свёрнута (Alt+Tab)" : "Background (Alt+Tab)";
    public string FrozenCountLabel => IsRu ? "На паузе / EcoQoS" : "Frozen / EcoQoS";
    public string FreedRamLabel => IsRu ? "Освобождено RAM" : "RAM Freed";
    public string LiveSavedFormat => IsRu ? "удержано сейчас: {0:0.#} МБ" : "live saved: {0:0.#} MB";
    public string SystemRamLabel => IsRu ? "Свободно в системе" : "System Memory";
    public string SystemStatsFormat => IsRu ? "из {0:0.#} ГБ  •  CPU {1:0.#}%" : "of {0:0.#} GB  •  CPU {1:0.#}%";

    public string ModeIdle => IsRu ? "Ожидание игры" : "Idle • Watching";
    public string ModeFreezing => IsRu ? "Игровой буст активен" : "Game Boost Active";
    public string ModeAltTab => IsRu ? "Пауза (Alt+Tab)" : "Paused (Alt+Tab)";
    public string ModeManual => IsRu ? "Ручной буст" : "Manual Boost";
    public string ModeDisabled => IsRu ? "Отключено" : "Disabled";

    // Action Buttons
    public string BtnManualFreeze => IsRu ? "Активировать буст (Ctrl+Shift+F12)" : "Boost Now (Ctrl+Shift+F12)";
    public string BtnCleanRam => IsRu ? "Очистить RAM сейчас" : "Clean RAM Now";
    public string BtnCloseBloat => IsRu ? "Закрыть лишний хлам" : "Close Useless Bloat";
    public string BtnResumeAll => IsRu ? "Восстановить всё" : "Restore All";
    public string BtnResumeOne => IsRu ? "Вернуть" : "Resume";
    public string ClearLogBtn => IsRu ? "Очистить лог" : "Clear Log";
    public string ResetHiddenBtn => IsRu ? "Показать скрытые" : "Unhide All";

    // Radar
    public string RadarHeader => IsRu ? "Самые требовательные приложения и лишний фон" : "Top Resource Hogs & Background Bloat";
    public string RadarSub => IsRu
        ? "Тяжёлые приложения подсвечены оранжевым/красным. Можно в 1 клик сжать RAM, усыпить, закрыть хлам или скрыть из списка."
        : "Heavy apps & removable bloat are highlighted below. Trim RAM, freeze, close bloat, or hide apps in 1 click.";
    public string DashTopHogsHeader => IsRu ? "Самые прожорливые приложения сейчас" : "Top Resource Consumers Right Now";
    public string ActionTrim => IsRu ? "RAM" : "Trim";
    public string ActionFreeze => IsRu ? "Усыпить" : "Freeze";
    public string ActionClose => IsRu ? "Закрыть" : "Close";
    public string ActionHide => IsRu ? "Скрыть" : "Hide";
    public string TagBloat => IsRu ? "ХЛАМ" : "BLOAT";
    public string TagHeavy => IsRu ? "ТЯЖЁЛОЕ" : "HEAVY";
    public string TagFrozen => IsRu ? "ЗАМОРОЖЕНО" : "FROZEN";
    public string TagEco => "ECOQOS";
    public string TagGame => IsRu ? "ИГРА" : "GAME";
    public string TagProtected => IsRu ? "ЗАЩИТА" : "SAFE";

    // Toggles
    public string AutoFreezeToggle => IsRu ? "Автоматический буст при запуске игры" : "Auto-boost when a game runs";
    public string AltTabToggle => IsRu ? "Мгновенно возвращать всё при Alt+Tab (<5 мс)" : "Instant resume on Alt+Tab (<5ms)";
    public string TrimRamToggle => IsRu ? "Сжимать RAM при усыплении (EmptyWorkingSet)" : "Trim standby RAM (EmptyWorkingSet)";
    public string GamePriorityToggle => IsRu ? "Повышать CPU-приоритет активной игры" : "Boost active game CPU priority";
    public string HighPriorityToggle => IsRu ? "Использовать высокий приоритет (High вместо AboveNormal)" : "Use High priority class (instead of AboveNormal)";
    public string SoftThrottleToggle => IsRu ? "Мягкий EcoQoS для Discord / Telegram / Spotify" : "Soft EcoQoS throttle for Discord / Spotify / OBS";
    public string IoPageToggle => IsRu ? "Понижать приоритет диска (I/O) и памяти фона (убирает фризы)" : "Lower background Disk I/O & Memory Page Priority (reduces stutters)";
    public string TimerResToggle => IsRu ? "Таймер Windows 1 мс на время игры (плавный frametime)" : "1 ms Windows timer resolution while gaming (smoother frametimes)";
    public string PowerPlanToggle => IsRu ? "Включать «Высокая производительность» питания на время игры" : "Switch Power Plan to High Performance while gaming";
    public string StartupToggle => IsRu ? "Запускать вместе с Windows" : "Launch on Windows startup";
    public string MinimizeTrayToggle => IsRu ? "Сворачивать в трей при нажатии ×" : "Minimize to tray on close (×)";

    // Presets & Lists
    public string PresetsHeader => IsRu ? "Категории фоновых приложений" : "Background App Presets";
    public string PresetsSub => IsRu
        ? "Тяжёлые приложения ставятся на паузу без закрытия вкладок, а связь и музыка переходят в мягкий EcoQoS"
        : "Heavy apps pause cleanly without closing tabs; voice & music switch to non-blocking EcoQoS";
    public string CustomFreezeHeader => IsRu ? "Свои процессы для заморозки" : "Custom Hard-Freeze (.exe)";
    public string CustomSoftHeader => IsRu ? "Свои процессы для EcoQoS (без заморозки)" : "Custom Soft-Throttle (.exe)";
    public string WhitelistHeader => IsRu ? "Белый список (не трогать)" : "Whitelist (Never Touch)";

    public string GamesHeader => IsRu ? "Распознаваемые игры" : "Recognized Games";
    public string GamesCountFormat => IsRu ? "В списке: {0} игр" : "{0} tracked games";
    public string AllCategories => IsRu ? "Все категории" : "All Categories";
    public string PickRunningBtn => IsRu ? "+ Выбрать запущенный процесс" : "+ Pick Running App";
    public string AddBtn => IsRu ? "Добавить" : "Add";
    public string RemoveBtn => IsRu ? "Удалить" : "Remove";

    public string BoostHeader => IsRu ? "Тонкие настройки производительности Windows" : "Windows Gaming Performance Settings";
    public string BoostSub => IsRu
        ? "Все изменения полностью обратимы: возвращаются назад при Alt+Tab, выходе из игры или закрытии программы."
        : "Every optimization is 100% temporary and automatically reverted on Alt+Tab, game exit, or app shutdown.";

    public string ActivityProcessesHeader => IsRu ? "Активно оптимизированные процессы" : "Currently Controlled Processes";
    public string ActivityLogHeader => IsRu ? "Журнал событий" : "Activity Log";
    public string NoControlledProcesses => IsRu
        ? "Сейчас ни один процесс не заморожен и не ограничен"
        : "No processes are currently suspended or throttled";

    public string TrayOpen => IsRu ? "Открыть GameFreeze" : "Open GameFreeze";
    public string TrayToggleManual => IsRu ? "Переключить буст (Ctrl+Shift+F12)" : "Toggle Boost (Ctrl+Shift+F12)";
    public string TrayResumeExit => IsRu ? "Восстановить всё и выйти" : "Restore All & Exit";

    public string SafetyBannerFormat => IsRu
        ? "Безопасно для античитов и Windows (ядро, audiodg, winws/zapret, активная игра защищены). Собственное потребление: {0:0.#} МБ."
        : "Anti-cheat & OS safe (kernel, audio, winws/zapret, active game protected). Self footprint: {0:0.#} MB.";

    public string PickerAddGame => IsRu ? "Добавить как игру" : "Add as Game";
    public string PickerAddFreeze => IsRu ? "Замораживать (фон)" : "Add to Freeze";
    public string PickerAddSoft => IsRu ? "В мягкий EcoQoS" : "Add to EcoQoS";
    public string PickerAddWhitelist => IsRu ? "В белый список" : "Add to Whitelist";

    public string ModeLabel(EngineMode mode) => mode switch
    {
        EngineMode.Freezing => ModeFreezing,
        EngineMode.PausedOnAltTab => ModeAltTab,
        EngineMode.ManualFreeze => ModeManual,
        EngineMode.Disabled => ModeDisabled,
        _ => ModeIdle
    };
}
