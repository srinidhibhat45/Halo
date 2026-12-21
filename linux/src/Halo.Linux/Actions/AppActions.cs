using Halo.App.Apps;
using Halo.App.Interop;
using Halo.App.Platform;
using Halo.Core;

namespace Halo.App.Actions;

/// <summary>Opening, toggling and closing apps, and sending an app its own shortcuts.</summary>
internal static class AppActions
{
    public static async Task<ActionOutcome> RunAsync(AppTarget target, ActionContext context)
    {
        if (target.BundleId.Length == 0 && string.IsNullOrWhiteSpace(target.Path)) return new ActionOutcome.Failed("Choose an app for this slot.");
        var matches = Matcher(target.BundleId);
        var windows = WindowTools.WindowsOf(matches);
        switch (target.Behavior)
        {
            case AppBehavior.Quit:
                if (windows.Count == 0) return new ActionOutcome.Failed(NoWindows(target.Name));
                foreach (var window in windows) WindowTools.Close(window);
                return ActionOutcome.Done;
            case AppBehavior.Toggle when context.FrontApp is { } front && matches(front):
                foreach (var window in windows) WindowTools.Minimize(window);
                return ActionOutcome.Done;
            default:
                if (windows.Count > 0)
                {
                    WindowTools.Activate(windows[0]);
                    return ActionOutcome.Done;
                }
                return await LaunchAsync(target) ? ActionOutcome.Done : new ActionOutcome.Failed($"Couldn't open {target.Name}. It may have been uninstalled.");
        }
    }

    /// <summary>
    /// Sends an app its own shortcut: brings its window forward if another app is in front, sends
    /// the keys, and (for "bring forward and return") goes back to the window you were in.
    /// </summary>
    public static async Task<ActionOutcome> SendShortcutAsync(AppShortcut shortcut, ActionContext context)
    {
        if (shortcut.BundleId.Length == 0) return new ActionOutcome.Failed("Choose an app for this shortcut.");
        var windows = WindowTools.WindowsOf(Matcher(shortcut.BundleId));
        if (windows.Count == 0) return new ActionOutcome.Failed(NoWindows(shortcut.AppName));

        await context.ReleaseTriggerModifiersAsync();
        var previous = WindowTools.ActiveWindow();
        var target = windows.Contains(previous) ? previous : windows[0];
        if (previous != target)
        {
            WindowTools.Activate(target);
            if (!await WaitForFrontAsync(target)) return new ActionOutcome.Failed($"Couldn't bring {shortcut.AppName} forward.");
        }
        if (!await KeySender.SendAsync(shortcut.Combo)) return new ActionOutcome.Failed(KeySender.Unavailable);
        if (shortcut.Delivery == AppDelivery.BringToFrontAndReturn && previous != 0 && previous != target)
        {
            // Let the app handle the keys before it loses focus.
            await Task.Delay(150);
            WindowTools.Activate(previous);
        }
        return ActionOutcome.Confirmed;
    }

    /// <summary>Starts an app from its launcher (which also brings many running apps forward), or by program name.</summary>
    public static async Task<bool> LaunchAsync(AppTarget target)
    {
        var entry = DesktopEntries.Find(target.BundleId)
            ?? (target.Path is { } path && path.EndsWith(".desktop", StringComparison.Ordinal) && File.Exists(path) ? DesktopEntries.Parse(path, target.BundleId) : null);
        if (entry is null) return Commands.Start(ProgramName(target.BundleId).ToLowerInvariant());
        // gio knows about D-Bus activation, terminals and start-up notification.
        if (Commands.Exists("gio") && (await Commands.RunAsync("gio", "launch", entry.Path)).Ok) return true;
        var words = DesktopEntries.SplitExec(entry.Exec);
        return words.Count > 0 && Commands.Start(words[0], [.. words.Skip(1)]);
    }

    private static Func<AppIdentity, bool> Matcher(string bundleId)
    {
        var name = ProgramName(bundleId);
        return identity => name.Length > 0 && identity.Matches(name);
    }

    /// <summary>A ring made on Windows names programs with <c>.exe</c>; many have the same name here ("code.exe").</summary>
    private static string ProgramName(string bundleId) =>
        bundleId.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? bundleId[..^4] : bundleId;

    private static string NoWindows(string app) => Session.IsWayland
        ? $"Halo can't see a window of {app}. On Wayland it only sees apps that use X11."
        : $"{app} has no open windows.";

    private static async Task<bool> WaitForFrontAsync(nint window)
    {
        var deadline = Environment.TickCount64 + 800;
        while (WindowTools.ActiveWindow() != window && Environment.TickCount64 < deadline) await Task.Delay(15);
        return WindowTools.ActiveWindow() == window;
    }
}
