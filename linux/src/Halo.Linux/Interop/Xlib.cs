using System.Runtime.InteropServices;

namespace Halo.App.Interop;

/// <summary>The parts of Xlib, XTest, XRandR and XShape that Halo uses (64-bit layouts).</summary>
internal static unsafe partial class Xlib
{
    private const string X11 = "libX11.so.6", Xtst = "libXtst.so.6", Xrandr = "libXrandr.so.2", Xext = "libXext.so.6", C = "libc";

    public const int KeyPress = 2, KeyRelease = 3, PropertyNotify = 28, SelectionNotify = 31, ClientMessage = 33;
    public const uint ShiftMask = 1, LockMask = 2, ControlMask = 4, Mod1Mask = 8, Mod2Mask = 16, Mod4Mask = 64;
    public const int GrabModeAsync = 1;
    public const nint SubstructureMasks = (1 << 19) | (1 << 20);   // SubstructureNotify | SubstructureRedirect
    public const nint PropertyChangeMask = 1 << 22;
    public const nuint CWOverrideRedirect = 1 << 9;
    public const int ZPixmap = 2;
    public const short PollIn = 1;

    [StructLayout(LayoutKind.Sequential)]
    public struct XKeyEvent
    {
        public int type;
        public nuint serial;
        public int send_event;
        public nint display, window, root, subwindow, time;
        public int x, y, x_root, y_root;
        public uint state, keycode;
        public int same_screen;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct XSelectionEvent
    {
        public int type;
        public nuint serial;
        public int send_event;
        public nint display, requestor, selection, target, property, time;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct XPropertyEvent
    {
        public int type;
        public nuint serial;
        public int send_event;
        public nint display, window, atom, time;
        public int state;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct XClientMessageEvent
    {
        public int type;
        public nuint serial;
        public int send_event;
        public nint display, window, message_type;
        public int format;
        public nint l0, l1, l2, l3, l4;
    }

    [StructLayout(LayoutKind.Explicit, Size = 192)]
    public struct XEvent
    {
        [FieldOffset(0)] public int type;
        [FieldOffset(0)] public XKeyEvent key;
        [FieldOffset(0)] public XPropertyEvent property;
        [FieldOffset(0)] public XSelectionEvent selection;
        [FieldOffset(0)] public XClientMessageEvent client;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct XSetWindowAttributes
    {
        public nint background_pixmap;
        public nuint background_pixel;
        public nint border_pixmap;
        public nuint border_pixel;
        public int bit_gravity, win_gravity, backing_store;
        public nuint backing_planes, backing_pixel;
        public int save_under;
        public nint event_mask, do_not_propagate_mask;
        public int override_redirect;
        public nint colormap, cursor;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct XImage
    {
        public int width, height, xoffset, format;
        public byte* data;
        public int byte_order, bitmap_unit, bitmap_bit_order, bitmap_pad, depth, bytes_per_line, bits_per_pixel;
        public nuint red_mask, green_mask, blue_mask;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct XRRMonitorInfo
    {
        public nint name;
        public int primary, automatic, noutput, x, y, width, height, mwidth, mheight;
        public nint outputs;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct XErrorEvent
    {
        public int type;
        public nint display, resourceid;
        public nuint serial;
        public byte error_code, request_code, minor_code;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PollFd
    {
        public int fd;
        public short events, revents;
    }

    [LibraryImport(X11)] public static partial int XInitThreads();
    [LibraryImport(X11, StringMarshalling = StringMarshalling.Utf8)] public static partial nint XOpenDisplay(string? name);
    [LibraryImport(X11)] public static partial int XCloseDisplay(nint display);
    [LibraryImport(X11)] public static partial nint XDefaultRootWindow(nint display);
    [LibraryImport(X11)] public static partial int XConnectionNumber(nint display);
    [LibraryImport(X11)] public static partial int XPending(nint display);
    [LibraryImport(X11)] public static partial int XNextEvent(nint display, out XEvent e);
    [LibraryImport(X11)] public static partial int XCheckTypedWindowEvent(nint display, nint window, int type, out XEvent e);
    [LibraryImport(X11)] public static partial int XFlush(nint display);
    [LibraryImport(X11)] public static partial int XSync(nint display, int discard);
    [LibraryImport(X11)] public static partial int XFree(void* data);
    [LibraryImport(X11)] public static partial nint XSetErrorHandler(delegate* unmanaged<nint, XErrorEvent*, int> handler);
    [LibraryImport(X11, EntryPoint = "XSetErrorHandler")] public static partial nint XRestoreErrorHandler(nint handler);
    [LibraryImport(X11, StringMarshalling = StringMarshalling.Utf8)] public static partial nint XInternAtom(nint display, string name, int onlyIfExists);

    [LibraryImport(X11)]
    public static partial int XQueryPointer(nint display, nint window, out nint root, out nint child, out int rootX, out int rootY, out int x, out int y, out uint mask);

    [LibraryImport(X11)]
    public static partial int XGetWindowProperty(nint display, nint window, nint property, nint offset, nint length, int delete, nint type,
        out nint actualType, out int actualFormat, out nuint items, out nuint bytesAfter, out byte* data);

    [LibraryImport(X11)] public static partial int XChangeProperty(nint display, nint window, nint property, nint type, int format, int mode, void* data, int count);
    [LibraryImport(X11)] public static partial int XSelectInput(nint display, nint window, nint mask);
    [LibraryImport(X11)] public static partial int XMapWindow(nint display, nint window);
    [LibraryImport(X11)] public static partial int XWithdrawWindow(nint display, nint window, int screen);
    [LibraryImport(X11)] public static partial int XSendEvent(nint display, nint window, int propagate, nint mask, ref XEvent e);
    [LibraryImport(X11)] public static partial int XIconifyWindow(nint display, nint window, int screen);
    [LibraryImport(X11)] public static partial int XDefaultScreen(nint display);
    [LibraryImport(X11)] public static partial int XGetGeometry(nint display, nint drawable, out nint root, out int x, out int y, out uint width, out uint height, out uint border, out uint depth);
    [LibraryImport(X11)] public static partial int XTranslateCoordinates(nint display, nint from, nint to, int x, int y, out int outX, out int outY, out nint child);
    [LibraryImport(X11)] public static partial int XChangeWindowAttributes(nint display, nint window, nuint mask, ref XSetWindowAttributes attributes);
    [LibraryImport(X11)] public static partial int XMoveResizeWindow(nint display, nint window, int x, int y, uint width, uint height);
    [LibraryImport(X11)] public static partial int XRaiseWindow(nint display, nint window);
    [LibraryImport(X11)] public static partial nint XCreateSimpleWindow(nint display, nint parent, int x, int y, uint width, uint height, uint border, nuint borderColour, nuint background);
    [LibraryImport(X11)] public static partial int XConvertSelection(nint display, nint selection, nint target, nint property, nint requestor, nint time);
    [LibraryImport(X11)] public static partial nint XGetSelectionOwner(nint display, nint selection);
    [LibraryImport(X11)] public static partial XImage* XGetImage(nint display, nint drawable, int x, int y, uint width, uint height, nuint planes, int format);
    [LibraryImport(X11)] public static partial int XDestroyImage(XImage* image);

    [LibraryImport(X11)] public static partial int XGrabKey(nint display, int keycode, uint modifiers, nint window, int ownerEvents, int pointerMode, int keyboardMode);
    [LibraryImport(X11)] public static partial int XUngrabKey(nint display, int keycode, uint modifiers, nint window);
    [LibraryImport(X11)] public static partial int XGrabKeyboard(nint display, nint window, int ownerEvents, int pointerMode, int keyboardMode, nint time);
    [LibraryImport(X11)] public static partial int XUngrabKeyboard(nint display, nint time);
    [LibraryImport(X11)] public static partial int XkbSetDetectableAutoRepeat(nint display, int detectable, out int supported);
    [LibraryImport(X11)] public static partial nuint XkbKeycodeToKeysym(nint display, byte keycode, int group, int level);
    [LibraryImport(X11)] public static partial byte XKeysymToKeycode(nint display, nuint keysym);
    [LibraryImport(X11)] public static partial int XDisplayKeycodes(nint display, out int min, out int max);
    [LibraryImport(X11)] public static partial nuint* XGetKeyboardMapping(nint display, byte first, int count, out int perKeycode);
    [LibraryImport(X11)] public static partial int XChangeKeyboardMapping(nint display, int first, int perKeycode, nuint* keysyms, int count);

    [LibraryImport(Xtst)] public static partial int XTestQueryExtension(nint display, out int eventBase, out int errorBase, out int major, out int minor);
    [LibraryImport(Xtst)] public static partial int XTestFakeKeyEvent(nint display, uint keycode, int press, nuint delay);
    [LibraryImport(Xtst)] public static partial int XTestFakeMotionEvent(nint display, int screen, int x, int y, nuint delay);

    [LibraryImport(Xrandr)] public static partial XRRMonitorInfo* XRRGetMonitors(nint display, nint window, int active, out int count);
    [LibraryImport(Xrandr)] public static partial void XRRFreeMonitors(XRRMonitorInfo* monitors);

    /// <summary>With no rectangles and kind 2 (input): the window lets every click through.</summary>
    [LibraryImport(Xext)] public static partial void XShapeCombineRectangles(nint display, nint window, int kind, int x, int y, void* rectangles, int count, int operation, int ordering);

    [LibraryImport(C, EntryPoint = "poll", SetLastError = true)] public static partial int Poll(PollFd* fds, nuint count, int timeoutMs);
    [LibraryImport(C, EntryPoint = "pipe")] public static partial int Pipe(int* fds);
    [LibraryImport(C, EntryPoint = "write")] public static partial nint Write(int fd, void* data, nuint count);
    [LibraryImport(C, EntryPoint = "read")] public static partial nint Read(int fd, void* data, nuint count);
    [LibraryImport(C, EntryPoint = "close")] public static partial int Close(int fd);
}
