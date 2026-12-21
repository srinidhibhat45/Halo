using System.Runtime.InteropServices;
using System.Text;
using static Halo.App.Interop.Xlib;

namespace Halo.App.Interop;

/// <summary>A rectangle in physical pixels.</summary>
internal readonly record struct PixelBounds(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;
    public int Bottom => Top + Height;
    public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;
}

/// <summary>
/// Halo's own connection to the X server, for questions and requests that aren't about its own
/// windows: the pointer, monitors, other apps' windows, screen captures. On Wayland this is
/// Xwayland, which only knows about X11 apps. Thread-safe.
/// </summary>
internal sealed unsafe class XConnection
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, nint> _atoms = [];
    private readonly nint _display;

    private XConnection(nint display)
    {
        _display = display;
        Root = XDefaultRootWindow(display);
    }

    /// <summary>The shared connection, or null when there is no X server.</summary>
    public static XConnection? Current { get; private set; }

    public nint Root { get; }

    /// <summary>Opens the shared connection (once, at start-up). False when there is no X server.</summary>
    public static bool Open()
    {
        if (Current is not null) return true;
        try
        {
            XInitThreads();
            var display = XOpenDisplay(null);
            if (display == 0) return false;
            Current = new XConnection(display);
            return true;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
    }

    /// <summary>Runs requests with the connection held, ignoring X errors (a window may be gone by now).</summary>
    public T With<T>(Func<nint, T> body)
    {
        lock (_gate)
        {
            var previous = XSetErrorHandler(&IgnoreError);
            try
            {
                var result = body(_display);
                XSync(_display, 0);
                return result;
            }
            finally
            {
                XRestoreErrorHandler(previous);
            }
        }
    }

    public void With(Action<nint> body) => With(d => { body(d); return 0; });

    public nint Atom(string name)
    {
        lock (_gate)
        {
            if (!_atoms.TryGetValue(name, out var atom)) _atoms[name] = atom = XInternAtom(_display, name, 0);
            return atom;
        }
    }

    /// <summary>The pointer and the modifier keys held, in root-window pixels.</summary>
    public (int X, int Y, uint Mask) Pointer()
    {
        lock (_gate)
        {
            XQueryPointer(_display, Root, out _, out _, out var x, out var y, out _, out _, out var mask);
            return (x, y, mask);
        }
    }

    /// <summary>Every monitor, left to right.</summary>
    public IReadOnlyList<PixelBounds> Monitors() => With<IReadOnlyList<PixelBounds>>(d =>
    {
        var list = new List<PixelBounds>();
        var monitors = XRRGetMonitors(d, Root, 1, out var count);
        if (monitors != null)
        {
            for (var i = 0; i < count; i++) list.Add(new PixelBounds(monitors[i].x, monitors[i].y, monitors[i].width, monitors[i].height));
            XRRFreeMonitors(monitors);
        }
        if (list.Count == 0)
        {
            XGetGeometry(d, Root, out _, out _, out _, out var w, out var h, out _, out _);
            list.Add(new PixelBounds(0, 0, (int)w, (int)h));
        }
        return list.OrderBy(m => m.Left).ThenBy(m => m.Top).ToArray();
    });

    /// <summary>A 32-bit list property (windows, atoms, cardinals), or empty.</summary>
    public nint[] Longs(nint window, string property) => Read(window, property, (data, items, format) =>
    {
        if (format != 32) return [];
        var values = new nint[items];
        for (var i = 0; i < items; i++) values[i] = ((nint*)data)[i];
        return values;
    }) ?? [];

    /// <summary>A text property, or null.</summary>
    public string? Text(nint window, string property) => Read(window, property, (data, items, format) => format == 8 ? Encoding.UTF8.GetString((byte*)data, items) : null);

    private delegate T Reader<T>(nint data, int items, int format);

    private T? Read<T>(nint window, string property, Reader<T> read) where T : class?
    {
        var atom = Atom(property);
        return With(d =>
        {
            if (XGetWindowProperty(d, window, atom, 0, 1 << 20, 0, 0, out var type, out var format, out var items, out _, out var data) != 0 || data == null) return null;
            try
            {
                return type == 0 ? null : read((nint)data, (int)items, format);
            }
            finally
            {
                XFree(data);
            }
        });
    }

    /// <summary>Asks the window manager for something (EWMH client message to the root window).</summary>
    public void Request(nint window, string message, nint a = 0, nint b = 0, nint c = 0, nint d = 0, nint e = 0)
    {
        var type = Atom(message);
        With(display =>
        {
            var ev = new XEvent();
            ev.client = new XClientMessageEvent { type = ClientMessage, window = window, message_type = type, format = 32, l0 = a, l1 = b, l2 = c, l3 = d, l4 = e };
            XSendEvent(display, Root, 0, SubstructureMasks, ref ev);
        });
    }

    /// <summary>
    /// The selected text (the PRIMARY selection every Linux app keeps up to date), without touching
    /// the clipboard or pressing a key. Empty when nothing is selected.
    /// </summary>
    public static string SelectedText()
    {
        var d = XOpenDisplay(null);
        if (d == 0) return "";
        try
        {
            var selection = XInternAtom(d, "PRIMARY", 0);
            if (XGetSelectionOwner(d, selection) == 0) return "";
            var window = XCreateSimpleWindow(d, XDefaultRootWindow(d), 0, 0, 1, 1, 0, 0, 0);
            var property = XInternAtom(d, "HALO_SELECTION", 0);
            XConvertSelection(d, selection, XInternAtom(d, "UTF8_STRING", 0), property, window, 0);
            XFlush(d);
            var deadline = Environment.TickCount64 + 800;
            while (Environment.TickCount64 < deadline)
            {
                if (XCheckTypedWindowEvent(d, window, SelectionNotify, out var e) == 0)
                {
                    Thread.Sleep(5);
                    continue;
                }
                if (e.selection.property == 0) return "";
                if (XGetWindowProperty(d, window, property, 0, 1 << 20, 1, 0, out _, out var format, out var items, out _, out var data) != 0 || data == null) return "";
                try
                {
                    return format == 8 ? Encoding.UTF8.GetString(data, (int)items) : "";
                }
                finally
                {
                    XFree(data);
                }
            }
            return "";
        }
        finally
        {
            XCloseDisplay(d);
        }
    }

    /// <summary>The pixels of a screen rectangle as opaque BGRA rows, or null when the server refuses.</summary>
    public byte[]? Capture(int x, int y, int width, int height)
    {
        if (width <= 0 || height <= 0) return null;
        return With(d =>
        {
            var image = XGetImage(d, Root, x, y, (uint)width, (uint)height, nuint.MaxValue, ZPixmap);
            if (image == null) return null;
            try
            {
                if (image->bits_per_pixel != 32) return null;
                var pixels = new byte[width * height * 4];
                for (var row = 0; row < height; row++) Marshal.Copy((nint)(image->data + row * image->bytes_per_line), pixels, row * width * 4, width * 4);
                for (var i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
                return pixels;
            }
            finally
            {
                XDestroyImage(image);
            }
        });
    }

    [UnmanagedCallersOnly]
    private static int IgnoreError(nint display, XErrorEvent* error) => 0;
}
