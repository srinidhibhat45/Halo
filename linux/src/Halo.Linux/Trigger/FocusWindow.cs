using Halo.App.Interop;
using static Halo.App.Interop.Xlib;

namespace Halo.App.Trigger;

/// <summary>
/// A window you can't see that holds the keyboard while the ring is open on Wayland, where keys go
/// only to the focused window. The app you were in gets the focus back when it closes, before the
/// chosen action runs. Belongs to the keyboard thread.
/// </summary>
internal sealed unsafe class FocusWindow
{
    private readonly nint _display, _window, _timeProperty, _userTime;

    public FocusWindow(nint display)
    {
        _display = display;
        _window = XCreateSimpleWindow(display, XDefaultRootWindow(display), 0, 0, 1, 1, 0, 0, 0);
        _timeProperty = Atom("HALO_TIME");
        _userTime = Atom("_NET_WM_USER_TIME");
        XSelectInput(display, _window, PropertyChangeMask);
        // Not in the dock or the window switcher, and no title bar. A "dialog", because desktops don't
        // give the keyboard to the utility type that would otherwise describe it.
        Set("_NET_WM_WINDOW_TYPE", "ATOM", Atom("_NET_WM_WINDOW_TYPE_DIALOG"));
        Set("_NET_WM_STATE", "ATOM", Atom("_NET_WM_STATE_SKIP_TASKBAR"), Atom("_NET_WM_STATE_SKIP_PAGER"), Atom("_NET_WM_STATE_ABOVE"));
        Set("_MOTIF_WM_HINTS", "_MOTIF_WM_HINTS", 2, 0, 0, 0, 0);
        Set("_NET_WM_WINDOW_OPACITY", "CARDINAL", 0);
    }

    /// <summary>Takes the keyboard focus. Saying the user acted just now is what makes desktops grant it.</summary>
    public void Show()
    {
        var now = ServerTime();
        _ = XChangeProperty(_display, _window, _userTime, Atom("CARDINAL"), 32, 0, &now, 1);
        XMapWindow(_display, _window);
        XFlush(_display);
    }

    public void Hide()
    {
        XWithdrawWindow(_display, _window, XDefaultScreen(_display));
        XFlush(_display);
    }

    /// <summary>The X server's clock, learnt by changing a property and reading when that happened.</summary>
    private nint ServerTime()
    {
        nint nothing = 0;
        _ = XChangeProperty(_display, _window, _timeProperty, Atom("CARDINAL"), 32, 0, &nothing, 1);
        XSync(_display, 0);
        nint time = 0;
        while (XCheckTypedWindowEvent(_display, _window, PropertyNotify, out var e) != 0) time = e.property.time;
        return time;
    }

    private void Set(string property, string type, params nint[] values)
    {
        fixed (nint* data = values) _ = XChangeProperty(_display, _window, Atom(property), Atom(type), 32, 0, data, values.Length);
    }

    private nint Atom(string name) => XInternAtom(_display, name, 0);
}
