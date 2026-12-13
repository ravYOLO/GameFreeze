using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GameFreeze.App.Assets;
using GameFreeze.App.Localization;
using GameFreeze.Core.Models;
using GameFreeze.Core.Native;
using GameFreeze.Core.Services;

namespace GameFreeze.App;

public partial class MainWindow : Window
{
    private readonly GameFreezeEngine _engine;
    private readonly ConfigStore _configStore;
    private readonly Action<FreezeConfig> _onConfigSaved;
    private readonly Dictionary<string, System.Windows.Controls.CheckBox> _presetBoxes = new(StringComparer.OrdinalIgnoreCase);

    private FreezeConfig _config;
    private UiStrings _strings;
    private bool _suppressEvents;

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
        LoadConfigIntoUi();
        ApplyLocalization();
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
            ActiveGameValue.Text = $"{snapshot.ActiveGameName} (PID {snapshot.ActiveGamePid})";
            ActiveGameSub.Text = snapshot.IsGameForeground ? _strings.ForegroundBadge : _strings.BackgroundBadge;
        }
        else
        {
            ActiveGameValue.Text = _strings.NoGameDetected;
            ActiveGameSub.Text = string.Empty;
        }

        FrozenCountValue.Text = snapshot.FrozenProcesses.Count.ToString();
        FreedRamValue.Text = $"{snapshot.TotalFreedMb:0.#} MB";
        SuspendedFootprintText.Text = string.Format(_strings.SuspendedFootprintFormat, snapshot.TotalSuspendedWorkingSetMb);

        ManualFreezeBtn.Content = _engine.IsManualFreezeActive
            ? _strings.BtnResumeAll
            : _strings.BtnManualFreeze;

        FrozenListBox.ItemsSource = snapshot.FrozenProcesses
            .Select(f => $"{f.Name,-24} PID:{f.Pid,-7} Trim:{f.FreedMb,5:0.#}MB (WS:{f.WorkingSetBeforeMb,5:0.#}MB)")
            .ToList();
        EventLogListBox.ItemsSource = snapshot.RecentEvents;
    }

    private void LoadConfigIntoUi()
    {
        _suppressEvents = true;
        ChkAutoFreeze.IsChecked = _config.AutoFreezeEnabled;
        ChkAltTab.IsChecked = _config.ResumeOnAltTab;
        ChkTrimRam.IsChecked = _config.TrimMemoryOnFreeze;
        ChkStartup.IsChecked = _config.StartWithWindows;
        ChkMinTray.IsChecked = _config.MinimizeToTrayOnClose;

        RefreshProcessListBoxes();
        BuildPresetCheckboxes();
        _suppressEvents = false;
    }

    private void BuildPresetCheckboxes()
    {
        PresetsPanel.Children.Clear();
        _presetBoxes.Clear();
        var enabled = new HashSet<string>(_config.EnabledPresetIds, StringComparer.OrdinalIgnoreCase);

        foreach (var group in PresetCatalog.BackgroundPresets)
        {
            var cb = new System.Windows.Controls.CheckBox
            {
                Style = (Style)FindResource("ModernCheckBox"),
                IsChecked = enabled.Contains(group.Id),
                Margin = new Thickness(0, 0, 0, 10),
                Content = new StackPanel
                {
                    Children =
                    {
                        new TextBlock
                        {
                            Name = "Title",
                            Text = _strings.IsRu ? group.NameRu : group.NameEn,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = (System.Windows.Media.Brush)FindResource("TextPrimary")
                        },
                        new TextBlock
                        {
                            Name = "Desc",
                            Text = _strings.IsRu ? group.DescriptionRu : group.DescriptionEn,
                            FontSize = 11.5,
                            Foreground = (System.Windows.Media.Brush)FindResource("TextSecondary"),
                            TextWrapping = TextWrapping.Wrap
                        }
                    }
                }
            };
            cb.Checked += OnOptionChanged;
            cb.Unchecked += OnOptionChanged;
            _presetBoxes[group.Id] = cb;
            PresetsPanel.Children.Add(cb);
        }
    }

    private void ApplyLocalization()
    {
        _strings = new UiStrings(_config.Language);
        SubtitleText.Text = _strings.Subtitle;
        ActiveGameLabel.Text = _strings.ActiveGameLabel;
        FrozenCountLabel.Text = _strings.FrozenCountLabel;
        FreedRamLabel.Text = _strings.FreedRamLabel;

        ChkAutoFreeze.Content = _strings.AutoFreezeToggle;
        ChkAltTab.Content = _strings.AltTabToggle;
        ChkTrimRam.Content = _strings.TrimRamToggle;
        ChkStartup.Content = _strings.StartupToggle;
        ChkMinTray.Content = _strings.MinimizeTrayToggle;

        ResumeAllBtn.Content = _strings.BtnResumeAll;
        TabPresets.Header = _strings.TabPresets;
        TabGames.Header = _strings.TabGames;
        TabActivity.Header = _strings.TabActivity;

        PresetsHeader.Text = _strings.PresetsHeader;
        CustomFreezeHeader.Text = _strings.CustomFreezeHeader;
        WhitelistHeader.Text = _strings.WhitelistHeader;
        GamesHeader.Text = _strings.GamesHeader;
        PickRunningBtn.Content = _strings.PickRunningBtn;
        SafetyBanner.Text = _strings.SafetyBanner;

        foreach (var btn in new[] { AddCustomBtn, AddWhitelistBtn, AddGameBtn })
        {
            btn.Content = _strings.AddBtn;
        }
        foreach (var btn in new[] { RemoveCustomBtn, RemoveWhitelistBtn, RemoveGameBtn })
        {
            btn.Content = _strings.RemoveBtn;
        }

        _suppressEvents = true;
        BuildPresetCheckboxes();
        _suppressEvents = false;
        ApplySnapshot(_engine.Tick());
    }

    private void RefreshProcessListBoxes()
    {
        CustomFreezeList.ItemsSource = _config.CustomFreezeProcesses.ToList();
        WhitelistBox.ItemsSource = _config.WhitelistProcesses.ToList();
        GamesList.ItemsSource = _config.GameProcesses.ToList();
    }

    private void SaveCurrentOptions()
    {
        _config.AutoFreezeEnabled = ChkAutoFreeze.IsChecked == true;
        _config.ResumeOnAltTab = ChkAltTab.IsChecked == true;
        _config.TrimMemoryOnFreeze = ChkTrimRam.IsChecked == true;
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
        if (norm.Length == 0)
        {
            return;
        }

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
        if (box.SelectedItem is not string selected)
        {
            return;
        }

        targetList.Remove(selected);
        RefreshProcessListBoxes();
        SaveCurrentOptions();
    }

    private void OnOptionChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressEvents)
        {
            return;
        }
        SaveCurrentOptions();
    }

    private void OnToggleLanguage(object sender, RoutedEventArgs e)
    {
        _config.Language = _strings.IsRu ? "en" : "ru";
        _configStore.Save(_config);
        ApplyLocalization();
        _onConfigSaved(_config);
    }

    private void OnManualFreezeClick(object sender, RoutedEventArgs e)
    {
        ApplySnapshot(_engine.ToggleManualFreeze());
    }

    private void OnResumeAllClick(object sender, RoutedEventArgs e)
    {
        ApplySnapshot(_engine.ResumeAll("Resumed by user button"));
    }

    private void OnAddCustomClick(object sender, RoutedEventArgs e) => AddProcessToList(CustomFreezeInput, _config.CustomFreezeProcesses);
    private void OnRemoveCustomClick(object sender, RoutedEventArgs e) => RemoveSelectedFromList(CustomFreezeList, _config.CustomFreezeProcesses);
    private void OnAddWhitelistClick(object sender, RoutedEventArgs e) => AddProcessToList(WhitelistInput, _config.WhitelistProcesses);
    private void OnRemoveWhitelistClick(object sender, RoutedEventArgs e) => RemoveSelectedFromList(WhitelistBox, _config.WhitelistProcesses);
    private void OnAddGameClick(object sender, RoutedEventArgs e) => AddProcessToList(GameInput, _config.GameProcesses);
    private void OnRemoveGameClick(object sender, RoutedEventArgs e) => RemoveSelectedFromList(GamesList, _config.GameProcesses);

    private void OnPickRunningGameClick(object sender, RoutedEventArgs e)
    {
        var running = new WinProcessControl()
            .GetRunningProcesses()
            .Where(p => !ProtectedProcesses.IsProtected(p.Pid, p.Name, Environment.ProcessId))
            .GroupBy(p => p.Name)
            .Select(g => new { Name = g.Key, TotalMb = Math.Round(g.Sum(x => x.WorkingSetBytes) / (1024.0 * 1024.0), 1) })
            .OrderByDescending(x => x.TotalMb)
            .Select(x => $"{x.Name} ({x.TotalMb:0.#} MB)")
            .ToList();

        var dialog = new Window
        {
            Title = _strings.PickRunningBtn,
            Width = 380,
            Height = 420,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            Background = (System.Windows.Media.Brush)FindResource("BgPrimary")
        };

        var list = new System.Windows.Controls.ListBox
        {
            Style = (Style)FindResource("DarkListBox"),
            ItemsSource = running,
            Margin = new Thickness(12)
        };
        list.MouseDoubleClick += (_, _) =>
        {
            if (list.SelectedItem is string item)
            {
                var procName = item.Split(' ')[0];
                GameInput.Text = procName;
                AddProcessToList(GameInput, _config.GameProcesses);
                dialog.Close();
            }
        };
        dialog.Content = list;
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
