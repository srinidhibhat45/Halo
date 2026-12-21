using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.VisualTree;
using Halo.App.Interop;
using Halo.App.Overlay;
using Halo.App.Platform;
using Halo.App.Rendering;
using Halo.Core;
using Halo.Core.Editing;
using Halo.Core.Storage;

namespace Halo.App;

/// <summary>
/// <c>halo --self-test &lt;folder&gt;</c>: starts Halo as a user would, then checks the pieces a first
/// run depends on (settings, shortcut, settings window, the ring in both looks, running an action),
/// and saves pictures and report.txt to the folder. Exits 0 when every check passed. CI runs it
/// against the installed package.
/// </summary>
internal partial class HaloApplication
{
    private readonly List<string> _selfTestFailures = [];

    private async void RunSelfTest(string folder)
    {
        var report = new StringBuilder();
        void Check(string name, bool passed, string? detail = null)
        {
            report.AppendLine(CultureInfo.InvariantCulture, $"{(passed ? "PASS" : "FAIL")}  {name}{(detail is null ? "" : $"  ({detail})")}");
            if (!passed) _selfTestFailures.Add(name);
        }

        try
        {
            Directory.CreateDirectory(folder);
            report.AppendLine(CultureInfo.InvariantCulture, $"Halo {UpdateService.CurrentVersion}, {Session.Kind}, running from {Environment.ProcessPath}");
            report.AppendLine();
            await Task.Delay(TimeSpan.FromSeconds(2.5));
            var model = _model!;
            Check("Settings load", model.LoadOutcome is ConfigLoadOutcome.Loaded or ConfigLoadOutcome.CreatedDefault, model.LoadOutcome.GetType().Name);
            Check("Settings are saved in the home folder", ConfigFile.DefaultPath.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "/", StringComparison.Ordinal) && File.Exists(ConfigFile.DefaultPath), ConfigFile.DefaultPath);
            Check("Default ring has actions", model.Config.GlobalRing.FilledCount == 8);
            Check("Settings window opens on first run", _settings?.IsVisible == true);
            Check("Starting at login matches the setting", StartAtLogin.IsEnabled == model.Settings.LaunchAtLogin);
            Check("The shortcut is connected", _hook!.IsInstalled && _shortcutStatus?.Problem is null, ShortcutText());
            await SaveAsync(folder, "1-general.png");

            _settings!.Model.Navigate(new RingAddress(RingTarget.Everywhere), 2);
            await Task.Delay(700);
            Check("Ring editor shows the ring", ShownRing(RingMode.Editor) is { Width: > 50 });
            await SaveAsync(folder, "2-ring-editor.png");

            _settings.Model.ShowPage("appearance");
            await Task.Delay(700);
            Check("Appearance shows the ring", ShownRing(RingMode.Preview) is { Width: > 50 });
            await SaveAsync(folder, "3-appearance.png");

            await PressTriggerAsync(model.Settings.Trigger);
            Check("The shortcut opens the ring", _overlay!.IsShowing);
            await SaveAsync(folder, "4-ring-classic.png");
            await PressAsync(new KeyCombo(VirtualKeys.Escape, Modifiers.None, "Esc"));
            Check("Esc closes the ring", !_overlay.IsShowing);

            var theme = model.Settings.Theme;
            model.UpdateSettings("Self-Test", s => s with { Theme = RingTheme.Glass });
            _overlay.TryRing(RingTarget.Everywhere);
            await Task.Delay(700);
            Check("Glass ring opens", _overlay.IsShowing);
            await SaveAsync(folder, "5-ring-glass.png");
            _overlay.Dismiss();
            model.UpdateSettings("Self-Test", s => s with { Theme = theme });
            await Task.Delay(400);

            // An action chosen with a number key really runs: slot 1 becomes a script that leaves a file.
            var proof = Path.Combine(folder, "action-ran");
            File.Delete(proof);
            var before = model.Config;
            model.Update("Self-Test", c => c.AssigningAction(new RingAddress(RingTarget.Everywhere), 0, new ShellAction(new ScriptSource($"touch '{proof}'"))));
            await PressTriggerAsync(model.Settings.Trigger);
            await PressAsync(new KeyCombo(VirtualKeys.D1, Modifiers.None, "1"));
            await Task.Delay(1200);
            Check("Pressing 1 runs the first action", File.Exists(proof), _toasts!.LastMessage);
            model.Update("Self-Test Done", _ => before);
        }
        catch (Exception e)
        {
            Check("Self-test ran to the end", false, e.ToString());
        }

        report.AppendLine();
        report.AppendLine(_selfTestFailures.Count == 0 ? "All checks passed." : $"{_selfTestFailures.Count} check(s) failed: {string.Join("; ", _selfTestFailures)}");
        await File.WriteAllTextAsync(Path.Combine(folder, "report.txt"), report.ToString());
        Console.Out.Write(report.ToString());
        (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown(_selfTestFailures.Count == 0 ? 0 : 1);
    }

    /// <summary>The settings window's ring in <paramref name="mode"/>, if one is shown.</summary>
    private Size? ShownRing(RingMode mode) =>
        _settings?.GetVisualDescendants().OfType<RingCanvas>().FirstOrDefault(c => c.Model?.Mode == mode && c.IsEffectivelyVisible)?.Bounds.Size;

    /// <summary>Opens the ring the way this desktop does: real key presses on X11, the shortcut's command on Wayland.</summary>
    private async Task PressTriggerAsync(KeyCombo? trigger)
    {
        if (Session.IsWayland) SingleInstance.Send(SingleInstance.Toggle);
        else await KeySender.SendAsync(trigger ?? KeyCombo.DefaultTrigger);
        await Task.Delay(900);
    }

    /// <summary>Presses a key for the open ring. On Wayland, where the ring gets keys only over X11 apps, hands it straight to the ring.</summary>
    private async Task PressAsync(KeyCombo combo)
    {
        if (Session.IsWayland) _hook!.Simulate(combo.KeyCode);
        else await KeySender.SendAsync(combo);
        await Task.Delay(600);
    }

    /// <summary>Saves the whole screen (X11). Wayland doesn't let apps see it; the test script takes those.</summary>
    private static async Task SaveAsync(string folder, string name)
    {
        await Task.Delay(150);
        if (Session.IsWayland || XConnection.Current is not { } x) return;
        using var shot = ScreenCapture.Capture(x.Monitors()[0]);
        shot?.Save(Path.Combine(folder, name), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }
}
