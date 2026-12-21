using Halo.App.Apps;
using static Halo.App.Interop.Xlib;

namespace Halo.App.Interop;

/// <summary>The app behind a window.</summary>
/// <param name="DesktopId">Its launcher (<c>org.gnome.Nautilus</c>), when one matches.</param>
/// <param name="WindowClass">The window's class (<c>Google-chrome</c>).</param>
/// <param name="Executable">Its program's file name, when known.</param>
internal sealed record AppIdentity(string? DesktopId, string WindowClass, string? Executable, int ProcessId)
{
    /// <summary>Every name an app ring may know it by.</summary>
    public IReadOnlyCollection<string> Ids => new[] { DesktopId, WindowClass, Executable }.OfType<string>().Where(s => s.Length > 0).ToArray();

    public bool Matches(string id) => Ids.Contains(id, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Other apps' windows, through the window manager (EWMH). Under Wayland only X11 apps (running in
/// Xwayland) are visible here; everything returns "nothing" for the rest.
/// </summary>
internal static class WindowTools
{
    /// <summary>Terminals, where Ctrl+C interrupts and copy/paste take Shift too.</summary>
    private static readonly string[] Terminals = ["terminal", "konsole", "xterm", "kitty", "alacritty", "tilix", "terminator", "ptyxis", "wezterm", "foot", "urxvt", "ghostty", "console"];

    private static XConnection? X => XConnection.Current;

    public static nint ActiveWindow() => X?.Longs(X.Root, "_NET_ACTIVE_WINDOW").FirstOrDefault() ?? 0;

    /// <summary>App windows, front first.</summary>
    public static IReadOnlyList<nint> AppWindows()
    {
        if (X is not { } x) return [];
        var windows = x.Longs(x.Root, "_NET_CLIENT_LIST_STACKING");
        if (windows.Length == 0) windows = x.Longs(x.Root, "_NET_CLIENT_LIST");
        var skip = x.Atom("_NET_WM_STATE_SKIP_TASKBAR");
        return windows.Reverse().Where(w => !x.Longs(w, "_NET_WM_STATE").Contains(skip)).ToArray();
    }

    public static AppIdentity? IdentityOf(nint window)
    {
        if (window == 0 || X is not { } x) return null;
        var parts = x.Text(window, "WM_CLASS")?.Split('\0', StringSplitOptions.RemoveEmptyEntries) ?? [];
        if (parts.Length == 0) return null;
        var pid = (int)x.Longs(window, "_NET_WM_PID").FirstOrDefault();
        var executable = pid > 0 ? ExecutableOf(pid) : null;
        return new AppIdentity(DesktopEntries.Match(parts[^1], parts[0], executable)?.Id, parts[^1], executable, pid);
    }

    public static IReadOnlyList<nint> WindowsOf(Func<AppIdentity, bool> matches) =>
        AppWindows().Where(w => IdentityOf(w) is { } identity && matches(identity)).ToArray();

    public static bool IsTerminal(AppIdentity? identity) =>
        identity is not null && Terminals.Any(t => identity.Ids.Any(id => id.Contains(t, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Old-style terminals without a shortcut that pastes the clipboard.</summary>
    public static bool PastesWithTheMouse(AppIdentity? identity) =>
        identity is not null && identity.Ids.Any(id => id.Contains("xterm", StringComparison.OrdinalIgnoreCase) || id.Contains("urxvt", StringComparison.OrdinalIgnoreCase));

    public static void Activate(nint window) => X?.Request(window, "_NET_ACTIVE_WINDOW", 2, 0);   // 2: asked for by a pager-like tool

    public static void Close(nint window) => X?.Request(window, "_NET_CLOSE_WINDOW", 0, 2);

    public static void Minimize(nint window) => X?.With(d => { XIconifyWindow(d, window, XDefaultScreen(d)); });

    public static bool IsMaximized(nint window) =>
        X is { } x && x.Longs(window, "_NET_WM_STATE") is var state && state.Contains(x.Atom("_NET_WM_STATE_MAXIMIZED_VERT")) && state.Contains(x.Atom("_NET_WM_STATE_MAXIMIZED_HORZ"));

    /// <param name="on">Add the state, or remove it.</param>
    public static void SetMaximized(nint window, bool on)
    {
        if (X is { } x) x.Request(window, "_NET_WM_STATE", on ? 1 : 0, x.Atom("_NET_WM_STATE_MAXIMIZED_VERT"), x.Atom("_NET_WM_STATE_MAXIMIZED_HORZ"), 2);
    }

    public static void ToggleFullScreen(nint window)
    {
        if (X is { } x) x.Request(window, "_NET_WM_STATE", 2, x.Atom("_NET_WM_STATE_FULLSCREEN"), 0, 2);
    }

    /// <summary>What you see of the window: with its title bar, without the invisible shadow GTK apps draw.</summary>
    public static PixelBounds? VisibleBounds(nint window)
    {
        if (X is not { } x) return null;
        var bounds = x.With<PixelBounds?>(d =>
        {
            if (XGetGeometry(d, window, out var root, out _, out _, out var w, out var h, out _, out _) == 0) return null;
            XTranslateCoordinates(d, window, root, 0, 0, out var left, out var top, out _);
            return new PixelBounds(left, top, (int)w, (int)h);
        });
        if (bounds is not { } b) return null;
        var frame = Frame(window);
        return new PixelBounds(b.Left - frame.Left, b.Top - frame.Top, b.Width + frame.Left + frame.Right, b.Height + frame.Top + frame.Bottom);
    }

    /// <summary>Moves a window so its visible bounds fill the rectangle.</summary>
    public static void MoveTo(nint window, PixelBounds target)
    {
        if (X is not { } x) return;
        var frame = Frame(window);
        // Gravity 10 (static): the position is the client area's; bits 8–11 say which values are given.
        x.Request(window, "_NET_MOVERESIZE_WINDOW", 10 | (0xF << 8) | (2 << 12),
            target.Left + frame.Left, target.Top + frame.Top,
            Math.Max(1, target.Width - frame.Left - frame.Right), Math.Max(1, target.Height - frame.Top - frame.Bottom));
    }

    /// <summary>The part of a monitor not covered by panels and docks.</summary>
    public static PixelBounds WorkArea(PixelBounds monitor)
    {
        if (X is not { } x) return monitor;
        var desktop = (int)x.Longs(x.Root, "_NET_CURRENT_DESKTOP").FirstOrDefault();
        // GNOME lists a work area per monitor; others one rectangle for the whole desktop.
        var perMonitor = x.Longs(x.Root, $"_GTK_WORKAREAS_D{desktop}");
        for (var i = 0; i + 3 < perMonitor.Length; i += 4)
        {
            var area = new PixelBounds((int)perMonitor[i], (int)perMonitor[i + 1], (int)perMonitor[i + 2], (int)perMonitor[i + 3]);
            if (monitor.Contains(area.Left + area.Width / 2, area.Top + area.Height / 2)) return area;
        }
        var all = x.Longs(x.Root, "_NET_WORKAREA");
        var offset = all.Length >= (desktop + 1) * 4 ? desktop * 4 : 0;
        if (all.Length < 4) return monitor;
        var left = Math.Max(monitor.Left, (int)all[offset]);
        var top = Math.Max(monitor.Top, (int)all[offset + 1]);
        var right = Math.Min(monitor.Right, (int)(all[offset] + all[offset + 2]));
        var bottom = Math.Min(monitor.Bottom, (int)(all[offset + 1] + all[offset + 3]));
        return right > left && bottom > top ? new PixelBounds(left, top, right - left, bottom - top) : monitor;
    }

    /// <summary>Title-bar sizes, or negative shadow sizes for windows that draw their own.</summary>
    private static (int Left, int Right, int Top, int Bottom) Frame(nint window)
    {
        var shadow = X!.Longs(window, "_GTK_FRAME_EXTENTS");
        if (shadow.Length == 4) return (-(int)shadow[0], -(int)shadow[1], -(int)shadow[2], -(int)shadow[3]);
        var frame = X.Longs(window, "_NET_FRAME_EXTENTS");
        return frame.Length == 4 ? ((int)frame[0], (int)frame[1], (int)frame[2], (int)frame[3]) : default;
    }

    private static string? ExecutableOf(int pid)
    {
        try
        {
            return File.ResolveLinkTarget($"/proc/{pid}/exe", returnFinalTarget: false) is { } target ? Path.GetFileName(target.FullName) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
