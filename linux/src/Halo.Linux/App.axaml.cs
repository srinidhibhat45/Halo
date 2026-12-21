using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using Halo.App.Actions;
using Halo.App.Apps;
using Halo.App.Interop;
using Halo.App.Overlay;
using Halo.App.Platform;
using Halo.App.Rendering;
using Halo.App.Settings;
using Halo.App.Settings.ViewModels;
using Halo.App.Trigger;
using Halo.Core;
using Halo.Core.Editing;
using Halo.Core.Storage;

namespace Halo.App;

/// <summary>
/// Halo's process: a tray app with no main window. Wires the model, the shortcut, the overlay, the
/// tray icon and the settings window, and tears them down on exit.
/// </summary>
internal partial class HaloApplication : Application
{
    private AppModel? _model;
    private TriggerHook? _hook;
    private DesktopShortcut? _desktopShortcut;
    private ShortcutStatus? _shortcutStatus;
    private OverlayController? _overlay;
    private ToastPresenter? _toasts;
    private UpdateService? _updates;
    private TrayIcon? _tray;
    private InstalledApps? _apps;
    private AppIconCache? _icons;
    private SlotArtwork? _artwork;
    private SettingsWindow? _settings;

    /// <summary>Set by <c>Main</c> before the app starts.</summary>
    public static StartOptions Start { get; set; } = null!;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        desktop.Exit += (_, _) => Close();
        Dispatcher.UIThread.UnhandledException += OnUnhandledException;

        _model = new AppModel();
        _apps = new InstalledApps();
        _icons = new AppIconCache();
        _artwork = new SlotArtwork(_icons);
        _toasts = new ToastPresenter();
        _hook = new TriggerHook(grabsTrigger: !Session.IsWayland);
        _overlay = new OverlayController(_model, _hook, _toasts, _icons, _artwork, (address, slot) => ShowSettings(s => s.Navigate(address, slot)));
        ClipboardService.Owner = _overlay.Window;
        _updates = new UpdateService { AutomaticChecks = _model.Settings.ChecksForUpdates };
        _updates.PropertyChanged += (_, _) => UpdateTray();
        _model.ConfigChanged += OnConfigChanged;
        _model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(AppModel.IsPaused)) OnPausedChanged();
        };
        RemoteControl.Asking += () => Dispatcher.UIThread.Post(ExplainPermission);
        _model.SaveFailed += message => ShowNotice($"Halo couldn't save your settings: {message}");

        CreateTray();
        ConnectShortcut();
        Start.Instance.Listen(command => Dispatcher.UIThread.Post(() => Obey(command)));
        _updates.Start();
        _ = LoadDesktopAsync();
        SyncStartAtLogin(_model.Settings.LaunchAtLogin);

        ReportStartupProblems();
        if (!_model.Settings.HasCompletedOnboarding)
        {
            // First run: show where the ring is configured and how to open it.
            _model.UpdateSettings("Finish Setup", s => s with { HasCompletedOnboarding = true });
            if (!Start.OpenRing) ShowSettings(s => s.ShowGeneral());
        }
        else if (!Start.InBackground)
        {
            ShowSettings();
        }
        if (Start.OpenRing) Obey(SingleInstance.Toggle);
        if (Start.SelfTestFolder is { } folder) RunSelfTest(folder);
    }

    private void Close()
    {
        _model?.Flush();
        _overlay?.Dispose();
        _hook?.Dispose();
        _tray?.Dispose();
    }

    private void Quit() => (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();

    /// <summary>Does what another <c>halo</c> command asked for.</summary>
    private void Obey(string command)
    {
        switch (command)
        {
            case SingleInstance.Toggle:
                // A command says "pressed" but never "released": it always acts as a tap.
                var now = HaloClock.Now;
                _hook?.Press(now);
                _hook?.Release(now);
                break;
            case SingleInstance.Quit:
                Quit();
                break;
            default:
                ShowSettings();
                break;
        }
    }

    // The shortcut

    /// <summary>On X11 Halo listens for the shortcut itself; on Wayland it asks the desktop to.</summary>
    private void ConnectShortcut()
    {
        if (Session.IsWayland)
        {
            _desktopShortcut = new DesktopShortcut(
                time => Dispatcher.UIThread.Post(() => _hook?.Press(time)),
                time => Dispatcher.UIThread.Post(() => _hook?.Release(time)));
            _hook!.TriggerChanged += async combo =>
            {
                _shortcutStatus = await _desktopShortcut.SetAsync(combo);
                _overlay!.ReleaseIsUnknown = !_desktopShortcut.ReportsRelease;
                ShowShortcutStatus();
            };
            _overlay!.ReleaseIsUnknown = true;
        }
        else if (Session.IsGnome)
        {
            TakeOverFromGnome();
            return;
        }
        _hook!.Trigger = _model!.Settings.Trigger;
    }

    /// <summary>
    /// On X11 Halo listens itself, which also gives hold-and-release. A shortcut left in GNOME's settings
    /// by a Wayland session would take the keys first, so remove it before listening.
    /// </summary>
    private async void TakeOverFromGnome()
    {
        await new DesktopShortcut(_ => { }, _ => { }).SetAsync(null);
        await Task.Delay(300);   // GNOME lets go of the keys a moment later
        _hook!.Trigger = _model!.Settings.Trigger;
    }

    private void ShowShortcutStatus()
    {
        if (_settings is not null) _settings.Model.General.ShortcutStatus = ShortcutText();
    }

    private string? ShortcutText()
    {
        if (_shortcutStatus is { } status) return status.Problem ?? status.Description;
        return _hook is { IsInstalled: false } ? "Another app already uses this shortcut, so it won't open the ring. Record a different one." : null;
    }

    // Windows

    /// <summary>Opens (or brings forward) Halo Settings, optionally on a page or ring.</summary>
    private void ShowSettings(Action<SettingsViewModel>? navigate = null)
    {
        if (_settings is null)
        {
            var services = new EditorServices(() => _settings, _artwork!, _icons!, _apps!, _hook!, _overlay!);
            _settings = new SettingsWindow(new SettingsViewModel(_model!, services, _hook!, _updates!));
            _settings.Closed += (_, _) => _settings = null;
            _settings.Model.General.ShortcutStatus = ShortcutText();
        }
        navigate?.Invoke(_settings.Model);
        _settings.Present();
    }

    private void OnConfigChanged(object? sender, ConfigChangedEventArgs e)
    {
        _overlay?.SettingsChanged(e.New);
        if (e.New.Settings.LaunchAtLogin != e.Old.Settings.LaunchAtLogin) SyncStartAtLogin(e.New.Settings.LaunchAtLogin);
        if (_updates is not null) _updates.AutomaticChecks = e.New.Settings.ChecksForUpdates;
        // Whether another app has the shortcut is known a moment later.
        if (e.New.Settings.Trigger != e.Old.Settings.Trigger) DispatcherTimer.RunOnce(ShowShortcutStatus, TimeSpan.FromMilliseconds(300));
        UpdateTray();
    }

    private void OnPausedChanged()
    {
        if (_hook is not null) _hook.IsSuspended = _model!.IsPaused;
        if (_model!.IsPaused) _overlay?.Dismiss();
        UpdateTray();
    }

    /// <summary>Reads the desktop's settings and app list in the background.</summary>
    private async Task LoadDesktopAsync()
    {
        await SystemAppearance.RefreshAsync();
        await _icons!.LoadThemeAsync();
        _icons.Prefetch(_model!.Config.GlobalRing);
        await _apps!.LoadAsync();
    }

    private static void SyncStartAtLogin(bool enabled)
    {
        try
        {
            if (enabled != StartAtLogin.IsEnabled || enabled) StartAtLogin.Set(enabled);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            Trace.TraceWarning($"Couldn't change starting at login: {e.Message}");
        }
    }

    // Tray

    private void CreateTray()
    {
        _tray = new TrayIcon { Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://halo/Assets/HaloLogo.png"))), ToolTipText = "Halo" };
        _tray.Clicked += (_, _) => ShowSettings();
        TrayIcon.SetIcons(this, [_tray]);
        UpdateTray();
    }

    private void UpdateTray()
    {
        if (_tray is null || _model is null) return;
        _tray.ToolTipText = _model.IsPaused ? "Halo (paused)" : _updates?.IsAvailable == true ? "Halo: a new version is available" : "Halo";
        _tray.IsVisible = _model.Settings.ShowMenuBarIcon;

        NativeMenuItem Item(string title, Action onClick, bool enabled = true)
        {
            var item = new NativeMenuItem(title) { IsEnabled = enabled };
            item.Click += (_, _) => onClick();
            return item;
        }
        var pause = Item("Pause Halo", () => _model.IsPaused = !_model.IsPaused);
        pause.ToggleType = MenuItemToggleType.CheckBox;
        pause.IsChecked = _model.IsPaused;
        _tray.Menu =
        [
            Item("Show Ring", () => _overlay?.TryRing(RingTarget.Everywhere), enabled: !_model.IsPaused),
            Item("Halo Settings…", () => ShowSettings()),
            new NativeMenuItemSeparator(),
            pause,
            Item(_updates?.IsAvailable == true ? "Download New Version…" : "Check for Updates…", () => ShowSettings(s => s.ShowAbout())),
            new NativeMenuItemSeparator(),
            Item("Quit Halo", Quit),
        ];
    }

    // Problems

    private void ReportStartupProblems()
    {
        switch (_model!.LoadOutcome)
        {
            case ConfigLoadOutcome.RecoveredFromCorruption recovered:
                ShowNotice($"Your Halo settings file couldn't be read, so Halo used its backup. The damaged file was kept as {Path.GetFileName(recovered.MovedTo)}.");
                break;
            case ConfigLoadOutcome.Unreadable unreadable:
                ShowNotice($"Halo can't read its settings ({unreadable.Reason}) and is using defaults without saving.");
                break;
        }
    }

    /// <summary>GNOME calls pressing keys "remote interaction"; say what that is while its dialog is open.</summary>
    private void ExplainPermission()
    {
        var pointer = XConnection.Current?.Pointer() ?? default;
        var monitors = XConnection.Current?.Monitors() ?? [];
        var monitor = monitors.Where(m => m.Contains(pointer.X, pointer.Y)).DefaultIfEmpty(monitors.FirstOrDefault()).First();
        _toasts?.Show("command", "To press keys for you, Halo needs your permission once. Turn on “Allow Remote Interaction”, then choose Share.",
            (monitor.Left + monitor.Width / 2, monitor.Top), TimeSpan.FromSeconds(20));
    }

    private void ShowNotice(string message)
    {
        var pointer = XConnection.Current?.Pointer() ?? default;
        _toasts?.Show("exclamationmark.triangle", message, (pointer.X, pointer.Y), TimeSpan.FromSeconds(6));
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // A tray utility should survive a bug in one action or page; log it and carry on.
        Console.Error.WriteLine($"Halo: {e.Exception}");
        if (Start.SelfTestFolder is not null) _selfTestFailures.Add($"Unhandled exception: {e.Exception.Message}");
        ShowNotice($"Something went wrong: {e.Exception.Message}");
        e.Handled = true;
    }
}
