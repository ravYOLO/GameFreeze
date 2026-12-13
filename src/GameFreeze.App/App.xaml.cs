using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using GameFreeze.App.Assets;
using GameFreeze.App.Localization;
using GameFreeze.Core.Models;
using GameFreeze.Core.Native;
using GameFreeze.Core.Services;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace GameFreeze.App;

public partial class App : System.Windows.Application
{
    private const int HotkeyId = 0x4746;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint VkF12 = 0x7B;
    private const int WmHotkey = 0x0312;

    private const uint EventSystemForeground = 0x0003;
    private const uint WinEventOutOfContext = 0x0000;

    private delegate void WinEventDelegate(
        nint hWinEventHook, uint eventType, nint hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(nint hWnd, int id);

    [DllImport("user32.dll")]
    private static extern nint SetWinEventHook(
        uint eventMin, uint eventMax, nint hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(nint hWinEventHook);

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);

    private readonly HashSet<string> _alertedThreatKeys = new(StringComparer.OrdinalIgnoreCase);

    private Mutex? _singleInstanceMutex;
    private ConfigStore? _configStore;
    private FrozenStateJournal? _journal;
    private WinProcessControl? _processControl;
    private GameFreezeEngine? _engine;
    private InstalledAppScanner? _diskScanner;
    private ThreatScannerService? _threatScanner;
    private DispatcherTimer? _pollTimer;
    private DispatcherTimer? _securityTimer;
    private MainWindow? _mainWindow;
    private Forms.NotifyIcon? _trayIcon;
    private HwndSource? _hotkeySource;
    private nint _winEventHook;
    private WinEventDelegate? _winEventDelegate;
    private bool _isExplicitExit;
    private bool _skipExitResume;
    private bool _securityScanInFlight;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _configStore = new ConfigStore();
        _journal = new FrozenStateJournal();
        var config = _configStore.Load();
        _processControl = new WinProcessControl();
        _engine = new GameFreezeEngine(_processControl, _journal, config);
        _diskScanner = new InstalledAppScanner();
        _threatScanner = new ThreatScannerService();

        if (HandleCliArgs(e.Args, _engine, _journal))
        {
            _skipExitResume = true;
            Shutdown(0);
            return;
        }

        _engine.RecoverOrphansOnStartup();

        _singleInstanceMutex = new Mutex(true, @"Local\GameFreeze_SingleInstance_Mutex", out var createdNew);
        if (!createdNew)
        {
            var ui = new UiStrings(config.Language);
            System.Windows.MessageBox.Show(
                ui.IsRu ? "GameFreeze уже запущен (проверьте системный трей)." : "GameFreeze is already running in the system tray.",
                "GameFreeze",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            _skipExitResume = true;
            Shutdown(0);
            return;
        }

        AppDomain.CurrentDomain.ProcessExit += (_, _) => SafeResumeOnExit("ProcessExit");
        AppDomain.CurrentDomain.UnhandledException += (_, _) => SafeResumeOnExit("UnhandledException");
        SystemEvents.SessionEnding += (_, _) => SafeResumeOnExit("SessionEnding");

        _mainWindow = new MainWindow(
            _engine,
            _configStore,
            _diskScanner,
            _threatScanner,
            OnConfigSaved,
            () => RunSecurityScanAsync(includeStartup: true, notifyUserOnNewThreat: false));

        InitializeTrayIcon(config.Language);
        RegisterGlobalHotkey();
        RegisterForegroundWinEventHook();

        _pollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(Math.Clamp(config.PollIntervalMs, 500, 10000))
        };
        _pollTimer.Tick += (_, _) => RunEngineTick();
        _pollTimer.Start();

        _securityTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(4)
        };
        _securityTimer.Tick += async (_, _) =>
        {
            if (_engine?.Config.AutoSecurityMonitorEnabled == true)
            {
                await RunSecurityScanAsync(includeStartup: true, notifyUserOnNewThreat: true);
            }
        };
        _securityTimer.Start();

        RunEngineTick();
        if (config.AutoSecurityMonitorEnabled)
        {
            _ = Dispatcher.BeginInvoke(async () => await RunSecurityScanAsync(includeStartup: true, notifyUserOnNewThreat: true));
        }

        var startMinimized = config.StartMinimizedToTray
            || e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
        if (!startMinimized)
        {
            _mainWindow.Show();
        }
    }

    private async Task RunSecurityScanAsync(bool includeStartup, bool notifyUserOnNewThreat)
    {
        if (_securityScanInFlight || _threatScanner is null || _processControl is null || _engine is null)
        {
            return;
        }

        _securityScanInFlight = true;
        try
        {
            var trusted = _engine.Config.TrustedSecurityPaths.ToList();
            var selfPid = _processControl.CurrentProcessId;
            var snap = await Task.Run(() =>
            {
                var running = _processControl.GetRunningProcesses();
                return _threatScanner.ScanSystem(running, selfPid, trusted, includeStartupAndTempScan: includeStartup);
            });

            _mainWindow?.ApplySecuritySnapshot(snap);

            if (notifyUserOnNewThreat)
            {
                var serious = snap.Findings
                    .Where(f => f.Severity is ThreatSeverity.HighRisk or ThreatSeverity.MediumSuspicious)
                    .ToList();
                foreach (var item in serious)
                {
                    var key = $"{item.Pid}:{item.StartTimeUtcTicks}:{item.ExecutablePath}";
                    if (_alertedThreatKeys.Add(key) && _trayIcon is not null)
                    {
                        var strings = new UiStrings(_engine.Config.Language);
                        _trayIcon.ShowBalloonTip(
                            6000,
                            strings.TrayThreatTitle,
                            string.Format(strings.TrayThreatBalloonFormat, item.ProcessName),
                            Forms.ToolTipIcon.Warning);
                        break;
                    }
                }
            }
        }
        catch
        {
            // Never crash UI loop from background security check.
        }
        finally
        {
            _securityScanInFlight = false;
        }
    }

    private bool HandleCliArgs(string[] args, GameFreezeEngine engine, FrozenStateJournal journal)
    {
        if (args.Length == 0)
        {
            return false;
        }

        var flag = args[0].Trim().ToLowerInvariant();
        if (flag is "--minimized")
        {
            return false;
        }

        _ = AttachConsole(-1);

        switch (flag)
        {
            case "--status":
                var snap = engine.InspectStatus();
                Console.WriteLine($"GameFreeze mode={snap.Mode} activeGame={snap.ActiveGameName ?? "none"} frozen={snap.FrozenProcesses.Count} throttled={snap.ThrottledProcesses.Count} liveSavedMb={snap.LiveSavedMb:0.0} sessionFreedMb={snap.CumulativeSessionFreedMb:0.0} availRamGb={snap.SystemTelemetry.AvailableRamGb:0.0}");
                return true;

            case "--freeze":
                engine.RecoverOrphansOnStartup();
                var frozen = engine.ToggleManualFreeze();
                Console.WriteLine($"GameFreeze manual boost active: frozen={frozen.FrozenProcesses.Count}, throttled={frozen.ThrottledProcesses.Count}.");
                return true;

            case "--resume":
                var resumed = journal.RecoverOrphans(new WinProcessControl());
                var snapAfter = engine.ResumeAll("CLI --resume");
                Console.WriteLine($"GameFreeze resumed orphaned={resumed} active={snapAfter.FrozenProcesses.Count}");
                return true;

            case "--help":
            case "-h":
                Console.WriteLine("GameFreeze CLI options: [--minimized] [--status] [--freeze] [--resume] [--help]");
                return true;

            default:
                return false;
        }
    }

    private void RegisterForegroundWinEventHook()
    {
        // Trigger immediate Alt+Tab / focus switch check (<5ms) instead of waiting for timer poll.
        _winEventDelegate = (_, _, _, _, _, _, _) => Dispatcher.BeginInvoke(RunEngineTick);
        _winEventHook = SetWinEventHook(
            EventSystemForeground,
            EventSystemForeground,
            nint.Zero,
            _winEventDelegate,
            0,
            0,
            WinEventOutOfContext);
    }

    private void RunEngineTick()
    {
        if (_engine is null)
        {
            return;
        }

        var snapshot = _engine.Tick();
        _mainWindow?.ApplySnapshot(snapshot);
        UpdateTrayState(snapshot);
    }

    private void OnConfigSaved(FreezeConfig updated)
    {
        if (_engine is null)
        {
            return;
        }

        _engine.UpdateConfig(updated);
        StartupHelper.ApplyStartupSetting(updated.StartWithWindows);
        if (_pollTimer is not null)
        {
            _pollTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(updated.PollIntervalMs, 500, 10000));
        }

        RebuildTrayMenu(updated.Language);
        RunEngineTick();
    }

    private void InitializeTrayIcon(string lang)
    {
        _trayIcon = new Forms.NotifyIcon
        {
            Icon = IconFactory.CreateTrayIcon(activeFreeze: false),
            Text = "GameFreeze",
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => RestoreMainWindow();
        _trayIcon.BalloonTipClicked += (_, _) =>
        {
            RestoreMainWindow();
            _mainWindow?.OpenSecurityTab();
        };
        RebuildTrayMenu(lang);
    }

    private void RebuildTrayMenu(string lang)
    {
        if (_trayIcon is null)
        {
            return;
        }

        var strings = new UiStrings(lang);
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(strings.TrayOpen, null, (_, _) => RestoreMainWindow());
        menu.Items.Add(strings.TrayToggleManual, null, (_, _) =>
        {
            if (_engine is null) return;
            var snap = _engine.ToggleManualFreeze();
            _mainWindow?.ApplySnapshot(snap);
            UpdateTrayState(snap);
        });
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(strings.TrayResumeExit, null, (_, _) => ExitCleanly());
        _trayIcon.ContextMenuStrip = menu;
    }

    private void UpdateTrayState(FreezeStatusSnapshot snapshot)
    {
        if (_trayIcon is null)
        {
            return;
        }

        var freezing = snapshot.Mode is EngineMode.Freezing or EngineMode.ManualFreeze;
        var prevIcon = _trayIcon.Icon;
        _trayIcon.Icon = IconFactory.CreateTrayIcon(freezing);
        prevIcon?.Dispose();

        var tooltip = freezing
            ? $"GameFreeze • {snapshot.FrozenProcesses.Count} frozen, saved {snapshot.LiveSavedMb:0.#} MB"
            : $"GameFreeze • Free {snapshot.SystemTelemetry.AvailableRamGb:0.#} GB RAM";
        _trayIcon.Text = tooltip.Length > 63 ? tooltip[..63] : tooltip;
    }

    public void RestoreMainWindow()
    {
        if (_mainWindow is null)
        {
            return;
        }

        if (!_mainWindow.IsVisible)
        {
            _mainWindow.Show();
        }

        if (_mainWindow.WindowState == WindowState.Minimized)
        {
            _mainWindow.WindowState = WindowState.Normal;
        }

        _mainWindow.Activate();
    }

    public bool ShouldMinimizeToTrayOnClose() => !_isExplicitExit && (_configStore?.Load().MinimizeToTrayOnClose ?? true);

    private void RegisterGlobalHotkey()
    {
        var parameters = new HwndSourceParameters("GameFreezeHotkeyWindow")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0
        };
        _hotkeySource = new HwndSource(parameters);
        _hotkeySource.AddHook(HotkeyWndProc);
        RegisterHotKey(_hotkeySource.Handle, HotkeyId, ModControl | ModShift, VkF12);
    }

    private nint HotkeyWndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == HotkeyId && _engine is not null)
        {
            var snap = _engine.ToggleManualFreeze();
            _mainWindow?.ApplySnapshot(snap);
            UpdateTrayState(snap);
            handled = true;
        }
        return nint.Zero;
    }

    public void ExitCleanly()
    {
        _isExplicitExit = true;
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (!_skipExitResume)
        {
            SafeResumeOnExit("Application exit");
        }
        _pollTimer?.Stop();
        _securityTimer?.Stop();

        if (_winEventHook != nint.Zero)
        {
            UnhookWinEvent(_winEventHook);
            _winEventHook = nint.Zero;
        }

        if (_hotkeySource is not null)
        {
            UnregisterHotKey(_hotkeySource.Handle, HotkeyId);
            _hotkeySource.RemoveHook(HotkeyWndProc);
            _hotkeySource.Dispose();
        }

        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }

        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }

    private void SafeResumeOnExit(string reason)
    {
        try
        {
            _engine?.ResumeAll(reason);
        }
        catch
        {
            // Never throw from exit cleanup.
        }
    }
}
