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

    // Sidebar section titles & navigation
    public string NavSectionMain => IsRu ? "БУСТЕР И ФОН" : "BOOSTER & RAM";
    public string NavSectionSystem => IsRu ? "СИСТЕМА И ЗАЩИТА" : "DISK & SECURITY";
    public string NavSectionConfig => IsRu ? "НАСТРОЙКИ" : "CONFIGURATION";

    public string NavDashboard => IsRu ? "Главная" : "Dashboard";
    public string NavRadar => IsRu ? "Пожиратели и хлам" : "Hogs & Bloat";
    public string NavAppSizes => IsRu ? "Вес приложений" : "App Disk Sizes";
    public string NavSecurity => IsRu ? "Антивирус-Щит" : "Threat Shield";
    public string NavPresets => IsRu ? "Фон и пресеты" : "Background Apps";
    public string NavGames => IsRu ? "Игры (200+)" : "Games (200+)";
    public string NavBoost => IsRu ? "Оптимизация FPS" : "FPS Boost";
    public string NavActivity => IsRu ? "Процессы и лог" : "Processes & Log";

    public string Subtitle => IsRu
        ? "Игровой ускоритель, контроль RAM, анализ веса программ и базовый антивирусный щит Windows"
        : "Game booster, real-time RAM optimizer, app disk analyzer, and heuristic Windows threat shield";

    // Hero & Metrics
    public string ActiveGameLabel => IsRu ? "Активная игра" : "Active Game";
    public string NoGameDetected => IsRu ? "Ожидание запуска игры..." : "Waiting for a game...";
    public string ForegroundBadge => IsRu ? "В фокусе • Буст активен" : "Focused • Boost Active";
    public string BackgroundBadge => IsRu ? "Свёрнута (Alt+Tab)" : "Background (Alt+Tab)";
    public string FrozenCountLabel => IsRu ? "На паузе / EcoQoS" : "Frozen / EcoQoS";
    public string FreedRamLabel => IsRu ? "Освобождено RAM" : "RAM Saved Now";
    public string FreedBreakdownFormat => IsRu
        ? "удержано сейчас: {0:0.#} МБ  •  закрыто: {1:0.#} МБ"
        : "held now: {0:0.#} MB  •  closed bloat: {1:0.#} MB";
    public string SystemRamLabel => IsRu ? "Память и CPU системы" : "System Memory & CPU";
    public string SystemStatsFormat => IsRu ? "из {0:0.#} ГБ  •  CPU {1:0.#}%" : "of {0:0.#} GB  •  CPU {1:0.#}%";
    public string ShieldCleanBadge => IsRu ? "Щит: угроз нет" : "Shield: clean";
    public string ShieldWarnBadgeFormat => IsRu ? "Щит: {0} подозр." : "Shield: {0} alert(s)";

    public string ModeIdle => IsRu ? "Ожидание игры" : "Idle • Watching";
    public string ModeFreezing => IsRu ? "Игровой буст активен" : "Game Boost Active";
    public string ModeAltTab => IsRu ? "Пауза (Alt+Tab)" : "Paused (Alt+Tab)";
    public string ModeManual => IsRu ? "Ручной буст" : "Manual Boost";
    public string ModeDisabled => IsRu ? "Отключено" : "Disabled";

    // Global Alert Banner
    public string GlobalThreatBannerFormat => IsRu
        ? "Обнаружен подозрительный процесс ({0}) — ЭТО МОЖЕТ БЫТЬ ВИРУСОМ! Проверьте вкладку «Антивирус-Щит»."
        : "Suspicious process detected ({0}) — THIS MAY BE MALWARE! Inspect it in Threat Shield.";
    public string BtnOpenShield => IsRu ? "Открыть Щит" : "Open Shield";

    // Action Buttons
    public string BtnManualFreeze => IsRu ? "Буст сейчас (Ctrl+Shift+F12)" : "Boost Now (Ctrl+Shift+F12)";
    public string BtnCleanRam => IsRu ? "Очистить RAM" : "Clean RAM";
    public string BtnCloseBloat => IsRu ? "Закрыть хлам" : "Close Bloat";
    public string BtnResumeAll => IsRu ? "Восстановить всё" : "Restore All";
    public string BtnResumeOne => IsRu ? "Вернуть" : "Resume";
    public string ClearLogBtn => IsRu ? "Очистить лог" : "Clear Log";
    public string ResetHiddenBtn => IsRu ? "Показать скрытые" : "Unhide All";

    // Radar
    public string RadarHeader => IsRu ? "Самые требовательные приложения и лишний фон" : "Top Resource Hogs & Background Bloat";
    public string RadarSub => IsRu
        ? "Процессы сгруппированы по приложениям. В 1 клик можно сжать RAM, усыпить, закрыть хлам или скрыть."
        : "Grouped per app. Trim RAM, freeze, close useless bloat, or hide apps in 1 click.";
    public string DashTopHogsHeader => IsRu ? "Топ прожорливых приложений сейчас" : "Top Resource Consumers Right Now";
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

    // Page: App Disk Sizes
    public string AppSizesHeader => IsRu ? "Сколько весят программы и игры на диске" : "Installed Apps & Disk Footprint";
    public string AppSizesSub => IsRu
        ? "Показывает реальный размер установленных программ и игр на диске, а также сколько RAM они занимают прямо сейчас."
        : "Shows disk space used by installed programs and games alongside live RAM usage.";
    public string AppSizesSearchHint => IsRu ? "Поиск программы или папки..." : "Search app or folder...";
    public string AppSizesSortWeight => IsRu ? "Сначала самые тяжёлые (диск)" : "Largest on Disk First";
    public string AppSizesSortRam => IsRu ? "Работающие сейчас (RAM)" : "Highest Live RAM First";
    public string AppSizesSortName => IsRu ? "По алфавиту (А-Я)" : "By Name (A-Z)";
    public string AppSizesRefreshBtn => IsRu ? "Обновить веса" : "Rescan Sizes";
    public string AppSizesOpenSettingsBtn => IsRu ? "Удаление программ Windows" : "Windows Apps Settings";
    public string AppSizesScanningText => IsRu ? "Сканирование установленных программ и подсчёт веса папок..." : "Scanning installed apps and measuring folder sizes...";
    public string AppSizesSummaryFormat => IsRu ? "Найдено: {0} прогр.  •  Общий вес: {1:0.#} ГБ  •  Работает сейчас: {2}" : "Apps: {0}  •  Total disk size: {1:0.#} GB  •  Running now: {2}";
    public string AppSizesOpenFolderBtn => IsRu ? "Папка" : "Folder";
    public string AppSizesRunningTagFormat => IsRu ? "РАБОТАЕТ • {0:0.#} МБ" : "RUNNING • {0:0.#} MB";

    // Page: Threat Shield / Antivirus
    public string SecurityHeader => IsRu ? "Базовый Антивирус-Щит (Подозрительные процессы)" : "Basic Antivirus Shield (Threat Monitor)";
    public string SecuritySub => IsRu
        ? "Автоматически отслеживает подмену системных файлов Windows, маскировку (.pdf.exe), скрытые майнеры, неподписанные запуски из Temp/Public и опасную автозагрузку."
        : "Detects spoofed Windows binaries, double extensions (.pdf.exe), hidden miners, unsigned Temp/Public apps, and suspicious startup entries.";
    public string SecurityDisclaimer => IsRu
        ? "Важно: это эвристический инспектор. Красная или жёлтая метка означает: ЭТО МОЖЕТ БЫТЬ ВИРУСОМ! Проверьте путь и издателя перед удалением — самописные программы или моды без цифровой подписи можно добавить в доверенные."
        : "Note: This is a heuristic inspector. Red or amber warnings mean: THIS MAY BE MALWARE! Check path & publisher before deleting; unsigned homebrew tools or mods can be trusted.";
    public string SecurityAutoDetectToggle => IsRu ? "Автоопределение угроз в фоне (каждые 4 сек)" : "Auto-detect suspicious processes in background (every 4s)";
    public string SecurityScanNowBtn => IsRu ? "Быстрая проверка ПК сейчас" : "Quick Scan PC Now";
    public string SecuritySummaryCleanFormat => IsRu ? "Угроз не найдено • Проверено процессов: {0}  •  Автозагрузка: {1}" : "No threats found • Checked processes: {0}  •  Startup items: {1}";
    public string SecuritySummaryAlertFormat => IsRu ? "Найдено подозрений: {0} (высокий риск: {1}, средних: {2}) — это может быть вирусом!" : "Suspicious items: {0} (High: {1}, Medium: {2}) — may be malware!";
    public string SecurityCleanBanner => IsRu
        ? "Всё чисто: подозрительных процессов, скрытых майнеров и опасной автозагрузки не обнаружено."
        : "All clear: no suspicious processes, hidden miners, or risky startup entries found.";
    public string SecurityQuarantineHeader => IsRu ? "Карантин (изолированные файлы)" : "Quarantine (Isolated Files)";
    public string SecurityNoQuarantine => IsRu ? "Карантин пуст." : "Quarantine is empty.";
    public string TagThreatHigh => IsRu ? "ВЫСОКИЙ РИСК — МОЖЕТ БЫТЬ ВИРУСОМ!" : "HIGH RISK — MAY BE MALWARE!";
    public string TagThreatMedium => IsRu ? "ПОДОЗРИТЕЛЬНО — МОЖЕТ БЫТЬ ВИРУСОМ" : "SUSPICIOUS — MAY BE MALWARE";
    public string TagThreatLow => IsRu ? "ВНИМАНИЕ (БЕЗ ПОДПИСИ)" : "WARNING (UNSIGNED)";
    public string TagSignedOk => IsRu ? "Подписан" : "Signed";
    public string TagUnsigned => IsRu ? "БЕЗ ПОДПИСИ" : "UNSIGNED";
    public string BtnThreatKill => IsRu ? "Завершить" : "Terminate";
    public string BtnThreatQuarantine => IsRu ? "В карантин" : "Quarantine";
    public string BtnThreatTrust => IsRu ? "Доверять" : "Trust";
    public string BtnQuarantineRestore => IsRu ? "Восстановить" : "Restore";
    public string BtnQuarantineDelete => IsRu ? "Удалить" : "Delete";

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
    public string TrayThreatTitle => IsRu ? "GameFreeze Антивирус-Щит" : "GameFreeze Threat Shield";
    public string TrayThreatBalloonFormat => IsRu
        ? "Обнаружен подозрительный процесс: {0} — ЭТО МОЖЕТ БЫТЬ ВИРУСОМ! Нажмите, чтобы проверить."
        : "Suspicious process detected: {0} — THIS MAY BE MALWARE! Click to inspect.";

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
