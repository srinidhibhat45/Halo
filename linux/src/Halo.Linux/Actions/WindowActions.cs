using Halo.App.Interop;
using Halo.App.Platform;
using Halo.Core;

namespace Halo.App.Actions;

/// <summary>
/// Moves, sizes and closes the window in front. On X11 through the window manager; on Wayland by
/// pressing the desktop's own window shortcuts, since apps can't move each other's windows there.
/// </summary>
internal static class WindowActions
{
    public static async Task<ActionOutcome> RunAsync(WindowCommand command, ActionContext context)
    {
        if (Session.IsWayland) return await PressDesktopShortcutAsync(command, context);
        var window = context.Window != 0 ? context.Window : WindowTools.ActiveWindow();
        if (window == 0 || WindowTools.VisibleBounds(window) is not { } bounds) return new ActionOutcome.Failed("There's no window in front to arrange.");

        switch (command)
        {
            case WindowCommand.Minimize:
                WindowTools.Minimize(window);
                break;
            case WindowCommand.Maximize:
                WindowTools.SetMaximized(window, !WindowTools.IsMaximized(window));
                break;
            case WindowCommand.Close:
                WindowTools.Close(window);
                break;
            case WindowCommand.ToggleFullScreen:
                WindowTools.ToggleFullScreen(window);
                break;
            case WindowCommand.NextDisplay:
                return MoveToNextDisplay(window, bounds);
            default:
                var target = Arranged(command, bounds, WindowTools.WorkArea(MonitorOf(bounds)));
                if (WindowTools.IsMaximized(window)) WindowTools.SetMaximized(window, false);
                WindowTools.MoveTo(window, target);
                break;
        }
        return ActionOutcome.Done;
    }

    /// <summary>Halves and centring within a work area.</summary>
    internal static PixelBounds Arranged(WindowCommand command, PixelBounds window, PixelBounds work) => command switch
    {
        WindowCommand.LeftHalf => work with { Width = work.Width / 2 },
        WindowCommand.RightHalf => work with { Left = work.Left + work.Width / 2, Width = work.Width - work.Width / 2 },
        WindowCommand.TopHalf => work with { Height = work.Height / 2 },
        WindowCommand.BottomHalf => work with { Top = work.Top + work.Height / 2, Height = work.Height - work.Height / 2 },
        _ => Centred(work, Math.Min(window.Width, work.Width), Math.Min(window.Height, work.Height)),
    };

    /// <summary>Moves the window to the next monitor (left to right), keeping its relative place and size.</summary>
    private static ActionOutcome MoveToNextDisplay(nint window, PixelBounds bounds)
    {
        var monitors = XConnection.Current!.Monitors();
        if (monitors.Count < 2) return new ActionOutcome.Failed("There's only one monitor.");
        var current = MonitorOf(bounds);
        var next = monitors[(monitors.ToList().IndexOf(current) + 1) % monitors.Count];
        var (from, to) = (WindowTools.WorkArea(current), WindowTools.WorkArea(next));
        var maximized = WindowTools.IsMaximized(window);
        if (maximized) WindowTools.SetMaximized(window, false);

        var (sx, sy) = (to.Width / (double)from.Width, to.Height / (double)from.Height);
        var width = (int)Math.Min(bounds.Width * sx, to.Width);
        var height = (int)Math.Min(bounds.Height * sy, to.Height);
        var left = Math.Clamp(to.Left + (int)((bounds.Left - from.Left) * sx), to.Left, to.Right - width);
        var top = Math.Clamp(to.Top + (int)((bounds.Top - from.Top) * sy), to.Top, to.Bottom - height);
        WindowTools.MoveTo(window, new PixelBounds(left, top, width, height));
        if (maximized) WindowTools.SetMaximized(window, true);
        return ActionOutcome.Done;
    }

    private static PixelBounds MonitorOf(PixelBounds window)
    {
        var monitors = XConnection.Current!.Monitors();
        var (x, y) = (window.Left + window.Width / 2, window.Top + window.Height / 2);
        return monitors.Where(m => m.Contains(x, y)).DefaultIfEmpty(monitors[0]).First();
    }

    private static PixelBounds Centred(PixelBounds work, int width, int height) =>
        new(work.Left + (work.Width - width) / 2, work.Top + (work.Height - height) / 2, width, height);

    private static async Task<ActionOutcome> PressDesktopShortcutAsync(WindowCommand command, ActionContext context)
    {
        const Modifiers super = Modifiers.Command;
        const ushort f4 = 0x73;
        (ushort Key, Modifiers Modifiers)? shortcut = command switch
        {
            WindowCommand.LeftHalf => (VirtualKeys.Left, super),
            WindowCommand.RightHalf => (VirtualKeys.Right, super),
            WindowCommand.Maximize => (Session.IsKde ? VirtualKeys.PageUp : VirtualKeys.Up, super),
            WindowCommand.Minimize => (Session.IsKde ? VirtualKeys.PageDown : VirtualKeys.H, super),
            WindowCommand.TopHalf when Session.IsKde => (VirtualKeys.Up, super),
            WindowCommand.BottomHalf when Session.IsKde => (VirtualKeys.Down, super),
            WindowCommand.NextDisplay => (VirtualKeys.Right, super | Modifiers.Shift),
            WindowCommand.ToggleFullScreen => (VirtualKeys.F11, Modifiers.None),
            WindowCommand.Close => (f4, Modifiers.Option),
            _ => null,
        };
        if (shortcut is not { } keys) return new ActionOutcome.Failed("Your desktop has no shortcut for this on Wayland.");
        await context.ReleaseTriggerModifiersAsync();
        return await KeySender.SendAsync(keys.Key, keys.Modifiers) ? ActionOutcome.Done : new ActionOutcome.Failed(KeySender.Unavailable);
    }
}
