using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using GameFreeze.App.Assets;
using GameFreeze.App.Localization;
using GameFreeze.Core.Models;
using GameFreeze.Core.Native;
using GameFreeze.Core.Services;

namespace GameFreeze.App;

public sealed record ControlledProcessRow(
    int Pid,
    string Name,
    string ModeTag,
    string DetailText,
    string ResumeLabel,
    System.Windows.Media.Brush BadgeBrush);

public sealed record RadarRowItem(
    string ProcessName,
    string TitleText,
    string SubtitleText,
    string TagText,
    Visibility TagVisibility,
    System.Windows.Media.Brush TagBg,
    System.Windows.Media.Brush CardBg,
    System.Windows.Media.Brush CardBorder,
    bool CanModify,
    string TrimLabel,
    string FreezeLabel,
    string CloseLabel,
    string HideLabel);

public sealed record GameListDisplayItem(
    string ProcessName,
    string DisplayText,
    string Category)
{
    public override string ToString() => DisplayText;
}

public partial class MainWindow : Window
{
    private const int DwmwaUseImmersiveDarkMode = 20;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int attrValue, int attrSize);

    private readonly GameFreezeEngine _engine;
    private readonly ConfigStore _configStore;
    private readonly Action<FreezeConfig> _onConfigSaved;
    private readonly Dictionary<string, System.Windows.Controls.CheckBox> _presetBoxes = new(StringComparer.OrdinalIgnoreCase);

    private FreezeConfig _config;
    private UiStrings _strings;
    private bool _suppressEvents;
    private bool _hideLogUntilNew;
    private int _lastSeenEventCount;

    public MainWindow(
        GameFreezeEngine engine,
        ConfigStore configStore,
        Action<FreezeConfig> onConfigSaved)
    {
        InitializeComponent();
        _engine = engine;
        _configStore = configStore;
        _onConfigSaved = onConfigSaved;
        _config = _engine.Config;
        _strings = new UiStrings(_config.Language);

        Icon = IconFactory.CreateWindowImageSource();
        SourceInitialized += (_, _) => EnableDarkTitleBar();

        LoadConfigIntoUi();
        ApplyLocalization();
    }

    private void EnableDarkTitleBar()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == nint.Zero)
        {
            return;
        }

        var useDark = 1;
        _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref useDark, sizeof(int));
    }

    public void ApplySnapshot(FreezeStatusSnapshot snapshot)
    {
        var activeBrush = snapshot.Mode switch
        {
            EngineMode.Freezing or EngineMode.ManualFreeze => FindResource("AccentCyan") as System.Windows.Media.Brush,
            EngineMode.PausedOnAltTab => FindResource("AccentAmber") as System.Windows.Media.Brush,
            EngineMode.Disabled => FindResource("AccentDanger") as System.Windows.Media.Brush,
            _ => FindResource("AccentGreen") as System.Windows.Media.Brush
        };

        ModeBadgeText.Text = _strings.ModeLabel(snapshot.Mode);
        if (activeBrush is not null)
        {
            ModeBadgeText.Foreground = activeBrush;
            ModeBadge.BorderBrush = activeBrush;
        }

        if (snapshot.ActiveGameName is not null)
        {
            var gameMeta = PresetCatalog.PopularGames.FirstOrDefault(g =>
                g.ProcessName.Equals(snapshot.ActiveGameName, StringComparison.OrdinalIgnoreCase));
            var friendly = gameMeta is not null ? $"{gameMeta.DisplayName} ({snapshot.ActiveGameName}.exe)" : snapshot.ActiveGameName;
            ActiveGameValue.Text = $"{friendly} • PID {snapshot.ActiveGamePid}";
            ActiveGameSub.Text = snapshot.IsGameForeground ? _strings.ForegroundBadge : _strings.BackgroundBadge;
            ActiveGameSub.Foreground = (System.Windows.Media.Brush)FindResource(snapshot.IsGameForeground ? "AccentGreen" : "AccentAmber");
        }
        else
        {
            ActiveGameValue.Text = _strings.NoGameDetected;
            ActiveGameSub.Text = string.Empty;
        }

        var boosts = new List<string>();
        if (snapshot.IsGameBoosted) boosts.Add(_strings.IsRu ? "CPU Буст" : "CPU Boost");
        if (snapshot.IsTimerBoostActive) boosts.Add("1ms Timer");
        if (snapshot.IsHighPerfPowerActive) boosts.Add(_strings.IsRu ? "Макс. питание" : "High Power");
        if (snapshot.ThrottledProcesses.Count > 0) boosts.Add($"EcoQoS ×{snapshot.ThrottledProcesses.Count}");
        BoostChipsText.Text = string.Join("  •  ", boosts);

        FrozenCountValue.Text = $"{snapshot.FrozenProcesses.Count} / {snapshot.ThrottledProcesses.Count}";
        FreedRamValue.Text = $"+{snapshot.CumulativeSessionFreedMb:0.#} MB";
        LiveSavedText.Text = string.Format(_strings.LiveSavedFormat, snapshot.LiveSavedMb);

        SystemRamValue.Text = $"{snapshot.SystemTelemetry.AvailableRamGb:0.#} GB";
        SystemStatsSubText.Text = string.Format(
            _strings.SystemStatsFormat,
            snapshot.SystemTelemetry.TotalRamGb,
            snapshot.SystemTelemetry.SystemCpuPercent);

        SafetyBanner.Text = string.Format(_strings.SafetyBannerFormat, snapshot.SystemTelemetry.SelfRamMb);

        ManualFreezeBtn.Content = _engine.IsManualFreezeActive
            ? _strings.BtnResumeAll
            : _strings.BtnManualFreeze;

        var radarRows = BuildRadarRows(snapshot.TopResourceApps);
        DashTopHogsList.ItemsSource = radarRows.Take(5).ToList();
        FullRadarList.ItemsSource = radarRows;

        var freezeBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(2, 132, 199));
        var softBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(124, 58, 237));
        var rows = new List<ControlledProcessRow>(snapshot.FrozenProcesses.Count + snapshot.ThrottledProcesses.Count);

        foreach (var f in snapshot.FrozenProcesses)
        {
            rows.Add(new ControlledProcessRow(
                f.Pid,
                $"{f.Name}.exe",
                "FROZEN",
                $"PID {f.Pid}  •  Trim: {f.FreedMb:0.#} MB  •  WS: {f.WorkingSetBeforeMb:0.#} MB",
                _strings.BtnResumeOne,
                freezeBrush));
        }

        foreach (var t in snapshot.ThrottledProcesses)
        {
            rows.Add(new ControlledProcessRow(
                t.Pid,
                $"{t.Name}.exe",
                "ECOQOS",
                $"PID {t.Pid}  •  Trim: {t.FreedMb:0.#} MB  •  WS: {t.WorkingSetBeforeMb:0.#} MB",
                _strings.BtnResumeOne,
                softBrush));
        }

        ControlledProcessList.ItemsSource = rows;
        NoControlledText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        if (_hideLogUntilNew && snapshot.RecentEvents.Count <= _lastSeenEventCount)
        {
            EventLogListBox.ItemsSource = Array.Empty<string>();
        }
        else
        {
            _hideLogUntilNew = false;
            _lastSeenEventCount = snapshot.RecentEvents.Count;
            EventLogListBox.ItemsSource = snapshot.RecentEvents;
        }
    }

    private List<RadarRowItem> BuildRadarRows(IReadOnlyList<GroupedAppMetric> apps)
    {
        var list = new List<RadarRowItem>(apps.Count);
        foreach (var app in apps)
        {
            var instancesLabel = app.InstanceCount > 1 ? $" ({app.InstanceCount}x)" : string.Empty;
            var title = $"{app.ProcessName}.exe{instancesLabel}  —  {app.TotalRamMb:0.#} MB  •  CPU {app.CpuPercent:0.#}%";

            var (tag, tagColor) = app.ControlState switch
            {
                AppControlState.ActiveGame => (_strings.TagGame, System.Windows.Media.Color.FromRgb(5, 150, 105)),
                AppControlState.Frozen => (_strings.TagFrozen, System.Windows.Media.Color.FromRgb(2, 132, 199)),
                AppControlState.SoftEcoQoS => (_strings.TagEco, System.Windows.Media.Color.FromRgb(124, 58, 237)),
                AppControlState.Protected => (_strings.TagProtected, System.Windows.Media.Color.FromRgb(51, 65, 85)),
                _ when app.IsBloat && app.SafeToAutoClose => (_strings.TagBloat, System.Windows.Media.Color.FromRgb(220, 38, 38)),
                _ when app.IsHeavy => (_strings.TagHeavy, System.Windows.Media.Color.FromRgb(217, 119, 6)),
                _ => (string.Empty, System.Windows.Media.Color.FromRgb(51, 65, 85))
            };

            var bg = app.IsBloat && app.SafeToAutoClose
                ? System.Windows.Media.Color.FromRgb(32, 19, 24)
                : (app.IsHeavy ? System.Windows.Media.Color.FromRgb(30, 26, 19) : System.Windows.Media.Color.FromRgb(20, 25, 37));
            var border = app.IsBloat && app.SafeToAutoClose
                ? System.Windows.Media.Color.FromRgb(153, 27, 27)
                : (app.IsHeavy ? System.Windows.Media.Color.FromRgb(146, 64, 14) : System.Windows.Media.Color.FromRgb(37, 46, 66));

            var canModify = app.ControlState is not AppControlState.Protected and not AppControlState.ActiveGame;
            list.Add(new RadarRowItem(
                app.ProcessName,
                title,
                app.HintText,
                tag,
                string.IsNullOrEmpty(tag) ? Visibility.Collapsed : Visibility.Visible,
                new SolidColorBrush(tagColor),
                new SolidColorBrush(bg),
                new SolidColorBrush(border),
                canModify,
                _strings.ActionTrim,
                _strings.ActionFreeze,
                _strings.ActionClose,
                _strings.ActionHide));
        }

        return list;
    }

    private void LoadConfigIntoUi()
    {
        _suppressEvents = true;

        ChkAutoFreeze.IsChecked = _config.AutoFreezeEnabled;
        ChkAltTab.IsChecked = _config.ResumeOnAltTab;
        ChkTrimRam.IsChecked = _config.TrimMemoryOnFreeze;
        ChkGamePriority.IsChecked = _config.BoostGamePriority;
        ChkHighPriority.IsChecked = _config.UseHighPriorityClass;
        ChkSoftThrottle.IsChecked = _config.EnableSoftThrottle;
        ChkIoPage.IsChecked = _config.EnableIoAndPageThrottle;
        ChkTimerRes.IsChecked = _config.EnableTimerResolutionBoost;
        ChkPowerPlan.IsChecked = _config.SwitchHighPerfPowerPlan;
        ChkStartup.IsChecked = _config.StartWithWindows;
        ChkMinTray.IsChecked = _config.MinimizeToTrayOnClose;

        SyncDashboardQuickSwitches();
        PopulateGameCategories();
        RefreshProcessListBoxes();
        BuildPresetCheckboxes();

        _suppressEvents = false;
    }

    private void SyncDashboardQuickSwitches()
    {
        ChkDashAutoFreeze.IsChecked = ChkAutoFreeze.IsChecked;
        ChkDashAltTab.IsChecked = ChkAltTab.IsChecked;
        ChkDashSoft.IsChecked = ChkSoftThrottle.IsChecked;
        ChkDashPriority.IsChecked = ChkGamePriority.IsChecked;
        ChkDashPowerPlan.IsChecked = ChkPowerPlan.IsChecked;
    }

    private void PopulateGameCategories()
    {
        var prev = GameCategoryCombo.SelectedItem as string;
        var categories = new List<string> { _strings.AllCategories };
        categories.AddRange(PresetCatalog.PopularGames.Select(g => g.Category).Distinct());
        categories.Add("Custom");
        GameCategoryCombo.ItemsSource = categories;
        GameCategoryCombo.SelectedIndex = prev is not null && categories.Contains(prev) ? categories.IndexOf(prev) : 0;
    }

    private void BuildPresetCheckboxes()
    {
        PresetsPanel.Children.Clear();
        _presetBoxes.Clear();
        var enabled = new HashSet<string>(_config.EnabledPresetIds, StringComparer.OrdinalIgnoreCase);

        foreach (var group in PresetCatalog.BackgroundPresets)
        {
            var card = new Border
            {
                Background = (System.Windows.Media.Brush)FindResource("BgCard"),
                BorderBrush = (System.Windows.Media.Brush)FindResource("BorderSubtle"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(0, 0, 0, 10)
            };

            var title = _strings.IsRu ? group.NameRu : group.NameEn;
            var desc = _strings.IsRu ? group.DescriptionRu : group.DescriptionEn;
            var badgeText = group.IsSoftThrottleGroup ? "EcoQoS" : "Freeze";

            var cb = new System.Windows.Controls.CheckBox
            {
                Style = (Style)FindResource("ToggleSwitch"),
                IsChecked = enabled.Contains(group.Id),
                Content = new StackPanel
                {
                    Children =
                    {
                        new StackPanel
                        {
                            Orientation = System.Windows.Controls.Orientation.Horizontal,
                            Children =
                            {
                                new TextBlock
                                {
                                    Text = title,
                                    FontSize = 13.5,
                                    FontWeight = FontWeights.SemiBold,
                                    Foreground = (System.Windows.Media.Brush)FindResource("TextPrimary")
                                },
                                new Border
                                {
                                    Background = new SolidColorBrush(group.IsSoftThrottleGroup
                                        ? System.Windows.Media.Color.FromRgb(49, 34, 82)
                                        : System.Windows.Media.Color.FromRgb(22, 34, 53)),
                                    CornerRadius = new CornerRadius(5),
                                    Padding = new Thickness(6, 1, 6, 1),
                                    Margin = new Thickness(8, 0, 0, 0),
                                    Child = new TextBlock
                                    {
                                        Text = badgeText,
                                        FontSize = 10.5,
                                        FontWeight = FontWeights.Bold,
                                        Foreground = (System.Windows.Media.Brush)FindResource(group.IsSoftThrottleGroup ? "AccentPurple" : "AccentCyan")
                                    }
                                }
                            }
                        },
                        new TextBlock
                        {
                            Text = desc,
                            FontSize = 11.5,
                            Foreground = (System.Windows.Media.Brush)FindResource("TextSecondary"),
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 3, 0, 0)
                        }
                    }
                }
            };
            cb.Checked += OnBoostOptionChanged;
            cb.Unchecked += OnBoostOptionChanged;
            _presetBoxes[group.Id] = cb;
            card.Child = cb;
            PresetsPanel.Children.Add(card);
        }
    }

    private void ApplyLocalization()
    {
        _strings = new UiStrings(_config.Language);

        NavDashboard.Content = _strings.NavDashboard;
        NavRadar.Content = _strings.NavRadar;
        NavPresets.Content = _strings.NavPresets;
        NavGames.Content = _strings.NavGames;
        NavBoost.Content = _strings.NavBoost;
        NavActivity.Content = _strings.NavActivity;

        SubtitleText.Text = _strings.Subtitle;
        ActiveGameLabel.Text = _strings.ActiveGameLabel;
        FrozenCountLabel.Text = _strings.FrozenCountLabel;
        FreedRamLabel.Text = _strings.FreedRamLabel;
        SystemRamLabel.Text = _strings.SystemRamLabel;

        CleanRamBtn.Content = _strings.BtnCleanRam;
        CloseBloatBtn.Content = _strings.BtnCloseBloat;
        RadarCleanRamBtn.Content = _strings.BtnCleanRam;
        RadarCloseBloatBtn.Content = _strings.BtnCloseBloat;
        RadarUnhideBtn.Content = _strings.ResetHiddenBtn;
        DashTopHogsHeader.Text = _strings.DashTopHogsHeader;
        RadarHeader.Text = _strings.RadarHeader;
        RadarSub.Text = _strings.RadarSub;

        ChkDashAutoFreeze.Content = _strings.AutoFreezeToggle;
        ChkDashAltTab.Content = _strings.AltTabToggle;
        ChkDashSoft.Content = _strings.SoftThrottleToggle;
        ChkDashPriority.Content = _strings.GamePriorityToggle;
        ChkDashPowerPlan.Content = _strings.PowerPlanToggle;

        ChkAutoFreeze.Content = _strings.AutoFreezeToggle;
        ChkAltTab.Content = _strings.AltTabToggle;
        ChkTrimRam.Content = _strings.TrimRamToggle;
        ChkGamePriority.Content = _strings.GamePriorityToggle;
        ChkHighPriority.Content = _strings.HighPriorityToggle;
        ChkSoftThrottle.Content = _strings.SoftThrottleToggle;
        ChkIoPage.Content = _strings.IoPageToggle;
        ChkTimerRes.Content = _strings.TimerResToggle;
        ChkPowerPlan.Content = _strings.PowerPlanToggle;
        ChkStartup.Content = _strings.StartupToggle;
        ChkMinTray.Content = _strings.MinimizeTrayToggle;

        PresetsHeader.Text = _strings.PresetsHeader;
        PresetsSub.Text = _strings.PresetsSub;
        CustomFreezeHeader.Text = _strings.CustomFreezeHeader;
        CustomSoftHeader.Text = _strings.CustomSoftHeader;
        WhitelistHeader.Text = _strings.WhitelistHeader;

        GamesHeader.Text = _strings.GamesHeader;
        PickRunningBtn.Content = _strings.PickRunningBtn;
        BoostHeader.Text = _strings.BoostHeader;
        BoostSub.Text = _strings.BoostSub;

        ActivityProcessesHeader.Text = _strings.ActivityProcessesHeader;
        ActivityLogHeader.Text = _strings.ActivityLogHeader;
        NoControlledText.Text = _strings.NoControlledProcesses;
        ClearLogBtn.Content = _strings.ClearLogBtn;
        ResumeAllBtn.Content = _strings.BtnResumeAll;

        foreach (var btn in new[] { AddCustomBtn, AddSoftBtn, AddWhitelistBtn, AddGameBtn })
        {
            btn.Content = _strings.AddBtn;
        }
        foreach (var btn in new[] { RemoveCustomBtn, RemoveSoftBtn, RemoveWhitelistBtn, RemoveGameBtn })
        {
            btn.Content = _strings.RemoveBtn;
        }

        _suppressEvents = true;
        PopulateGameCategories();
        BuildPresetCheckboxes();
        RefreshProcessListBoxes();
        _suppressEvents = false;

        ApplySnapshot(_engine.Tick());
    }

    private void RefreshProcessListBoxes()
    {
        CustomFreezeList.ItemsSource = _config.CustomFreezeProcesses.ToList();
        CustomSoftList.ItemsSource = _config.CustomSoftThrottleProcesses.ToList();
        WhitelistBox.ItemsSource = _config.WhitelistProcesses.ToList();
        RefreshFilteredGamesList();
    }

    private void RefreshFilteredGamesList()
    {
        var query = (GameSearchInput.Text ?? string.Empty).Trim();
        var selectedCategory = GameCategoryCombo.SelectedItem as string;
        var filterCategory = !string.IsNullOrEmpty(selectedCategory)
            && !string.Equals(selectedCategory, _strings.AllCategories, StringComparison.Ordinal);

        var catalogByProc = PresetCatalog.PopularGames.ToDictionary(g => g.ProcessName, StringComparer.OrdinalIgnoreCase);
        var items = new List<GameListDisplayItem>(_config.GameProcesses.Count);

        foreach (var proc in _config.GameProcesses)
        {
            var norm = PresetCatalog.NormalizeProcessName(proc);
            if (norm.Length == 0) continue;

            var def = catalogByProc.GetValueOrDefault(norm);
            var displayName = def?.DisplayName ?? norm;
            var category = def?.Category ?? "Custom";

            if (filterCategory && !string.Equals(category, selectedCategory, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (query.Length > 0
                && !norm.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !displayName.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            items.Add(new GameListDisplayItem(proc, $"{displayName}  —  {norm}.exe   [{category}]", category));
        }

        GamesList.ItemsSource = items;
        GamesCountBadge.Text = string.Format(_strings.GamesCountFormat, _config.GameProcesses.Count);
    }

    private void SaveCurrentOptions()
    {
        _config.AutoFreezeEnabled = ChkAutoFreeze.IsChecked == true;
        _config.ResumeOnAltTab = ChkAltTab.IsChecked == true;
        _config.TrimMemoryOnFreeze = ChkTrimRam.IsChecked == true;
        _config.BoostGamePriority = ChkGamePriority.IsChecked == true;
        _config.UseHighPriorityClass = ChkHighPriority.IsChecked == true;
        _config.EnableSoftThrottle = ChkSoftThrottle.IsChecked == true;
        _config.EnableIoAndPageThrottle = ChkIoPage.IsChecked == true;
        _config.EnableTimerResolutionBoost = ChkTimerRes.IsChecked == true;
        _config.SwitchHighPerfPowerPlan = ChkPowerPlan.IsChecked == true;
        _config.StartWithWindows = ChkStartup.IsChecked == true;
        _config.MinimizeToTrayOnClose = ChkMinTray.IsChecked == true;
        _config.EnabledPresetIds = _presetBoxes
            .Where(kv => kv.Value.IsChecked == true)
            .Select(kv => kv.Key)
            .ToList();

        _configStore.Save(_config);
        _onConfigSaved(_config);
    }

    private void AddProcessToList(System.Windows.Controls.TextBox input, List<string> targetList)
    {
        var norm = PresetCatalog.NormalizeProcessName(input.Text);
        if (norm.Length == 0) return;

        if (!targetList.Any(x => PresetCatalog.NormalizeProcessName(x) == norm))
        {
            targetList.Add(norm);
            input.Clear();
            RefreshProcessListBoxes();
            SaveCurrentOptions();
        }
    }

    private void RemoveSelectedFromList(System.Windows.Controls.ListBox box, List<string> targetList)
    {
        string? name = box.SelectedItem switch
        {
            GameListDisplayItem g => g.ProcessName,
            string s => s,
            _ => null
        };
        if (name is null) return;

        targetList.RemoveAll(x => PresetCatalog.NormalizeProcessName(x) == PresetCatalog.NormalizeProcessName(name));
        RefreshProcessListBoxes();
        SaveCurrentOptions();
    }

    private void OnNavChanged(object sender, RoutedEventArgs e)
    {
        if (PageDashboard is null) return;

        PageDashboard.Visibility = NavDashboard.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageRadar.Visibility = NavRadar.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PagePresets.Visibility = NavPresets.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageGames.Visibility = NavGames.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageBoost.Visibility = NavBoost.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageActivity.Visibility = NavActivity.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnDashOptionChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressEvents) return;
        _suppressEvents = true;
        ChkAutoFreeze.IsChecked = ChkDashAutoFreeze.IsChecked;
        ChkAltTab.IsChecked = ChkDashAltTab.IsChecked;
        ChkSoftThrottle.IsChecked = ChkDashSoft.IsChecked;
        ChkGamePriority.IsChecked = ChkDashPriority.IsChecked;
        ChkPowerPlan.IsChecked = ChkDashPowerPlan.IsChecked;
        _suppressEvents = false;
        SaveCurrentOptions();
    }

    private void OnBoostOptionChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressEvents) return;
        _suppressEvents = true;
        SyncDashboardQuickSwitches();
        _suppressEvents = false;
        SaveCurrentOptions();
    }

    private void OnGameFilterChanged(object sender, EventArgs e)
    {
        if (_suppressEvents) return;
        RefreshFilteredGamesList();
    }

    private void OnToggleLanguage(object sender, RoutedEventArgs e)
    {
        _config.Language = _strings.IsRu ? "en" : "ru";
        _configStore.Save(_config);
        ApplyLocalization();
        _onConfigSaved(_config);
    }

    private void OnManualFreezeClick(object sender, RoutedEventArgs e) => ApplySnapshot(_engine.ToggleManualFreeze());
    private void OnCleanRamNowClick(object sender, RoutedEventArgs e) => ApplySnapshot(_engine.CleanAllBackgroundRamNow());
    private void OnCloseBloatNowClick(object sender, RoutedEventArgs e) => ApplySnapshot(_engine.CloseSafeBloatNow());
    private void OnResumeAllClick(object sender, RoutedEventArgs e) => ApplySnapshot(_engine.ResumeAll("Restored all by user"));

    private void OnRadarTrimClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string app })
        {
            ApplySnapshot(_engine.TrimAppByName(app));
        }
    }

    private void OnRadarFreezeClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string app })
        {
            var snap = _engine.FreezeAppNowByName(app);
            _configStore.Save(_config);
            RefreshProcessListBoxes();
            ApplySnapshot(snap);
        }
    }

    private void OnRadarCloseClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string app })
        {
            ApplySnapshot(_engine.CloseAppByName(app));
        }
    }

    private void OnRadarHideClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string app })
        {
            var norm = PresetCatalog.NormalizeProcessName(app);
            if (norm.Length > 0 && !_config.HiddenFromRadarProcesses.Contains(norm, StringComparer.OrdinalIgnoreCase))
            {
                _config.HiddenFromRadarProcesses.Add(norm);
                SaveCurrentOptions();
            }
        }
    }

    private void OnRadarUnhideAllClick(object sender, RoutedEventArgs e)
    {
        if (_config.HiddenFromRadarProcesses.Count > 0)
        {
            _config.HiddenFromRadarProcesses.Clear();
            SaveCurrentOptions();
        }
    }

    private void OnResumeSingleProcessClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: int pid })
        {
            ApplySnapshot(_engine.ResumeSingleProcess(pid));
        }
    }

    private void OnClearLogClick(object sender, RoutedEventArgs e)
    {
        _hideLogUntilNew = true;
        EventLogListBox.ItemsSource = Array.Empty<string>();
    }

    private void OnAddCustomClick(object sender, RoutedEventArgs e) => AddProcessToList(CustomFreezeInput, _config.CustomFreezeProcesses);
    private void OnRemoveCustomClick(object sender, RoutedEventArgs e) => RemoveSelectedFromList(CustomFreezeList, _config.CustomFreezeProcesses);
    private void OnAddSoftClick(object sender, RoutedEventArgs e) => AddProcessToList(CustomSoftInput, _config.CustomSoftThrottleProcesses);
    private void OnRemoveSoftClick(object sender, RoutedEventArgs e) => RemoveSelectedFromList(CustomSoftList, _config.CustomSoftThrottleProcesses);
    private void OnAddWhitelistClick(object sender, RoutedEventArgs e) => AddProcessToList(WhitelistInput, _config.WhitelistProcesses);
    private void OnRemoveWhitelistClick(object sender, RoutedEventArgs e) => RemoveSelectedFromList(WhitelistBox, _config.WhitelistProcesses);
    private void OnAddGameClick(object sender, RoutedEventArgs e) => AddProcessToList(GameInput, _config.GameProcesses);
    private void OnRemoveGameClick(object sender, RoutedEventArgs e) => RemoveSelectedFromList(GamesList, _config.GameProcesses);

    private void OnPickRunningAppClick(object sender, RoutedEventArgs e)
    {
        var allProcs = new WinProcessControl()
            .GetRunningProcesses()
            .Where(p => !ProtectedProcesses.IsProtected(p.Pid, p.Name, Environment.ProcessId))
            .GroupBy(p => p.Name)
            .Select(g => new { Name = g.Key, TotalMb = Math.Round(g.Sum(x => x.WorkingSetBytes) / (1024.0 * 1024.0), 1) })
            .OrderByDescending(x => x.TotalMb)
            .Select(x => $"{x.Name}  ({x.TotalMb:0.#} MB)")
            .ToList();

        var dialog = new Window
        {
            Title = _strings.PickRunningBtn,
            Width = 440,
            Height = 480,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            Background = (System.Windows.Media.Brush)FindResource("BgPrimary")
        };

        var grid = new Grid { Margin = new Thickness(14) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var search = new System.Windows.Controls.TextBox
        {
            Style = (Style)FindResource("DarkTextBox"),
            Margin = new Thickness(0, 0, 0, 10)
        };
        var list = new System.Windows.Controls.ListBox
        {
            Style = (Style)FindResource("DarkListBox"),
            ItemsSource = allProcs
        };
        search.TextChanged += (_, _) =>
        {
            var q = search.Text.Trim();
            list.ItemsSource = q.Length == 0
                ? allProcs
                : allProcs.Where(x => x.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        };

        string? SelectedProc() => (list.SelectedItem as string)?.Split(' ')[0];

        var btnPanel = new WrapPanel { Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        void AddPickerAction(string label, Action<string> action)
        {
            var b = new System.Windows.Controls.Button
            {
                Content = label,
                Style = (Style)FindResource("SecondaryButton"),
                Margin = new Thickness(6, 4, 0, 0)
            };
            b.Click += (_, _) =>
            {
                if (SelectedProc() is { } proc)
                {
                    action(proc);
                    dialog.Close();
                }
            };
            btnPanel.Children.Add(b);
        }

        AddPickerAction(_strings.PickerAddGame, proc => { GameInput.Text = proc; AddProcessToList(GameInput, _config.GameProcesses); });
        AddPickerAction(_strings.PickerAddFreeze, proc => { CustomFreezeInput.Text = proc; AddProcessToList(CustomFreezeInput, _config.CustomFreezeProcesses); });
        AddPickerAction(_strings.PickerAddSoft, proc => { CustomSoftInput.Text = proc; AddProcessToList(CustomSoftInput, _config.CustomSoftThrottleProcesses); });
        AddPickerAction(_strings.PickerAddWhitelist, proc => { WhitelistInput.Text = proc; AddProcessToList(WhitelistInput, _config.WhitelistProcesses); });

        Grid.SetRow(search, 0);
        Grid.SetRow(list, 1);
        Grid.SetRow(btnPanel, 2);
        grid.Children.Add(search);
        grid.Children.Add(list);
        grid.Children.Add(btnPanel);
        dialog.Content = grid;
        dialog.ShowDialog();
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (System.Windows.Application.Current is App app && app.ShouldMinimizeToTrayOnClose())
        {
            e.Cancel = true;
            Hide();
        }
    }
}
