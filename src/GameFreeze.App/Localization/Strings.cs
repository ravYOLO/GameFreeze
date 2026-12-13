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

    public string Subtitle => IsRu
        ? "Умное усыпление тяжёлого фона на время игры без закрытия вкладок"
        : "Smart background process suspender for gaming without losing browser tabs";

    public string ActiveGameLabel => IsRu ? "Активная игра" : "Active Game";
    public string NoGameDetected => IsRu ? "Игра не запущена" : "No game running";
    public string ForegroundBadge => IsRu ? "В фокусе" : "Foreground";
    public string BackgroundBadge => IsRu ? "Свёрнута (Alt+Tab)" : "Minimized (Alt+Tab)";
    public string FrozenCountLabel => IsRu ? "Заморожено процессов" : "Frozen Processes";
    public string FreedRamLabel => IsRu ? "Освобождено RAM (Trim)" : "Trimmed RAM";
    public string SuspendedFootprintFormat => IsRu ? "на паузе: {0:0.#} МБ" : "paused pool: {0:0.#} MB";

    public string ModeIdle => IsRu ? "Ожидание игры" : "Idle • Watching";
    public string ModeFreezing => IsRu ? "Активная заморозка" : "Freezing Active";
    public string ModeAltTab => IsRu ? "Пауза (Alt+Tab)" : "Paused (Alt+Tab)";
    public string ModeManual => IsRu ? "Ручная заморозка" : "Manual Freeze";
    public string ModeDisabled => IsRu ? "Авто-режим выкл." : "Auto-Freeze Off";

    public string AutoFreezeToggle => IsRu ? "Авто-заморозка при запуске игры" : "Auto-freeze when a game runs";
    public string AltTabToggle => IsRu ? "Мгновенно размораживать при Alt+Tab" : "Instant resume on Alt+Tab";
    public string TrimRamToggle => IsRu ? "Сбрасывать кэш RAM замороженных окон" : "Trim standby RAM on freeze";
    public string StartupToggle => IsRu ? "Запускать вместе с Windows" : "Launch on Windows startup";
    public string MinimizeTrayToggle => IsRu ? "Сворачивать в трей при закрытии (×)" : "Minimize to tray on close (×)";

    public string BtnManualFreeze => IsRu ? "Заморозить фон сейчас (Ctrl+Shift+F12)" : "Freeze Background Now (Ctrl+Shift+F12)";
    public string BtnResumeAll => IsRu ? "Разморозить все" : "Resume All";

    public string TabPresets => IsRu ? "Пресеты и фон" : "Presets & Targets";
    public string TabGames => IsRu ? "Мои игры" : "Games List";
    public string TabActivity => IsRu ? "Процессы и лог" : "Frozen & Log";

    public string PresetsHeader => IsRu
        ? "Выберите категории фоновых приложений для заморозки:"
        : "Choose background app categories to suspend while gaming:";
    public string CustomFreezeHeader => IsRu ? "Свои процессы для заморозки (.exe)" : "Custom Background Processes (.exe)";
    public string WhitelistHeader => IsRu ? "Белый список (никогда не морозить)" : "Whitelist (Never Freeze)";
    public string GamesHeader => IsRu ? "Процессы игр, запускающие заморозку" : "Tracked Game Processes";
    public string PickRunningBtn => IsRu ? "+ Выбрать из запущенных" : "+ Pick Running App";
    public string AddBtn => IsRu ? "Добавить" : "Add";
    public string RemoveBtn => IsRu ? "Удалить" : "Remove";

    public string TrayOpen => IsRu ? "Открыть GameFreeze" : "Open GameFreeze";
    public string TrayToggleManual => IsRu ? "Ручная заморозка (Ctrl+Shift+F12)" : "Toggle Manual Freeze (Ctrl+Shift+F12)";
    public string TrayResumeExit => IsRu ? "Разморозить всё и выйти" : "Resume All & Exit";

    public string SafetyBanner => IsRu
        ? "Безопасно для античитов и Windows: GameFreeze не меняет файлы игр и не трогает системные процессы, audiodg, winws/zapret и сам активный процесс игры."
        : "Anti-cheat & OS safe: never modifies game memory or freezes Windows system processes, audiodg, winws/zapret, or the active game itself.";

    public string ModeLabel(EngineMode mode) => mode switch
    {
        EngineMode.Freezing => ModeFreezing,
        EngineMode.PausedOnAltTab => ModeAltTab,
        EngineMode.ManualFreeze => ModeManual,
        EngineMode.Disabled => ModeDisabled,
        _ => ModeIdle
    };
}
