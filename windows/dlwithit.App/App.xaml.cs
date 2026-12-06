using Dlwithit.App.Services;
using Dlwithit.Core.Engine;
using Dlwithit.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace Dlwithit.App;

/// <summary>
/// Starts the engine, owns the windows, the notification-area icon and notifications.
/// Port of DlwithitApp.swift + AppDelegate.
/// </summary>
public partial class App : Application
{
    public static App? Instance { get; private set; }

    public AppViewModel Model { get; private set; } = null!;
    public IPlatform Platform { get; private set; } = null!;
    private EngineLauncher _launcher = null!;
    private MainWindow? _main;
    private SettingsWindow? _settings;
    private PanelWindow? _panel;
    private TrayIcon? _tray;
    private readonly Notifications _notifications = new();
    private bool _quitting;

    public App()
    {
        Instance = this;
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            // Keep the app (and the downloads) alive through a UI glitch; the engine log has engine errors.
            e.Handled = true;
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Directory.CreateDirectory(AppPaths.SupportDir);
        ProtocolRegistration.EnsureRegistered();

        var prefs = AppPrefs.Load(AppPaths.PrefsFile);
        _launcher = new EngineLauncher(EngineLocator.Find(), AppPaths.SupportDir);
        Platform = new WindowsPlatform(() => _main?.Hwnd ?? 0);
        Model = new AppViewModel(_launcher.ConnectAsync, Platform, prefs);
        Model.JobFinished += job =>
        {
            if (Model.Prefs.NotifyWhenDone && !(_main?.IsForeground ?? false)) _notifications.JobFinished(job);
        };
        Model.AttentionNeeded += () => ShowMainWindow();
        Model.ChoiceNeeded += () => ShowMainWindow(bringToFront: true);
        Model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AppViewModel.StatusLine) && _tray is not null)
                _tray.ToolTip = $"dlwithit — {Model.StatusLine}";
        };

        // Start the engine before any window: the extension retries 4 s after a wake link.
        Model.Start();

        _notifications.Clicked += () => _main?.DispatcherQueue.TryEnqueue(() => ShowMainWindow());
        _notifications.Register();
        SetTrayVisible(prefs.ShowInTray);

        // Opened at login (Run key adds --hidden): start quietly in the notification area.
        var hidden = Environment.GetCommandLineArgs().Contains(StartupRegistration.HiddenFlag) && prefs.ShowInTray;
        _main = new MainWindow(this);
        if (!hidden) ShowMainWindow();
    }

    /// <summary>A second launch handed over its activation (see Program.cs). Runs on a background thread.</summary>
    public void OnRedirectedActivation(AppActivationArguments args)
    {
        _main?.DispatcherQueue.TryEnqueue(() =>
        {
            // dlwithit://wake only needs the app running, which it is; anything else
            // (Start menu, a notification click) brings the window forward.
            if (args.Kind == ExtendedActivationKind.Protocol) return;
            ShowMainWindow();
        });
    }

    /// <summary>bringToFront: come forward even while the user is in another app (the picker
    /// needs a choice). Otherwise Windows may only flash the taskbar button.</summary>
    public void ShowMainWindow(bool bringToFront = false)
    {
        _main ??= new MainWindow(this);
        _main.ShowAndActivate(bringToFront);
    }

    public void ShowSettings()
    {
        if (_settings is null)
        {
            _settings = new SettingsWindow(this);
            _settings.Closed += (_, _) => _settings = null;
        }
        _settings.Activate();
    }

    public void TogglePanel()
    {
        _panel ??= new PanelWindow(this);
        _panel.Toggle();
    }

    public void SetTrayVisible(bool visible)
    {
        if (visible && _tray is null)
            _tray = new TrayIcon(TogglePanel, () => ShowMainWindow(), Quit);
        else if (!visible && _tray is not null)
        {
            _tray.Dispose();
            _tray = null;
            _panel?.Hide();
        }
    }

    /// <summary>Whether closing the main window keeps dlwithit running in the notification area.</summary>
    public bool KeepsRunningWhenClosed => _tray is not null && !_quitting;

    public void Quit()
    {
        if (_quitting) return;
        _quitting = true;
        _main?.RememberBounds();
        Model.Prefs.Save();
        Model.Shutdown();
        _launcher.StopIfOwned(Model.Client);
        _notifications.Dispose();
        _tray?.Dispose();
        _panel?.Close();
        _settings?.Close();
        _main?.Close();
        Exit();
    }
}
