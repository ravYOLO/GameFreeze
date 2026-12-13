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
    public string NavPresets => IsRu ? "Фон и пресеты" : "Background Apps";
    public string NavGames => IsRu ? "Игры (200+)" : "Games (200+)";
    public string NavBoost => IsRu ? "Оптимизация FPS" : "FPS Boost";
    public string NavActivity => IsRu ? "Процессы и лог" : "Processes & Log";

    public string Subtitle => IsRu
        ? "Умный бустер: усыпляет хлам, снижает нагрузку на Discord/музыку (EcoQoS) и ускоряет игру"
        : "Smart game booster: suspends bloat, throttles keep-alive apps (EcoQoS), and boosts your active game";

    // Hero & Metrics
    public string ActiveGameLabel => IsRu ? "Активная игра" : "Active Game";
    public string NoGameDetected => IsRu ? "Ожидание запуска игры..." : "Waiting for a game...";
    public string ForegroundBadge => IsRu ? "В фокусе • Буст активен" : "Focused • Boost Active";
    public string BackgroundBadge => IsRu ? "Свёрнута (Alt+Tab)" : "Background (Alt+Tab)";
    public string FrozenCountLabel => IsRu ? "На паузе / EcoQoS" : "Frozen / EcoQoS";
    public string FreedRamLabel => IsRu ? "Освобождено RAM" : "Trimmed RAM";
    public string SuspendedFootprintFormat => IsRu ? "в усыплении: {0:0.#} МБ" : "paused pool: {0:0.#} MB";
    public string ActiveBoostsLabel => IsRu ? "Активные ускорения" : "Active Boosts";
    public string BoostNone => IsRu ? "Ожидание" : "Standby";

    public string ModeIdle => IsRu ? "Ожидание игры" : "Idle • Watching";
    public string ModeFreezing => IsRu ? "Игровой буст активен" : "Game Boost Active";
    public string ModeAltTab => IsRu ? "Пауза (Alt+Tab)" : "Paused (Alt+Tab)";
    public string ModeManual => IsRu ? "Ручной режим" : "Manual Boost";
    public string ModeDisabled => IsRu ? "Отключено" : "Disabled";

    // Toggles
    public string AutoFreezeToggle => IsRu ? "Автоматический буст при запуске игры" : "Auto-boost when a game runs";
    public string AltTabToggle => IsRu ? "Мгновенно возвращать всё при Alt+Tab" : "Instant resume on Alt+Tab (<5ms)";
    public string TrimRamToggle => IsRu ? "Сбрасывать кэш RAM замороженных окон" : "Trim standby RAM (EmptyWorkingSet)";
    public string GamePriorityToggle => IsRu ? "Повышать CPU-приоритет активной игры" : "Boost active game CPU priority";
    public string HighPriorityToggle => IsRu ? "Использовать высокий приоритет (High вместо AboveNormal)" : "Use High priority class (instead of AboveNormal)";
    public string SoftThrottleToggle => IsRu ? "Мягкий EcoQoS-режим для Discord / Telegram / Spotify" : "Soft EcoQoS throttle for Discord / Spotify / OBS";
    public string PowerPlanToggle => IsRu ? "Включать план «Высокая производительность» на время игры" : "Switch Windows Power Plan to High Performance while gaming";
    public string StartupToggle => IsRu ? "Запускать вместе с Windows" : "Launch on Windows startup";
    public string MinimizeTrayToggle => IsRu ? "Сворачивать в трей при нажатии ×" : "Minimize to tray on close (×)";

    public string BtnManualFreeze => IsRu ? "Активировать буст (Ctrl+Shift+F12)" : "Boost Now (Ctrl+Shift+F12)";
    public string BtnResumeAll => IsRu ? "Восстановить всё" : "Restore All";
    public string BtnResumeOne => IsRu ? "Вернуть" : "Resume";
    public string ClearLogBtn => IsRu ? "Очистить лог" : "Clear Log";

    // Presets & Lists
    public string PresetsHeader => IsRu
        ? "Категории фоновых приложений"
        : "Background App Presets";
    public string PresetsSub => IsRu
        ? "Тяжёлые приложения ставятся на паузу без закрытия вкладок, а связь/музыка переходят в мягкий EcoQoS"
        : "Heavy bloat is paused cleanly without closing tabs; voice & downloads use non-blocking EcoQoS";
    public string CustomFreezeHeader => IsRu ? "Свои процессы для заморозки" : "Custom Hard-Freeze (.exe)";
    public string CustomSoftHeader => IsRu ? "Свои процессы для EcoQoS (без заморозки)" : "Custom Soft-Throttle (.exe)";
    public string WhitelistHeader => IsRu ? "Белый список (не трогать)" : "Whitelist (Never Touch)";

    public string GamesHeader => IsRu ? "Распознаваемые игры" : "Recognized Games";
    public string GamesCountFormat => IsRu ? "В списке: {0} игр" : "{0} tracked games";
    public string SearchPlaceholder => IsRu ? "Поиск игры или .exe..." : "Search game or .exe...";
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

    public string SafetyBanner => IsRu
        ? "Безопасно для античитов и Windows: не модифицирует память игр и не трогает ядро Windows, звук (audiodg), zapret (winws) и активную игру."
        : "Anti-cheat & OS safe: never modifies game memory or pauses Windows core, audio (audiodg), zapret (winws), or the active game.";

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
